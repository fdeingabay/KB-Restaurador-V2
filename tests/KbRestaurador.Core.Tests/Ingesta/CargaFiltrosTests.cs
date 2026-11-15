using System.Text;
using System.Text.Json.Nodes;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Ingesta;

/// <summary>
/// Con fixtures sintéticos que tienen la forma de la respuesta real de <c>filters</c> (secciones →
/// <c>types</c> → <c>items</c>) hasta que se sumen los reales (paso 3).
/// </summary>
public sealed class CargaFiltrosTests : IDisposable
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;
    private readonly Instantanea _instantanea;

    public CargaFiltrosTests()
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
    public void Registra_cada_faceta_y_cada_valor_del_recurso_con_su_id_y_su_nombre()
    {
        // AC-01: la cantidad de valores registrados de cada faceta es igual a la del recurso.
        var contenido = Fixture("filters.json");

        CargaFiltros.Cargar(_bd, _instantanea, contenido);

        var esperadas = FacetasDelRecurso(contenido);
        var registradas = CargaFiltros.Leer(_bd);
        Assert.Equal(esperadas.Select(f => f.Id).Order(), registradas.Select(f => f.Id));
        foreach (var faceta in registradas)
        {
            var esperada = esperadas.Single(f => f.Id == faceta.Id);
            Assert.Equal(esperada.Nombre, faceta.Nombre);
            Assert.Equal(esperada.Valores.Count, faceta.Valores.Count);
            Assert.Equal(esperada.Valores.OrderBy(v => v.Id), faceta.Valores);
        }
    }

    [Fact]
    public void Un_valor_que_no_existe_en_el_Atlas_queda_registrado_en_su_faceta()
    {
        // AC-01: el fixture trae el valor 9001, inventado, en Image Color/Tone (35).
        CargaFiltros.Cargar(_bd, _instantanea, Fixture("filters.json"));

        var faceta = CargaFiltros.Leer(_bd).Single(f => f.Id == 35);
        Assert.Contains(new ValorRegistrado(9001, "Invented test value"), faceta.Valores);
    }

    [Fact]
    public void Unknown_se_registra_como_cualquier_otro_valor()
    {
        // RF-33: queda fuera del vocabulario, pero se registra en la instantánea.
        CargaFiltros.Cargar(_bd, _instantanea, Fixture("filters.json"));

        var faceta = CargaFiltros.Leer(_bd).Single(f => f.Id == 31);
        Assert.Contains(new ValorRegistrado(143, "Unknown"), faceta.Valores);
    }

    [Fact]
    public void Los_nombres_se_registran_tal_cual_sin_corregir_mayusculas_ni_espacios()
    {
        CargaFiltros.Cargar(_bd, _instantanea, Fixture("filters.json"));

        var faceta = CargaFiltros.Leer(_bd).Single(f => f.Id == 7);
        Assert.Contains(new ValorRegistrado(83, "Glossy"), faceta.Valores);
        Assert.Contains(new ValorRegistrado(9002, "glossy  "), faceta.Valores);
        Assert.Equal("Layer Structure – Textured", CargaFiltros.Leer(_bd).Single(f => f.Id == 27).Nombre);
    }

    [Fact]
    public void Cada_faceta_y_cada_valor_remiten_a_la_instantanea()
    {
        // AC-05 (la parte de facetas y valores).
        CargaFiltros.Cargar(_bd, _instantanea, Fixture("filters.json"));

        using var conexion = _bd.AbrirConexion();
        Assert.Equal(9L, Escalar(conexion, "SELECT count(*) FROM faceta;"));
        Assert.Equal(20L, Escalar(conexion, "SELECT count(*) FROM valor;"));
        Assert.Equal(0L, Escalar(conexion,
            "SELECT count(*) FROM faceta WHERE instantanea_id NOT IN (SELECT id FROM instantanea);"));
        Assert.Equal(0L, Escalar(conexion,
            "SELECT count(*) FROM valor WHERE instantanea_id NOT IN (SELECT id FROM instantanea);"));
    }

    [Fact]
    public void Una_faceta_fuera_de_la_tabla_de_RF13_interrumpe_la_carga_sin_registrar_nada()
    {
        // AC-52: el mensaje nombra la faceta. Las facetas conocidas que venían antes tampoco quedan.
        var error = Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaFiltros.Cargar(_bd, _instantanea, Fixture("filters-faceta-desconocida.json")));

        Assert.Contains("43", error.Message);
        Assert.Contains("Invented Facet", error.Message);
        Assert.Empty(CargaFiltros.Leer(_bd));
        Assert.False(Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.EstaCompleta);
    }

    [Theory]
    [InlineData("no es JSON")]
    [InlineData("{}")]
    [InlineData("""[{"id": 1, "name": "Object View"}]""")]
    [InlineData("""[{"id": 1, "types": [{"name": "Primary Support", "items": []}]}]""")]
    [InlineData("""[{"id": 1, "types": [{"id": 31, "items": []}]}]""")]
    [InlineData("""[{"id": 1, "types": [{"id": 31, "name": "Primary Support"}]}]""")]
    [InlineData("""[{"id": 1, "types": [{"id": 31, "name": "Primary Support", "items": [{"name": "Paper"}]}]}]""")]
    [InlineData("""[{"id": 1, "types": [{"id": 31, "name": "Primary Support", "items": [{"id": 147}]}]}]""")]
    [InlineData("""[{"id": 1, "types": [{"id": 31, "name": "Primary Support", "items": [{"id": "147", "name": "Paper"}]}]}]""")]
    [InlineData("""[{"id": 1, "types": [{"id": 31, "name": "Primary Support", "items": [{"id": 147, "name": null}]}]}]""")]
    public void Un_recurso_sin_la_forma_esperada_interrumpe_la_carga_sin_registrar_nada(string json)
    {
        // RF-34: si algo no cierra, se interrumpe en vez de seguir; no se completa nada en silencio.
        Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaFiltros.Cargar(_bd, _instantanea, Encoding.UTF8.GetBytes(json)));

        Assert.Empty(CargaFiltros.Leer(_bd));
    }

    [Theory]
    [InlineData(
        """
        [{"id": 1, "name": "Object View", "types": [{"id": 31, "name": "Primary Support", "items": []}]},
         {"id": 2, "name": "Surface View", "types": [{"id": 31, "name": "Primary Support", "items": []}]}]
        """,
        new[] { "la faceta 31", "la sección 1", "la sección 2" })]
    [InlineData(
        """
        [{"id": 1, "name": "Object View", "types": [
            {"id": 31, "name": "Primary Support", "items": []}, {"id": 31, "name": "Primary Support", "items": []}]}]
        """,
        new[] { "la faceta 31", "la sección 1" })]
    [InlineData(
        """
        [{"id": 1, "name": "Object View", "types": [
            {"id": 31, "name": "Primary Support", "items": [{"id": 147, "name": "Paper"}]},
            {"id": 35, "name": "Image Color/Tone", "items": [{"id": 147, "name": "Paper"}]}]}]
        """,
        new[] { "el valor 147", "la faceta 31", "la faceta 35" })]
    [InlineData(
        """
        [{"id": 1, "name": "Object View", "types": [
            {"id": 31, "name": "Primary Support", "items": [{"id": 147, "name": "Paper"}, {"id": 147, "name": "Paper"}]}]}]
        """,
        new[] { "el valor 147", "la faceta 31" })]
    public void Un_id_repetido_interrumpe_la_carga_con_un_mensaje_que_nombra_el_dato_sin_registrar_nada(
        string json, string[] enElMensaje)
    {
        // RF-34: un id repetido es ambiguo (¿a qué faceta pertenece el valor?); se interrumpe
        // nombrando el dato y dónde aparece, en vez de dejar que falle la base.
        var error = Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaFiltros.Cargar(_bd, _instantanea, Encoding.UTF8.GetBytes(json)));

        foreach (var fragmento in enElMensaje)
        {
            Assert.Contains(fragmento, error.Message);
        }

        Assert.Empty(CargaFiltros.Leer(_bd));
    }

    private static byte[] Fixture(string nombre) => File.ReadAllBytes(Path.Combine(Fixtures, nombre));

    /// <summary>Lectura independiente del recurso, para comparar con lo registrado.</summary>
    private static List<FacetaRegistrada> FacetasDelRecurso(byte[] contenido) =>
        JsonNode.Parse(contenido)!.AsArray()
            .SelectMany(seccion => seccion!["types"]!.AsArray())
            .Select(tipo => new FacetaRegistrada(
                (int)tipo!["id"]!,
                (string)tipo["name"]!,
                tipo["items"]!.AsArray()
                    .Select(item => new ValorRegistrado((int)item!["id"]!, (string)item["name"]!))
                    .ToList()))
            .ToList();

    private static object? Escalar(Microsoft.Data.Sqlite.SqliteConnection conexion, string sql)
    {
        using var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        return comando.ExecuteScalar();
    }
}
