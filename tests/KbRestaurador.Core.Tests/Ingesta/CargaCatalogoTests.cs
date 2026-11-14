using System.Text;
using System.Text.Json.Nodes;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Ingesta;

/// <summary>
/// Con un fixture sintético que tiene la forma de la respuesta real de <c>sections/with-relations</c>
/// (secciones → <c>image_types</c> → <c>images</c> → <c>subtypes</c>) hasta que se sumen los reales
/// (paso 3).
/// </summary>
public sealed class CargaCatalogoTests : IDisposable
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;
    private readonly Instantanea _instantanea;

    public CargaCatalogoTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        _instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public void Registra_cada_proceso_con_su_seccion_su_tipo_y_sus_especimenes_sin_faltantes_ni_sobrantes()
    {
        // AC-02: 0 procesos ni especímenes faltantes o sobrantes respecto del recurso.
        var contenido = Fixture("sections-with-relations.json");

        CargaCatalogo.Cargar(_bd, _instantanea, contenido);

        var esperados = ProcesosDelRecurso(contenido);
        var registrados = CargaCatalogo.Leer(_bd);
        Assert.Equal(esperados.Select(p => p.Id).Order(), registrados.Select(p => p.Id));
        foreach (var proceso in registrados)
        {
            var esperado = esperados.Single(p => p.Id == proceso.Id);
            Assert.Equal(esperado.Nombre, proceso.Nombre);
            Assert.Equal(esperado.Seccion, proceso.Seccion);
            Assert.Equal(esperado.Tipo, proceso.Tipo);
            Assert.Equal(esperado.Especimenes.OrderBy(e => e.Id), proceso.Especimenes);
        }

        Assert.Equal(19, registrados.Sum(p => p.Especimenes.Count));
    }

    [Fact]
    public void Un_proceso_que_no_existe_en_el_Atlas_queda_registrado_con_su_seccion_su_tipo_y_sus_especimenes()
    {
        // AC-02: el fixture trae el proceso 9001, inventado, en Photographic (8) / Chromogenic (59).
        CargaCatalogo.Cargar(_bd, _instantanea, Fixture("sections-with-relations.json"));

        var proceso = CargaCatalogo.Leer(_bd).Single(p => p.Id == 9001);
        Assert.Equal("Invented Test Process", proceso.Nombre);
        Assert.Equal(new SeccionRegistrada(8, "Photographic"), proceso.Seccion);
        Assert.Equal(new TipoRegistrado(59, "Chromogenic"), proceso.Tipo);
        Assert.Equal(
            [new EspecimenRegistrado(9101, "Invented specimen"), new EspecimenRegistrado(9102, "invented  specimen ")],
            proceso.Especimenes);
    }

    [Fact]
    public void Un_proceso_sin_especimenes_queda_registrado()
    {
        // No se pierde: el proceso 9003 del fixture no tiene subtypes.
        CargaCatalogo.Cargar(_bd, _instantanea, Fixture("sections-with-relations.json"));

        var proceso = CargaCatalogo.Leer(_bd).Single(p => p.Id == 9003);
        Assert.Equal("Invented Process Without Specimens", proceso.Nombre);
        Assert.Empty(proceso.Especimenes);
    }

    [Fact]
    public void Varios_procesos_del_mismo_tipo_quedan_cada_uno_con_sus_especimenes()
    {
        // En el Atlas, el tipo Chromogenic (59) tiene los procesos Chromogenic (163) y Chromogenic Film (167).
        CargaCatalogo.Cargar(_bd, _instantanea, Fixture("sections-with-relations.json"));

        var registrados = CargaCatalogo.Leer(_bd);
        var papel = registrados.Single(p => p.Id == 163);
        var pelicula = registrados.Single(p => p.Id == 167);
        Assert.Equal(new TipoRegistrado(59, "Chromogenic"), papel.Tipo);
        Assert.Equal(new TipoRegistrado(59, "Chromogenic"), pelicula.Tipo);
        Assert.Equal([655, 659, 663], papel.Especimenes.Select(e => e.Id));
        Assert.Equal([699, 703, 707], pelicula.Especimenes.Select(e => e.Id));
    }

    [Fact]
    public void Los_nombres_se_registran_tal_cual_sin_corregir()
    {
        // El Atlas llama "Dry Imbibition" al proceso del tipo "Dye Imbibition": no se corrige.
        CargaCatalogo.Cargar(_bd, _instantanea, Fixture("sections-with-relations.json"));

        var proceso = CargaCatalogo.Leer(_bd).Single(p => p.Id == 147);
        Assert.Equal("Dry Imbibition", proceso.Nombre);
        Assert.Equal(new TipoRegistrado(79, "Dye Imbibition"), proceso.Tipo);
        Assert.Contains(new EspecimenRegistrado(563, "Dye Transfer"), proceso.Especimenes);
    }

    [Fact]
    public void Cada_seccion_tipo_proceso_y_especimen_remite_a_la_instantanea()
    {
        // AC-05 (la parte de procesos y especímenes).
        CargaCatalogo.Cargar(_bd, _instantanea, Fixture("sections-with-relations.json"));

        using var conexion = _bd.AbrirConexion();
        Assert.Equal(3L, Escalar(conexion, "SELECT count(*) FROM seccion;"));
        Assert.Equal(4L, Escalar(conexion, "SELECT count(*) FROM tipo;"));
        Assert.Equal(9L, Escalar(conexion, "SELECT count(*) FROM proceso;"));
        Assert.Equal(19L, Escalar(conexion, "SELECT count(*) FROM especimen;"));
        foreach (var tabla in new[] { "seccion", "tipo", "proceso", "especimen" })
        {
            Assert.Equal(0L, Escalar(conexion,
                $"SELECT count(*) FROM {tabla} WHERE instantanea_id NOT IN (SELECT id FROM instantanea);"));
        }
    }

    [Theory]
    [InlineData("no es JSON")]
    [InlineData("{}")]
    [InlineData("""[{"name": "Digital", "image_types": []}]""")]
    [InlineData("""[{"id": "15", "name": "Digital", "image_types": []}]""")]
    [InlineData("""[{"id": 15, "image_types": []}]""")]
    [InlineData("""[{"id": 15, "name": "Digital"}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"name": "Inkjet", "images": []}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "images": []}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet"}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"name": "Inkjet", "subtypes": []}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "subtypes": []}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet"}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet", "subtypes": [{"name": "Dye on Porous, Matte"}]}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet", "subtypes": [{"id": "159", "name": "Dye on Porous, Matte"}]}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet", "subtypes": [{"id": 159}]}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet", "subtypes": [{"id": 159, "name": null}]}]}]}]""")]
    public void Un_recurso_sin_la_forma_esperada_interrumpe_la_carga_sin_registrar_nada(string json)
    {
        // RF-34: si algo no cierra, se interrumpe en vez de seguir; no se completa nada en silencio.
        Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaCatalogo.Cargar(_bd, _instantanea, Encoding.UTF8.GetBytes(json)));

        Assert.Empty(CargaCatalogo.Leer(_bd));
        using var conexion = _bd.AbrirConexion();
        Assert.Equal(0L, Escalar(conexion, "SELECT count(*) FROM seccion;"));
        Assert.Equal(0L, Escalar(conexion, "SELECT count(*) FROM tipo;"));
    }

    [Theory]
    [InlineData(
        """[{"id": 15, "name": "Digital", "image_types": []}, {"id": 15, "name": "Digital", "image_types": []}]""",
        new[] { "la sección 15" })]
    [InlineData(
        """
        [{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": []}]},
         {"id": 11, "name": "Photomechanical", "image_types": [{"id": 143, "name": "Inkjet", "images": []}]}]
        """,
        new[] { "el tipo 143", "la sección 15", "la sección 11" })]
    [InlineData(
        """
        [{"id": 15, "name": "Digital", "image_types": [
            {"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet", "subtypes": []}]},
            {"id": 147, "name": "Thermal", "images": [{"id": 47, "name": "Inkjet", "subtypes": []}]}]}]
        """,
        new[] { "el proceso 47", "el tipo 143", "el tipo 147" })]
    [InlineData(
        """
        [{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [
            {"id": 47, "name": "Inkjet", "subtypes": [{"id": 159, "name": "Dye on Porous, Matte"}]},
            {"id": 51, "name": "Solid Inkjet", "subtypes": [{"id": 159, "name": "Dye on Porous, Matte"}]}]}]}]
        """,
        new[] { "el espécimen 159", "el proceso 47", "el proceso 51" })]
    [InlineData(
        """
        [{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [
            {"id": 47, "name": "Inkjet", "subtypes": [
                {"id": 159, "name": "Dye on Porous, Matte"}, {"id": 159, "name": "Dye on Porous, Matte"}]}]}]}]
        """,
        new[] { "el espécimen 159", "el proceso 47" })]
    public void Un_id_repetido_interrumpe_la_carga_con_un_mensaje_que_nombra_el_dato_sin_registrar_nada(
        string json, string[] enElMensaje)
    {
        // RF-34: un id repetido es ambiguo (¿a qué proceso pertenece el espécimen?); se interrumpe
        // nombrando el dato y dónde aparece, en vez de dejar que falle la base.
        var error = Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaCatalogo.Cargar(_bd, _instantanea, Encoding.UTF8.GetBytes(json)));

        foreach (var fragmento in enElMensaje)
        {
            Assert.Contains(fragmento, error.Message);
        }

        Assert.Empty(CargaCatalogo.Leer(_bd));
        using var conexion = _bd.AbrirConexion();
        Assert.Equal(0L, Escalar(conexion, "SELECT count(*) FROM seccion;"));
        Assert.Equal(0L, Escalar(conexion, "SELECT count(*) FROM tipo;"));
    }

    private static byte[] Fixture(string nombre) => File.ReadAllBytes(Path.Combine(Fixtures, nombre));

    /// <summary>Lectura independiente del recurso, para comparar con lo registrado.</summary>
    private static List<ProcesoRegistrado> ProcesosDelRecurso(byte[] contenido) =>
        JsonNode.Parse(contenido)!.AsArray()
            .SelectMany(seccion => seccion!["image_types"]!.AsArray().SelectMany(tipo => tipo!["images"]!.AsArray()
                .Select(proceso => new ProcesoRegistrado(
                    (int)proceso!["id"]!,
                    (string)proceso["name"]!,
                    new SeccionRegistrada((int)seccion["id"]!, (string)seccion["name"]!),
                    new TipoRegistrado((int)tipo["id"]!, (string)tipo["name"]!),
                    proceso["subtypes"]!.AsArray()
                        .Select(e => new EspecimenRegistrado((int)e!["id"]!, (string)e["name"]!))
                        .ToList()))))
            .ToList();

    private static object? Escalar(Microsoft.Data.Sqlite.SqliteConnection conexion, string sql)
    {
        using var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        return comando.ExecuteScalar();
    }
}
