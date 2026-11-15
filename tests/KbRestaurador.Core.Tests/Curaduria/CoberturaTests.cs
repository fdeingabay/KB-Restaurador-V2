using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Curaduria;

/// <summary>
/// La cobertura de cada proceso (RF-20): cantidad de especímenes, de afirmaciones (típico, posible o
/// excluyente) y de facetas sin ninguna afirmación, de las 9 de RF-13. Con <c>filters.json</c> y
/// <c>sections-with-relations.json</c> sintéticos. Valores por faceta: 31 Soporte (147), 35 Color/tono
/// (171, 9001), 39 Deterioro (195, 199), 7 Brillo (75, 83, 9002), 11 Defectos (91, 95), 15 Estructura
/// (107), 19 Indicadores (115, 119), 23 Capas (127), 27 Capas texturada (139).
/// </summary>
public sealed class CoberturaTests : IDisposable
{
    private const int Intaglio = 4;
    private const int Chromogenic = 163;
    private const int SinEspecimenes = 9003;

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;
    private readonly Instantanea _instantanea;

    public CoberturaTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        _instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, _instantanea, File.ReadAllBytes(Path.Combine(Fixtures, "filters.json")));
        CargaCatalogo.Cargar(_bd, _instantanea, File.ReadAllBytes(Path.Combine(Fixtures, "sections-with-relations.json")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public void Lista_todos_los_procesos_del_catalogo_ordenados_por_id()
    {
        Assert.Equal(
            [4, 43, 47, 51, 147, 163, 167, 9001, 9003],
            Cobertura.Leer(_bd).Select(c => c.IdProceso));
    }

    [Fact]
    public void Sin_afirmaciones_muestra_los_especimenes_cero_afirmaciones_y_las_9_facetas_sin_datos()
    {
        Assert.Equal(new CoberturaDeProceso(Intaglio, 3, 0, 9), De(Intaglio));
        Assert.Equal(new CoberturaDeProceso(SinEspecimenes, 0, 0, 9), De(SinEspecimenes));
    }

    [Fact]
    public void Muestra_E_especimenes_A_afirmaciones_y_9_menos_F_facetas_sin_datos()
    {
        // AC-27: 4 afirmaciones (las tres clasificaciones) repartidas en 3 facetas: Soporte, Color/tono
        // (dos valores) y Brillo.
        Criterio(Chromogenic, 147, Clasificacion.Tipico);
        Criterio(Chromogenic, 171, Clasificacion.Posible);
        Criterio(Chromogenic, 9001, Clasificacion.Excluyente);
        Criterio(Chromogenic, 75, Clasificacion.Tipico);

        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 4, 6), De(Chromogenic));
    }

    [Fact]
    public void Con_una_afirmacion_en_cada_faceta_no_queda_ninguna_sin_datos()
    {
        foreach (var valor in new[] { 147, 195, 9001, 75, 91, 107, 115, 127, 139 })
        {
            Criterio(Chromogenic, valor, Clasificacion.Posible);
        }

        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 9, 0), De(Chromogenic));
    }

    [Fact]
    public void Cuenta_las_afirmaciones_con_fuente_Atlas()
    {
        var url = new Uri("https://www.rit.edu/ipi/graphicsatlas/api/images/process-search?items=147");
        _instantanea.GuardarRecurso(new RecursoAtlas(url, File.ReadAllBytes(Path.Combine(Fixtures, "process-search-147.json"))));
        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, 147, Clasificacion.Tipico);

        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 1, 8), De(Chromogenic));
    }

    [Fact]
    public void Las_afirmaciones_de_otro_proceso_no_cuentan()
    {
        Criterio(Intaglio, 147, Clasificacion.Tipico);
        Criterio(Intaglio, 107, Clasificacion.Excluyente);

        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 0, 9), De(Chromogenic));
        Assert.Equal(new CoberturaDeProceso(Intaglio, 3, 2, 7), De(Intaglio));
    }

    [Fact]
    public void Tras_cada_cambio_muestra_el_estado_nuevo_y_un_par_retirado_no_cuenta()
    {
        // AC-23 (parte de la cobertura): típico → posible → sin datos.
        Criterio(Chromogenic, 147, Clasificacion.Tipico);
        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 1, 8), De(Chromogenic));

        Criterio(Chromogenic, 147, Clasificacion.Posible);
        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 1, 8), De(Chromogenic));

        Afirmaciones.Retirar(_bd, Chromogenic, 147);
        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 0, 9), De(Chromogenic));
    }

    [Fact]
    public void Una_faceta_vuelve_a_sin_datos_solo_al_retirar_su_ultima_afirmacion()
    {
        Criterio(Chromogenic, 171, Clasificacion.Tipico);
        Criterio(Chromogenic, 9001, Clasificacion.Posible);

        Afirmaciones.Retirar(_bd, Chromogenic, 171);
        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 1, 8), De(Chromogenic));

        Afirmaciones.Retirar(_bd, Chromogenic, 9001);
        Assert.Equal(new CoberturaDeProceso(Chromogenic, 3, 0, 9), De(Chromogenic));
    }

    [Fact]
    public void Se_conserva_al_reabrir()
    {
        Criterio(Chromogenic, 147, Clasificacion.Tipico);
        Criterio(Chromogenic, 75, Clasificacion.Excluyente);

        var reabierta = BaseDeDatos.Abrir(_carpeta);

        Assert.Equal(
            new CoberturaDeProceso(Chromogenic, 3, 2, 7),
            Cobertura.Leer(reabierta).Single(c => c.IdProceso == Chromogenic));
    }

    private CoberturaDeProceso De(int idProceso) => Cobertura.Leer(_bd).Single(c => c.IdProceso == idProceso);

    private void Criterio(int idProceso, int idValor, Clasificacion clasificacion) =>
        Afirmaciones.ClasificarConCriterio(_bd, idProceso, idValor, clasificacion, null);
}
