using System.Text;
using System.Text.Json.Nodes;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Ingesta;

/// <summary>
/// Con fixtures sintéticos que tienen la forma de la respuesta real de <c>process-search</c> (el mismo
/// árbol que <c>sections/with-relations</c>, recortado a los especímenes que tienen el valor: secciones →
/// <c>image_types</c> → <c>images</c> → <c>subtypes</c>) hasta que se sumen los reales (paso 3). Antes de
/// cada búsqueda se cargan <c>filters.json</c> y <c>sections-with-relations.json</c>, como en la ingesta.
/// </summary>
public sealed class CargaMatrizTests : IDisposable
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;
    private readonly Instantanea _instantanea;

    public CargaMatrizTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        _instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, _instantanea, Fixture("filters.json"));
        CargaCatalogo.Cargar(_bd, _instantanea, Fixture("sections-with-relations.json"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public void Registra_los_especimenes_con_el_valor_sin_faltantes_ni_sobrantes()
    {
        // AC-03: la lista de especímenes registrados con el valor coincide exactamente con el recurso.
        var contenido = Fixture("process-search-147.json");

        CargaMatriz.Cargar(_bd, _instantanea, 147, contenido);

        Assert.Equal(EspecimenesDelRecurso(contenido).Order(), CargaMatriz.EspecimenesConValor(_bd, 147));
        Assert.Equal([4, 5, 11, 155, 159, 563, 655, 663, 9101, 9102], CargaMatriz.EspecimenesConValor(_bd, 147));
    }

    [Fact]
    public void Cada_valor_queda_con_sus_propios_especimenes()
    {
        CargaMatriz.Cargar(_bd, _instantanea, 147, Fixture("process-search-147.json"));
        CargaMatriz.Cargar(_bd, _instantanea, 143, Fixture("process-search-143.json"));

        Assert.Equal([4, 5, 11, 155, 159, 563, 655, 663, 9101, 9102], CargaMatriz.EspecimenesConValor(_bd, 147));
        Assert.Equal([151, 183], CargaMatriz.EspecimenesConValor(_bd, 143));
        Assert.Empty(CargaMatriz.EspecimenesConValor(_bd, 75));
    }

    [Fact]
    public void Unknown_se_registra_como_cualquier_otro_valor()
    {
        // RF-33: Unknown se registra; recién el vocabulario lo deja afuera. El valor 143 es Unknown en
        // Primary Support.
        CargaMatriz.Cargar(_bd, _instantanea, 143, Fixture("process-search-143.json"));

        Assert.Equal([151, 183], CargaMatriz.EspecimenesConValor(_bd, 143));
    }

    [Fact]
    public void Una_busqueda_sin_resultados_deja_el_valor_sin_especimenes()
    {
        // El valor 9001, inventado, no lo tiene ningún espécimen: no es un error ni algo excluyente.
        CargaMatriz.Cargar(_bd, _instantanea, 9001, Fixture("process-search-9001.json"));

        Assert.Empty(CargaMatriz.EspecimenesConValor(_bd, 9001));
    }

    [Fact]
    public void Cada_entrada_de_la_matriz_remite_a_la_instantanea()
    {
        // AC-05 (la parte de la matriz).
        CargaMatriz.Cargar(_bd, _instantanea, 147, Fixture("process-search-147.json"));
        CargaMatriz.Cargar(_bd, _instantanea, 143, Fixture("process-search-143.json"));

        using var conexion = _bd.AbrirConexion();
        Assert.Equal(12L, Escalar(conexion, "SELECT count(*) FROM matriz;"));
        Assert.Equal(0L, Escalar(conexion,
            "SELECT count(*) FROM matriz WHERE instantanea_id NOT IN (SELECT id FROM instantanea);"));
    }

    [Fact]
    public void Un_especimen_que_no_esta_en_el_catalogo_interrumpe_la_carga_nombrandolo_sin_registrar_nada()
    {
        // AC-53: el fixture nombra el espécimen 9999, que no está en el catálogo, junto a otros que sí.
        var error = Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaMatriz.Cargar(_bd, _instantanea, 147, Fixture("process-search-especimen-desconocido.json")));

        Assert.Contains("el espécimen 9999", error.Message);
        Assert.Contains("el valor 147", error.Message);
        Assert.Empty(CargaMatriz.EspecimenesConValor(_bd, 147));
        Assert.False(_instantanea.EstaCompleta);
    }

    [Fact]
    public void Un_especimen_bajo_otro_proceso_que_el_del_catalogo_interrumpe_la_carga_nombrando_los_dos()
    {
        // RF-34: el catálogo pone el espécimen 655 en Chromogenic (163); si la búsqueda lo pone en
        // Chromogenic Film (167), no cierra.
        const string json = """
            [{"id": 8, "name": "Photographic", "image_types": [{"id": 59, "name": "Chromogenic", "images": [
                {"id": 163, "name": "Chromogenic", "image_url": null, "subtypes": [{"id": 659, "name": "Glossy"}]},
                {"id": 167, "name": "Chromogenic Film", "image_url": null, "subtypes": [{"id": 655, "name": "Glossy"}]}]}]}]
            """;

        var error = Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaMatriz.Cargar(_bd, _instantanea, 147, Encoding.UTF8.GetBytes(json)));

        Assert.Contains("el espécimen 655", error.Message);
        Assert.Contains("el proceso 163", error.Message);
        Assert.Contains("el proceso 167", error.Message);
        Assert.Empty(CargaMatriz.EspecimenesConValor(_bd, 147));
    }

    [Fact]
    public void Un_valor_que_no_esta_en_filters_interrumpe_la_carga_nombrandolo_sin_registrar_nada()
    {
        // RF-34: la búsqueda tiene que ser de un valor registrado de filters.
        var error = Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaMatriz.Cargar(_bd, _instantanea, 8888, Fixture("process-search-143.json")));

        Assert.Contains("el valor 8888", error.Message);
        Assert.Empty(CargaMatriz.EspecimenesConValor(_bd, 8888));
    }

    [Theory]
    [InlineData(
        """
        [{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [
            {"id": 47, "name": "Inkjet", "image_url": null, "subtypes": [
                {"id": 159, "name": "Dye on Porous, Matte"}, {"id": 159, "name": "Dye on Porous, Matte"}]}]}]}]
        """)]
    [InlineData(
        """
        [{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [
            {"id": 47, "name": "Inkjet", "image_url": null, "subtypes": [{"id": 159, "name": "Dye on Porous, Matte"}]},
            {"id": 47, "name": "Inkjet", "image_url": null, "subtypes": [{"id": 159, "name": "Dye on Porous, Matte"}]}]}]}]
        """)]
    public void Un_especimen_repetido_interrumpe_la_carga_nombrandolo_sin_registrar_nada(string json)
    {
        // RF-34: igual que en el catálogo, un id repetido no se pasa por alto.
        var error = Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaMatriz.Cargar(_bd, _instantanea, 147, Encoding.UTF8.GetBytes(json)));

        Assert.Contains("el espécimen 159", error.Message);
        Assert.Empty(CargaMatriz.EspecimenesConValor(_bd, 147));
    }

    [Theory]
    [InlineData("no es JSON")]
    [InlineData("{}")]
    [InlineData("""[{"name": "Digital", "image_types": []}]""")]
    [InlineData("""[{"id": 15, "name": "Digital"}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": {}}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet"}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"name": "Inkjet", "subtypes": []}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": "47", "name": "Inkjet", "subtypes": []}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet"}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet", "subtypes": [{"name": "Dye on Porous, Matte"}]}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet", "subtypes": [{"id": "159", "name": "Dye on Porous, Matte"}]}]}]}]""")]
    [InlineData("""[{"id": 15, "name": "Digital", "image_types": [{"id": 143, "name": "Inkjet", "images": [{"id": 47, "name": "Inkjet", "subtypes": [{"id": 159.5, "name": "Dye on Porous, Matte"}]}]}]}]""")]
    public void Un_recurso_sin_la_forma_esperada_interrumpe_la_carga_sin_registrar_nada(string json)
    {
        // RF-34: si algo no cierra, se interrumpe en vez de seguir.
        Assert.Throws<IngestaInterrumpidaException>(() =>
            CargaMatriz.Cargar(_bd, _instantanea, 147, Encoding.UTF8.GetBytes(json)));

        Assert.Empty(CargaMatriz.EspecimenesConValor(_bd, 147));
    }

    private static byte[] Fixture(string nombre) => File.ReadAllBytes(Path.Combine(Fixtures, nombre));

    /// <summary>Lectura independiente del recurso, para comparar con lo registrado.</summary>
    private static List<int> EspecimenesDelRecurso(byte[] contenido) =>
        JsonNode.Parse(contenido)!.AsArray()
            .SelectMany(seccion => seccion!["image_types"]!.AsArray())
            .SelectMany(tipo => tipo!["images"]!.AsArray())
            .SelectMany(proceso => proceso!["subtypes"]!.AsArray())
            .Select(especimen => (int)especimen!["id"]!)
            .ToList();

    private static object? Escalar(Microsoft.Data.Sqlite.SqliteConnection conexion, string sql)
    {
        using var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        return comando.ExecuteScalar();
    }
}
