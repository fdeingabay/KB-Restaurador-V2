using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Tests.Curaduria;

/// <summary>
/// Las afirmaciones del restaurador: típico, posible o excluyente por par proceso–valor, siempre con
/// fuente; los pares sin afirmación están sin datos (RF-16 a RF-19). Con <c>filters.json</c> y
/// <c>sections-with-relations.json</c> sintéticos, y la búsqueda de 147 Paper guardada como recurso de
/// la instantánea y cargada en la matriz, como en la ingesta. La búsqueda de 171 Purple/red no está
/// guardada.
/// </summary>
public sealed class AfirmacionesTests : IDisposable
{
    private const int Chromogenic = 163;
    private const int Intaglio = 4;
    private const int Paper = 147;
    private const int PurpleRed = 171;
    private const int Glossy = 83;
    private const int Matte = 75;
    private const int UnknownSoporte = 143;
    private const int Inexistente = 999_999;

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private static readonly Uri UrlBusquedaPaper =
        new("https://www.rit.edu/ipi/graphicsatlas/api/images/process-search?items=147");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;
    private readonly Instantanea _instantanea;

    public AfirmacionesTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        _instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, _instantanea, Fixture("filters.json"));
        CargaCatalogo.Cargar(_bd, _instantanea, Fixture("sections-with-relations.json"));

        var busqueda = Fixture("process-search-147.json");
        _instantanea.GuardarRecurso(new RecursoAtlas(UrlBusquedaPaper, busqueda));
        CargaMatriz.Cargar(_bd, _instantanea, Paper, busqueda);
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
    public void Recien_ingestada_ningun_proceso_tiene_afirmaciones_ni_excluyentes()
    {
        // AC-20: nada pasa a excluyente solo, tampoco los valores que ningún espécimen tiene.
        foreach (var proceso in CargaCatalogo.Leer(_bd))
        {
            Assert.Empty(Afirmaciones.Leer(_bd, proceso.Id));
        }
    }

    [Fact]
    public void Un_valor_que_ningun_especimen_tiene_se_puede_clasificar_excluyente_y_se_conserva_al_reabrir()
    {
        // AC-22: 83 Glossy no lo tiene ningún espécimen de Chromogenic.
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Glossy, Clasificacion.Excluyente, "Nunca brillante");

        var afirmacion = Assert.Single(Afirmaciones.Leer(Reabrir(), Chromogenic));
        Assert.Equal(Glossy, afirmacion.IdValor);
        Assert.Equal(Clasificacion.Excluyente, afirmacion.Clasificacion);
        Assert.Equal(new FuenteCriterio("Nunca brillante"), afirmacion.Fuente);
    }

    [Fact]
    public void Un_par_se_puede_reclasificar_y_pasarlo_a_sin_datos_retira_la_afirmacion()
    {
        // AC-23 (parte del núcleo), RF-17.
        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, Paper, Clasificacion.Tipico);
        Assert.Equal(Clasificacion.Tipico, Assert.Single(Afirmaciones.Leer(_bd, Chromogenic)).Clasificacion);

        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, Paper, Clasificacion.Posible);
        Assert.Equal(Clasificacion.Posible, Assert.Single(Afirmaciones.Leer(_bd, Chromogenic)).Clasificacion);

        Afirmaciones.Retirar(_bd, Chromogenic, Paper);
        Assert.Empty(Afirmaciones.Leer(_bd, Chromogenic));
        Assert.Empty(Afirmaciones.Leer(Reabrir(), Chromogenic));
    }

    [Fact]
    public void Al_reclasificar_tambien_cambia_la_fuente()
    {
        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, Paper, Clasificacion.Tipico);

        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Paper, Clasificacion.Posible, null);

        Assert.Equal(new FuenteCriterio(null), Assert.Single(Afirmaciones.Leer(_bd, Chromogenic)).Fuente);
    }

    [Fact]
    public void Retirar_un_par_sin_afirmacion_no_hace_nada()
    {
        Afirmaciones.Retirar(_bd, Chromogenic, Paper);

        Assert.Empty(Afirmaciones.Leer(_bd, Chromogenic));
    }

    [Fact]
    public void Una_clasificacion_parcial_se_conserva_al_reabrir_y_lo_demas_queda_sin_datos()
    {
        // AC-24: solo hay filas para los pares clasificados, ordenadas por id de valor.
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, PurpleRed, Clasificacion.Posible, null);
        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, Paper, Clasificacion.Tipico);

        var afirmaciones = Afirmaciones.Leer(Reabrir(), Chromogenic);

        Assert.Equal(
            [(Paper, Clasificacion.Tipico), (PurpleRed, Clasificacion.Posible)],
            afirmaciones.Select(a => (a.IdValor, a.Clasificacion)));
    }

    [Fact]
    public void Cada_proceso_tiene_sus_propias_afirmaciones()
    {
        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, Paper, Clasificacion.Tipico);
        Afirmaciones.ClasificarConCriterio(_bd, Intaglio, Paper, Clasificacion.Excluyente, null);

        Afirmaciones.Retirar(_bd, Intaglio, Paper);

        Assert.Equal(Clasificacion.Tipico, Assert.Single(Afirmaciones.Leer(_bd, Chromogenic)).Clasificacion);
        Assert.Empty(Afirmaciones.Leer(_bd, Intaglio));
    }

    [Fact]
    public void La_fuente_Atlas_remite_a_la_instantanea_y_a_la_busqueda_del_valor()
    {
        // AC-26: la URL es la de un recurso process-search registrado en la instantánea para ese valor.
        Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, Paper, Clasificacion.Tipico);
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Matte, Clasificacion.Posible, null);

        var afirmaciones = Afirmaciones.Leer(Reabrir(), Chromogenic);

        var atlas = Assert.IsType<FuenteAtlas>(afirmaciones.Single(a => a.IdValor == Paper).Fuente);
        Assert.Equal(_instantanea.Id, atlas.IdInstantanea);
        Assert.Equal(UrlBusquedaPaper, atlas.Url);
        Assert.Contains(_instantanea.Recursos(), r => r.Url == atlas.Url);
        Assert.Equal(new FuenteCriterio(null), afirmaciones.Single(a => a.IdValor == Matte).Fuente);
    }

    [Fact]
    public void La_justificacion_se_guarda_tal_como_se_escribio()
    {
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Matte, Clasificacion.Posible, "  visto en  2 copias ");

        Assert.Equal(
            new FuenteCriterio("  visto en  2 copias "),
            Assert.Single(Afirmaciones.Leer(Reabrir(), Chromogenic)).Fuente);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Una_justificacion_en_blanco_queda_como_sin_justificacion(string enBlanco)
    {
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Matte, Clasificacion.Posible, enBlanco);

        Assert.Equal(new FuenteCriterio(null), Assert.Single(Afirmaciones.Leer(_bd, Chromogenic)).Fuente);
    }

    [Fact]
    public void Sin_la_busqueda_del_valor_en_la_instantanea_no_se_puede_citar_al_Atlas()
    {
        // AC-25: la búsqueda de 171 no está guardada; la afirmación no se guarda y se conserva la anterior.
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, PurpleRed, Clasificacion.Posible, "previa");

        var error = Assert.Throws<InvalidOperationException>(() =>
            Afirmaciones.ClasificarConAtlas(_bd, Chromogenic, PurpleRed, Clasificacion.Tipico));

        Assert.Contains("171", error.Message);
        var afirmacion = Assert.Single(Afirmaciones.Leer(_bd, Chromogenic));
        Assert.Equal(Clasificacion.Posible, afirmacion.Clasificacion);
        Assert.Equal(new FuenteCriterio("previa"), afirmacion.Fuente);
    }

    [Fact]
    public void La_base_no_admite_una_afirmacion_sin_fuente()
    {
        // AC-25: aun escribiendo directo en la base, una afirmación sin fuente o con fuente Atlas sin
        // recurso se rechaza.
        using var conexion = _bd.AbrirConexion();

        Assert.Throws<SqliteException>(() => Ejecutar(conexion,
            $"INSERT INTO afirmacion (proceso_id, valor_id, clasificacion, fuente) VALUES ({Chromogenic}, {Paper}, 'tipico', NULL);"));
        Assert.Throws<SqliteException>(() => Ejecutar(conexion,
            $"INSERT INTO afirmacion (proceso_id, valor_id, clasificacion, fuente) VALUES ({Chromogenic}, {Paper}, 'tipico', 'atlas');"));
        Assert.Empty(Afirmaciones.Leer(_bd, Chromogenic));
    }

    [Theory]
    [InlineData(UnknownSoporte)]
    [InlineData(167)]
    public void Unknown_no_se_clasifica(int idUnknown)
    {
        // RF-33.
        var error = Assert.Throws<InvalidOperationException>(() =>
            Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, idUnknown, Clasificacion.Excluyente, null));

        Assert.Contains(idUnknown.ToString(), error.Message);
        Assert.Contains("Unknown", error.Message);
        Assert.Empty(Afirmaciones.Leer(_bd, Chromogenic));
    }

    [Fact]
    public void Un_valor_o_un_proceso_que_no_estan_registrados_no_se_clasifican()
    {
        var valor = Assert.Throws<ArgumentException>(() =>
            Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Inexistente, Clasificacion.Tipico, null));
        var proceso = Assert.Throws<ArgumentException>(() =>
            Afirmaciones.ClasificarConCriterio(_bd, Inexistente, Paper, Clasificacion.Tipico, null));

        Assert.Contains(Inexistente.ToString(), valor.Message);
        Assert.Contains(Inexistente.ToString(), proceso.Message);
        Assert.Empty(Afirmaciones.Leer(_bd, Chromogenic));
    }

    [Fact]
    public void Una_clasificacion_fuera_de_las_tres_se_rechaza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Paper, (Clasificacion)99, null));

        Assert.Empty(Afirmaciones.Leer(_bd, Chromogenic));
    }

    private static void Ejecutar(SqliteConnection conexion, string sql)
    {
        using var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        comando.ExecuteNonQuery();
    }

    private static byte[] Fixture(string nombre) => File.ReadAllBytes(Path.Combine(Fixtures, nombre));
}
