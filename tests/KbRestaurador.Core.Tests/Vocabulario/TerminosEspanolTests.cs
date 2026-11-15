using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.Core.Tests.Vocabulario;

/// <summary>
/// El término en español de cada valor del vocabulario, por su id (RF-12). Con el fixture sintético
/// de <c>filters</c>: 147 "Paper" y 143 "Unknown" en Primary Support (31), 167 "Unknown" en Image
/// Color/Tone (35).
/// </summary>
public sealed class TerminosEspanolTests : IDisposable
{
    private const int Paper = 147;
    private const int UnknownSoporte = 143;
    private const int UnknownColor = 167;
    private const int Inexistente = 999_999;

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;
    private readonly int _otroValor;

    public TerminosEspanolTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, instantanea, File.ReadAllBytes(Path.Combine(Fixtures, "filters.json")));

        // Cualquier otro valor del vocabulario, para ver que los términos no se mezclan.
        _otroValor = CargaFiltros.Leer(_bd)
            .SelectMany(f => f.Valores)
            .First(v => v.Id != Paper && v.Nombre != "Unknown")
            .Id;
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
    public void Un_valor_sin_termino_cargado_no_tiene_termino_en_espanol()
    {
        // RNF-07: ningún valor con un término que no haya cargado el restaurador.
        Assert.Null(TerminosEspanol.Leer(_bd, Paper));
    }

    [Fact]
    public void El_termino_se_guarda_tal_como_se_escribio()
    {
        TerminosEspanol.Fijar(_bd, Paper, "  papel  Baritado");

        Assert.Equal("  papel  Baritado", TerminosEspanol.Leer(Reabrir(), Paper));
    }

    [Fact]
    public void Al_modificar_el_termino_y_reabrir_se_lee_el_nuevo_y_no_el_anterior()
    {
        // AC-16.
        TerminosEspanol.Fijar(_bd, Paper, "Papel");

        TerminosEspanol.Fijar(_bd, Paper, "Soporte de papel");

        Assert.Equal("Soporte de papel", TerminosEspanol.Leer(Reabrir(), Paper));
    }

    [Fact]
    public void Al_borrar_el_termino_el_valor_queda_sin_termino_tambien_al_reabrir()
    {
        TerminosEspanol.Fijar(_bd, Paper, "Papel");

        TerminosEspanol.Borrar(_bd, Paper);

        Assert.Null(TerminosEspanol.Leer(_bd, Paper));
        Assert.Null(TerminosEspanol.Leer(Reabrir(), Paper));
    }

    [Fact]
    public void Borrar_un_valor_sin_termino_no_hace_nada()
    {
        TerminosEspanol.Borrar(_bd, Paper);

        Assert.Null(TerminosEspanol.Leer(_bd, Paper));
    }

    [Fact]
    public void Cada_valor_tiene_su_propio_termino()
    {
        TerminosEspanol.Fijar(_bd, Paper, "Papel");
        TerminosEspanol.Fijar(_bd, _otroValor, "Otro");

        TerminosEspanol.Borrar(_bd, _otroValor);

        Assert.Equal("Papel", TerminosEspanol.Leer(_bd, Paper));
        Assert.Null(TerminosEspanol.Leer(_bd, _otroValor));
    }

    [Theory]
    [InlineData(UnknownSoporte)]
    [InlineData(UnknownColor)]
    public void Unknown_no_admite_termino_porque_no_esta_en_el_vocabulario(int idUnknown)
    {
        // RF-33.
        var error = Assert.Throws<InvalidOperationException>(() =>
            TerminosEspanol.Fijar(_bd, idUnknown, "Desconocido"));

        Assert.Contains(idUnknown.ToString(), error.Message);
        Assert.Contains("Unknown", error.Message);
        Assert.Null(TerminosEspanol.Leer(_bd, idUnknown));
    }

    [Fact]
    public void Un_valor_que_no_esta_registrado_no_admite_termino()
    {
        var error = Assert.Throws<ArgumentException>(() => TerminosEspanol.Fijar(_bd, Inexistente, "Algo"));

        Assert.Contains(Inexistente.ToString(), error.Message);
        Assert.Null(TerminosEspanol.Leer(_bd, Inexistente));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Un_termino_en_blanco_se_rechaza_y_se_conserva_el_anterior(string enBlanco)
    {
        TerminosEspanol.Fijar(_bd, Paper, "Papel");

        Assert.Throws<ArgumentException>(() => TerminosEspanol.Fijar(_bd, Paper, enBlanco));

        Assert.Equal("Papel", TerminosEspanol.Leer(_bd, Paper));
    }

    [Fact]
    public void Un_termino_nulo_se_rechaza()
    {
        Assert.Throws<ArgumentNullException>(() => TerminosEspanol.Fijar(_bd, Paper, null!));
    }

    [Fact]
    public void Sin_terminos_cargados_la_lectura_de_todos_esta_vacia()
    {
        Assert.Empty(TerminosEspanol.LeerTodos(_bd));
    }

    [Fact]
    public void La_lectura_de_todos_da_solo_los_terminos_cargados_por_id_de_valor_tambien_al_reabrir()
    {
        TerminosEspanol.Fijar(_bd, Paper, "  papel  Baritado");
        TerminosEspanol.Fijar(_bd, _otroValor, "Otro");
        TerminosEspanol.Fijar(_bd, _otroValor, "Otro nuevo");

        var todos = TerminosEspanol.LeerTodos(Reabrir());

        Assert.Equal(2, todos.Count);
        Assert.Equal("  papel  Baritado", todos[Paper]);
        Assert.Equal("Otro nuevo", todos[_otroValor]);
    }

    [Fact]
    public void Un_termino_borrado_no_figura_en_la_lectura_de_todos()
    {
        TerminosEspanol.Fijar(_bd, Paper, "Papel");
        TerminosEspanol.Fijar(_bd, _otroValor, "Otro");

        TerminosEspanol.Borrar(_bd, _otroValor);

        Assert.Equal(new Dictionary<int, string> { [Paper] = "Papel" }, TerminosEspanol.LeerTodos(_bd));
    }
}
