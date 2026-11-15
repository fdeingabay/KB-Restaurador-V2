using System.Security.Cryptography;
using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.Core.Tests.Ingesta;

/// <summary>
/// La ingesta completa contra los recursos reales de la descarga del 2026-11-15 (D-07), en
/// <c>Fixtures/Reales</c>. <c>manifiesto.tsv</c> lleva la URL, el archivo, el SHA256, el tamaño y la
/// fecha de cada recurso tal como los registró la instantánea. Sin red: un Atlas falso sirve cada
/// archivo en su URL.
/// </summary>
public sealed class IngestaRealTests : IDisposable
{
    private static readonly string Fixtures = AtlasReal.Carpeta;

    private const int Inkjet = 47;
    private const int Bromoil = 71;
    private const int SilverGelatin = 95;

    /// <summary>Los valores <c>Unknown</c> del Atlas, uno por faceta en 5 facetas.</summary>
    private static readonly int[] ValoresUnknown = [71, 103, 123, 143, 167];

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;

    public IngestaRealTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public void Cada_fixture_coincide_con_el_hash_y_el_tamano_del_manifiesto()
    {
        var manifiesto = Manifiesto();

        Assert.Equal(37, manifiesto.Count);
        Assert.All(manifiesto, r =>
        {
            var bytes = File.ReadAllBytes(Path.Combine(Fixtures, r.Archivo));
            Assert.Equal(r.Tamano, bytes.Length);
            Assert.Equal(r.Sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        });
    }

    [Fact]
    public async Task Pide_exactamente_los_recursos_del_manifiesto_y_guarda_cada_uno_con_su_hash()
    {
        // AC-04 con datos reales: filters, el catálogo y una búsqueda por cada valor (RF-03).
        var (instantanea, pedidos) = await Ingestar();

        Assert.True(instantanea.EstaCompleta);
        Assert.Equal(Manifiesto().Select(r => r.Url).Order(), pedidos.Order());
        Assert.Equal(
            Manifiesto().ToDictionary(r => r.Url, r => r.Sha256),
            instantanea.Recursos().ToDictionary(r => r.Url.AbsoluteUri, r => r.Sha256));
    }

    [Fact]
    public async Task Registra_todas_las_facetas_valores_procesos_especimenes_y_pares()
    {
        // AC-01 a AC-03: la ingesta no pierde ni inventa nada de lo que trae el Atlas.
        await Ingestar();

        var facetas = CargaFiltros.Leer(_bd);
        var procesos = CargaCatalogo.Leer(_bd);
        var valores = facetas.SelectMany(f => f.Valores).ToList();

        Assert.Equal(9, facetas.Count);
        Assert.Equal(35, valores.Count);
        Assert.Equal(42, procesos.Count);
        Assert.Equal(232, procesos.Sum(p => p.Especimenes.Count));
        Assert.Equal(1330, valores.Sum(v => CargaMatriz.EspecimenesConValor(_bd, v.Id).Count));
    }

    [Fact]
    public async Task Unknown_se_registra_con_sus_pares_pero_no_entra_al_vocabulario()
    {
        // RF-33: 5 valores Unknown, 59 pares, 57 especímenes; el vocabulario queda con 30 valores.
        await Ingestar();

        var unknown = CargaFiltros.Leer(_bd)
            .SelectMany(f => f.Valores)
            .Where(v => v.Nombre == "Unknown")
            .Select(v => v.Id);
        var pares = ValoresUnknown.SelectMany(id => CargaMatriz.EspecimenesConValor(_bd, id)).ToList();

        Assert.Equal(ValoresUnknown, unknown.Order());
        Assert.Equal(59, pares.Count);
        Assert.Equal(57, pares.Distinct().Count());
        Assert.Equal(30, VocabularioFacetas.Leer(_bd).Sum(f => f.Valores.Count));
        Assert.DoesNotContain(
            VocabularioFacetas.Leer(_bd).SelectMany(f => f.Valores),
            v => ValoresUnknown.Contains(v.Id));
    }

    [Fact]
    public async Task Hay_16_especimenes_que_no_aparecen_en_ninguna_busqueda()
    {
        await Ingestar();

        var enLaMatriz = CargaFiltros.Leer(_bd)
            .SelectMany(f => f.Valores)
            .SelectMany(v => CargaMatriz.EspecimenesConValor(_bd, v.Id))
            .ToHashSet();
        var sinBusqueda = CargaCatalogo.Leer(_bd)
            .SelectMany(p => p.Especimenes)
            .Count(e => !enLaMatriz.Contains(e.Id));

        Assert.Equal(16, sinBusqueda);
    }

    [Theory]
    [InlineData(SilverGelatin, 31)]
    [InlineData(Bromoil, 1)]
    [InlineData(Inkjet, 19)]
    public async Task M_cuenta_los_especimenes_del_proceso_en_el_catalogo(int idProceso, int m)
    {
        // RF-15 y AC-18: M = especímenes del proceso en el catálogo. Inkjet tiene 19, de los que
        // 7 no aparecen en ninguna búsqueda (decisión del paso 3).
        await Ingestar();

        Assert.Equal(m, Borrador.Leer(_bd, idProceso).Especimenes);
    }

    private Task<(Instantanea Instantanea, List<string> Pedidos)> Ingestar() => AtlasReal.Ingestar(_bd, _carpeta);

    private static List<AtlasReal.RecursoDelManifiesto> Manifiesto() => AtlasReal.Manifiesto();
}
