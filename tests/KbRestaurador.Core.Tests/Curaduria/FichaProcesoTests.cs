using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.Core.Tests.Curaduria;

/// <summary>
/// La ficha de un proceso: las facetas en las tres vistas de RF-13, cada valor del vocabulario con su
/// nombre en el Atlas, su término en español si se cargó, N de M y su afirmación (RF-13 a RF-19). Con
/// <c>filters.json</c> y <c>sections-with-relations.json</c> sintéticos y la búsqueda de 147 Paper
/// guardada y cargada como en la ingesta (2 de 3 en 163 Chromogenic). 143 Unknown está en la matriz,
/// con especímenes de otros procesos.
/// </summary>
public sealed class FichaProcesoTests : IDisposable
{
    private const int Chromogenic = 163;
    private const int Intaglio = 4;
    private const int Paper = 147;
    private const int PurpleRed = 171;
    private const int Glossy = 83;
    private const int UnknownSoporte = 143;

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private static readonly Uri UrlBusquedaPaper =
        new("https://www.rit.edu/ipi/graphicsatlas/api/images/process-search?items=147");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;

    public FichaProcesoTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, instantanea, Fixture("filters.json"));
        CargaCatalogo.Cargar(_bd, instantanea, Fixture("sections-with-relations.json"));

        var busqueda = Fixture("process-search-147.json");
        instantanea.GuardarRecurso(new RecursoAtlas(UrlBusquedaPaper, busqueda));
        CargaMatriz.Cargar(_bd, instantanea, Paper, busqueda);
        CargaMatriz.Cargar(_bd, instantanea, UnknownSoporte, Fixture("process-search-143.json"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    /// <summary>La misma carpeta abierta de nuevo, como al cerrar y reabrir la aplicación.</summary>
    private BaseDeDatos Reabrir() => BaseDeDatos.Abrir(_carpeta);

    [Fact]
    public void La_ficha_es_del_proceso_pedido_con_sus_M_especimenes()
    {
        var ficha = FichaProceso.Leer(_bd, Chromogenic);

        var proceso = CargaCatalogo.Leer(_bd).Single(p => p.Id == Chromogenic);
        Assert.Equal(
            (proceso.Id, proceso.Nombre, proceso.Seccion, proceso.Tipo),
            (ficha.Proceso.Id, ficha.Proceso.Nombre, ficha.Proceso.Seccion, ficha.Proceso.Tipo));
        Assert.Equal(proceso.Especimenes, ficha.Proceso.Especimenes);
        Assert.Equal(3, ficha.Especimenes);
    }

    [Fact]
    public void Las_vistas_aparecen_en_orden_con_su_nombre_en_espanol()
    {
        // AC-17: objeto, superficie, magnificación.
        var ficha = FichaProceso.Leer(_bd, Chromogenic);

        Assert.Equal(
            [(Vista.Objeto, "Objeto"), (Vista.Superficie, "Superficie"), (Vista.Magnificacion, "Magnificación")],
            ficha.Vistas.Select(v => (v.Vista, v.NombreEspanol)));
    }

    [Fact]
    public void Cada_faceta_aparece_una_sola_vez_dentro_de_su_vista_segun_la_tabla_de_RF_13()
    {
        // AC-17: las 9 facetas, cada una con sus nombres de la tabla.
        var ficha = FichaProceso.Leer(_bd, Chromogenic);

        Assert.Equal(
            TablaFacetas.Todas,
            ficha.Vistas.SelectMany(v => v.Facetas.Select(f => f.Faceta)));
        Assert.All(ficha.Vistas, v => Assert.All(v.Facetas, f => Assert.Equal(v.Vista, f.Faceta.Vista)));
    }

    [Fact]
    public void Cada_faceta_muestra_todo_su_vocabulario_sin_Unknown_con_N_de_M()
    {
        // AC-18, AC-22 y AC-51: los mismos valores y N que el borrador; Unknown no aparece.
        var borrador = Borrador.Leer(_bd, Chromogenic);

        var ficha = FichaProceso.Leer(_bd, Chromogenic);

        Assert.Equal(
            borrador.Facetas.SelectMany(f => f.Valores.Select(v => (f.Faceta.Id, v.Id, v.Nombre, v.ConValor))),
            ficha.Vistas.SelectMany(v => v.Facetas)
                .SelectMany(f => f.Filas.Select(fila => (f.Faceta.Id, fila.IdValor, fila.NombreAtlas, fila.ConValor))));
        Assert.Equal(2, Fila(ficha, Paper).ConValor);
        Assert.Equal(0, Fila(ficha, Glossy).ConValor);
        Assert.DoesNotContain(Filas(ficha), f => f.IdValor == UnknownSoporte || f.NombreAtlas == "Unknown");
    }

    [Fact]
    public void Un_valor_con_termino_en_espanol_lo_muestra_y_uno_sin_termino_no()
    {
        // AC-15 y RNF-07: solo el término que cargó el restaurador, tal como lo escribió.
        TerminosEspanol.Fijar(_bd, Paper, "  papel  Baritado");

        var ficha = FichaProceso.Leer(Reabrir(), Chromogenic);

        Assert.Equal("  papel  Baritado", Fila(ficha, Paper).TerminoEspanol);
        Assert.Equal("Paper", Fila(ficha, Paper).NombreAtlas);
        Assert.All(Filas(ficha).Where(f => f.IdValor != Paper), f => Assert.Null(f.TerminoEspanol));
    }

    [Fact]
    public void Recien_ingestada_todos_los_pares_estan_sin_datos()
    {
        // AC-20: ningún par tiene afirmación, tampoco los que ningún espécimen tiene.
        var ficha = FichaProceso.Leer(_bd, Chromogenic);

        Assert.All(Filas(ficha), f => Assert.Null(f.Afirmacion));
    }

    [Fact]
    public void Los_pares_clasificados_muestran_su_afirmacion_y_los_demas_siguen_sin_datos_al_reabrir()
    {
        // AC-22, AC-24 y AC-26: un excluyente en un valor con 0 de M, y cada uno con su fuente.
        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, Paper, Clasificacion.Tipico);
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Glossy, Clasificacion.Excluyente, null);

        var ficha = FichaProceso.Leer(Reabrir(), Chromogenic);

        var tipico = Fila(ficha, Paper).Afirmacion!;
        Assert.Equal(Clasificacion.Tipico, tipico.Clasificacion);
        Assert.Equal(UrlBusquedaPaper, Assert.IsType<FuenteAtlas>(tipico.Fuente).Url);

        var excluyente = Fila(ficha, Glossy).Afirmacion!;
        Assert.Equal(0, Fila(ficha, Glossy).ConValor);
        Assert.Equal(new Afirmacion(Glossy, Clasificacion.Excluyente, new FuenteCriterio(null)), excluyente);

        Assert.All(Filas(ficha).Where(f => f.IdValor is not Paper and not Glossy), f => Assert.Null(f.Afirmacion));
    }

    [Fact]
    public void Las_afirmaciones_de_otro_proceso_no_aparecen_en_la_ficha()
    {
        Afirmaciones.ClasificarConCriterio(_bd, Intaglio, PurpleRed, Clasificacion.Posible, "Visto en otra obra");

        Assert.Null(Fila(FichaProceso.Leer(_bd, Chromogenic), PurpleRed).Afirmacion);
        Assert.Equal(Clasificacion.Posible, Fila(FichaProceso.Leer(_bd, Intaglio), PurpleRed).Afirmacion!.Clasificacion);
    }

    [Fact]
    public void Un_par_retirado_vuelve_a_sin_datos()
    {
        // AC-23: pasar a sin datos retira la afirmación.
        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, Paper, Clasificacion.Tipico);
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Paper, Clasificacion.Posible, null);
        Assert.Equal(Clasificacion.Posible, Fila(FichaProceso.Leer(_bd, Chromogenic), Paper).Afirmacion!.Clasificacion);

        Afirmaciones.Retirar(_bd, Chromogenic, Paper);

        Assert.Null(Fila(FichaProceso.Leer(_bd, Chromogenic), Paper).Afirmacion);
    }

    [Fact]
    public void Un_proceso_que_no_esta_registrado_no_tiene_ficha()
    {
        var error = Assert.Throws<ArgumentException>(() => FichaProceso.Leer(_bd, 999_999));

        Assert.Contains("999999", error.Message);
    }

    private static IEnumerable<FilaDeFicha> Filas(FichaDeProceso ficha) =>
        ficha.Vistas.SelectMany(v => v.Facetas).SelectMany(f => f.Filas);

    private static FilaDeFicha Fila(FichaDeProceso ficha, int idValor) =>
        Filas(ficha).Single(f => f.IdValor == idValor);

    private static byte[] Fixture(string nombre) => File.ReadAllBytes(Path.Combine(Fixtures, nombre));
}
