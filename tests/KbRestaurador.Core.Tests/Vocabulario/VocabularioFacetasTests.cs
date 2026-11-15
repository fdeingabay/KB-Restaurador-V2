using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.Core.Tests.Vocabulario;

/// <summary>
/// El vocabulario de cada faceta: los valores de <c>filters</c> sin <c>Unknown</c> (RF-33). Con el
/// fixture sintético de <c>filters</c>, que trae <c>Unknown</c> en cinco facetas y el valor 9002
/// "glossy  " junto a 83 "Glossy" en Surface Sheen.
/// </summary>
public sealed class VocabularioFacetasTests : IDisposable
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;

    public VocabularioFacetasTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, instantanea, File.ReadAllBytes(Path.Combine(Fixtures, "filters.json")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public void Las_facetas_salen_en_el_orden_de_RF_13_con_su_vista_y_sus_nombres()
    {
        // AC-17 (parte del núcleo): objeto, superficie, magnificación, cada faceta una sola vez.
        var vocabulario = VocabularioFacetas.Leer(_bd);

        Assert.Equal(TablaFacetas.Todas, vocabulario.Select(f => f.Faceta));
    }

    [Fact]
    public void Unknown_no_esta_en_el_vocabulario_de_ninguna_faceta()
    {
        // RF-33, AC-51.
        var vocabulario = VocabularioFacetas.Leer(_bd);

        Assert.DoesNotContain(vocabulario.SelectMany(f => f.Valores), v => v.Nombre == "Unknown");
        Assert.DoesNotContain(vocabulario.SelectMany(f => f.Valores), v => v.Id is 143 or 167 or 71 or 103 or 123);
    }

    [Fact]
    public void Cada_faceta_tiene_todos_sus_valores_registrados_salvo_Unknown_tal_cual_y_ordenados_por_id()
    {
        // Ni se pierde ni se corrige nada: 9002 "glossy  " queda aparte de 83 "Glossy".
        var registradas = CargaFiltros.Leer(_bd);

        var vocabulario = VocabularioFacetas.Leer(_bd);

        foreach (var faceta in vocabulario)
        {
            var esperados = registradas.Single(r => r.Id == faceta.Faceta.Id).Valores
                .Where(v => v.Nombre != "Unknown")
                .Select(v => (v.Id, v.Nombre));
            Assert.Equal(esperados, faceta.Valores.Select(v => (v.Id, v.Nombre)));
        }

        Assert.Equal(
            [(75, "Matte"), (83, "Glossy"), (9002, "glossy  ")],
            vocabulario.Single(f => f.Faceta.Id == 7).Valores.Select(v => (v.Id, v.Nombre)));
    }

    [Fact]
    public void Sin_facetas_registradas_el_vocabulario_esta_vacio()
    {
        var otraCarpeta = new CarpetaDatos(
            Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));
        try
        {
            Assert.Empty(VocabularioFacetas.Leer(BaseDeDatos.Abrir(otraCarpeta)));
        }
        finally
        {
            if (Directory.Exists(otraCarpeta.Ruta))
            {
                Directory.Delete(otraCarpeta.Ruta, recursive: true);
            }
        }
    }
}
