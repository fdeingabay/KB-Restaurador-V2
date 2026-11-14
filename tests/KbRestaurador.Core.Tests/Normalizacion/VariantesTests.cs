using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Normalizacion;

namespace KbRestaurador.Core.Tests.Normalizacion;

public sealed class VariantesTests : IDisposable
{
    private const string Color = "color";
    private const string Brillo = "brillo";

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly Variantes _variantes;

    public VariantesTests()
    {
        _variantes = new Variantes(BaseDeDatos.Abrir(_carpeta));
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    /// <summary>Otra instancia sobre la misma carpeta, como al cerrar y reabrir la aplicación.</summary>
    private Variantes Reabrir() => new(BaseDeDatos.Abrir(_carpeta));

    [Fact]
    public void Un_valor_sin_decision_es_su_propio_canonico()
    {
        Assert.Equal("Brwon", _variantes.Canonico(Color, "Brwon"));
        Assert.False(_variantes.EstaResuelto(Color, ["Brown", "Brwon"]));
    }

    [Fact]
    public void Al_rechazar_un_grupo_sus_valores_quedan_distintos_y_el_grupo_resuelto()
    {
        // AC-11.
        _variantes.Rechazar(Color, ["Brown", "Brwon"]);

        Assert.Equal("Brown", _variantes.Canonico(Color, "Brown"));
        Assert.Equal("Brwon", _variantes.Canonico(Color, "Brwon"));
        Assert.True(_variantes.EstaResuelto(Color, ["Brown", "Brwon"]));
    }

    [Fact]
    public void Solo_los_valores_marcados_quedan_como_alias()
    {
        // AC-12.
        _variantes.Resolver(Color, ["A", "B", "C"], canonico: "A", alias: ["B"]);

        Assert.Equal("A", _variantes.Canonico(Color, "A"));
        Assert.Equal("A", _variantes.Canonico(Color, "B"));
        Assert.Equal("C", _variantes.Canonico(Color, "C"));
        Assert.True(_variantes.EstaResuelto(Color, ["A", "B", "C"]));
    }

    [Fact]
    public void Los_valores_que_difieren_en_mayusculas_son_distintos_hasta_que_se_resuelven()
    {
        _variantes.Resolver(Color, ["black", "Black"], canonico: "Black", alias: ["black"]);

        Assert.Equal("Black", _variantes.Canonico(Color, "black"));
        Assert.Equal("Black", _variantes.Canonico(Color, "Black"));
        Assert.Equal("BLACK", _variantes.Canonico(Color, "BLACK"));
    }

    [Fact]
    public void Las_decisiones_se_conservan_al_reabrir()
    {
        _variantes.Resolver(Color, ["A", "B", "C"], canonico: "A", alias: ["B"]);
        _variantes.Rechazar(Color, ["Brown", "Brwon"]);

        var reabiertas = Reabrir();

        Assert.Equal("A", reabiertas.Canonico(Color, "B"));
        Assert.Equal("C", reabiertas.Canonico(Color, "C"));
        Assert.True(reabiertas.EstaResuelto(Color, ["A", "B", "C"]));
        Assert.True(reabiertas.EstaResuelto(Color, ["Brown", "Brwon"]));
    }

    [Fact]
    public void Un_grupo_resuelto_no_se_vuelve_a_resolver()
    {
        // Elegir el canónico es definitivo (revertir está fuera de alcance).
        _variantes.Resolver(Color, ["Brown", "Brwon"], canonico: "Brown", alias: ["Brwon"]);

        Assert.Throws<InvalidOperationException>(() =>
            _variantes.Resolver(Color, ["Brown", "Brwon"], canonico: "Brwon", alias: ["Brown"]));
        Assert.Throws<InvalidOperationException>(() => _variantes.Rechazar(Color, ["Brown", "Brwon"]));

        Assert.Equal("Brown", _variantes.Canonico(Color, "Brwon"));
        Assert.Equal("Brown", _variantes.Canonico(Color, "Brown"));
    }

    [Fact]
    public void Un_grupo_con_un_valor_ya_arbitrado_falla_sin_guardar_nada()
    {
        _variantes.Rechazar(Color, ["A", "B"]);

        Assert.Throws<InvalidOperationException>(() =>
            _variantes.Resolver(Color, ["C", "B"], canonico: "C", alias: ["B"]));

        // Nada quedó a medias: C sigue sin decisión y se puede arbitrar.
        Assert.Equal("B", _variantes.Canonico(Color, "B"));
        Assert.False(_variantes.EstaResuelto(Color, ["C"]));
        _variantes.Rechazar(Color, ["C", "D"]);
        Assert.True(_variantes.EstaResuelto(Color, ["C", "D"]));
    }

    public static TheoryData<string[], string, string[]> DecisionesInvalidas => new()
    {
        { ["A", "B"], "Z", ["B"] },           // el canónico no está en el grupo
        { ["A", "B"], "A", ["Z"] },           // un alias no está en el grupo
        { ["A", "B"], "A", ["A"] },           // el canónico marcado como su propio alias
        { ["A", "B", "C"], "A", ["B", "B"] }, // un alias repetido
        { ["A"], "A", [] },                   // un grupo de un solo valor
        { ["A", "B", "A"], "A", ["B"] },      // un valor repetido en el grupo
    };

    [Theory]
    [MemberData(nameof(DecisionesInvalidas))]
    public void Una_decision_invalida_falla_sin_guardar_nada(string[] grupo, string canonico, string[] alias)
    {
        Assert.Throws<ArgumentException>(() => _variantes.Resolver(Color, grupo, canonico, alias));

        foreach (var valor in grupo.Concat(alias).Append(canonico))
        {
            Assert.Equal(valor, _variantes.Canonico(Color, valor));
        }

        // El mismo grupo se puede arbitrar después: no quedó ninguna fila.
        _variantes.Rechazar(Color, ["A", "B"]);
        Assert.True(_variantes.EstaResuelto(Color, ["A", "B"]));
    }

    public static TheoryData<string[]> GruposInvalidos => new()
    {
        { ["A"] },           // un grupo de un solo valor
        { ["A", "B", "A"] }, // un valor repetido en el grupo
    };

    [Theory]
    [MemberData(nameof(GruposInvalidos))]
    public void Rechazar_un_grupo_invalido_falla(string[] grupo)
    {
        Assert.Throws<ArgumentException>(() => _variantes.Rechazar(Color, grupo));
        Assert.False(_variantes.EstaResuelto(Color, ["A", "B"]));
    }

    [Fact]
    public void Cada_faceta_se_resuelve_por_separado()
    {
        _variantes.Resolver(Color, ["Brown", "Brwon"], canonico: "Brown", alias: ["Brwon"]);

        Assert.Equal("Brwon", _variantes.Canonico(Brillo, "Brwon"));
        Assert.False(_variantes.EstaResuelto(Brillo, ["Brown", "Brwon"]));

        _variantes.Resolver(Brillo, ["Brown", "Brwon"], canonico: "Brwon", alias: ["Brown"]);

        Assert.Equal("Brown", _variantes.Canonico(Color, "Brwon"));
        Assert.Equal("Brwon", _variantes.Canonico(Brillo, "Brown"));
    }

    [Fact]
    public void Con_todos_los_grupos_resueltos_cada_valor_queda_una_sola_vez_con_su_canonico()
    {
        // AC-14 (parte del núcleo): la ficha del paso 10 muestra los valores ya mapeados.
        string[] valores =
            ["Brown", "black", "Applied Color", "Brwon", "Black", "Applied color", "Green", "Applied  Color"];

        var grupos = DetectorVariantes.Agrupar(valores);
        foreach (var grupo in grupos)
        {
            _variantes.Resolver(Color, grupo, canonico: grupo[0], alias: grupo.Skip(1).ToArray());
        }

        Assert.All(grupos, g => Assert.True(_variantes.EstaResuelto(Color, g)));
        Assert.Equal(
            ["Brown", "black", "Applied Color", "Green"],
            valores.Select(v => _variantes.Canonico(Color, v)).Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public void Un_canonico_no_tiene_termino_en_espanol_hasta_que_se_carga()
    {
        Assert.Null(_variantes.TerminoEspanol(Color, "Brown"));
    }

    [Fact]
    public void El_termino_en_espanol_modificado_se_conserva_al_reabrir()
    {
        // AC-16.
        _variantes.FijarTerminoEspanol(Color, "Brown", "Marrón");
        _variantes.FijarTerminoEspanol(Color, "Brown", "Pardo");

        Assert.Equal("Pardo", Reabrir().TerminoEspanol(Color, "Brown"));
    }

    [Fact]
    public void El_termino_en_espanol_se_guarda_tal_como_se_escribio()
    {
        _variantes.FijarTerminoEspanol(Color, "Brown", "  marrón  claro ");

        Assert.Equal("  marrón  claro ", _variantes.TerminoEspanol(Color, "Brown"));
    }

    [Fact]
    public void El_termino_en_espanol_se_borra_con_null()
    {
        _variantes.FijarTerminoEspanol(Color, "Brown", "Marrón");
        _variantes.FijarTerminoEspanol(Color, "Brown", null);

        Assert.Null(Reabrir().TerminoEspanol(Color, "Brown"));
    }

    [Fact]
    public void El_termino_en_espanol_es_de_cada_faceta()
    {
        _variantes.FijarTerminoEspanol(Color, "Brown", "Marrón");

        Assert.Null(_variantes.TerminoEspanol(Brillo, "Brown"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Un_termino_en_espanol_en_blanco_no_se_guarda(string termino)
    {
        _variantes.FijarTerminoEspanol(Color, "Brown", "Marrón");

        Assert.Throws<ArgumentException>(() => _variantes.FijarTerminoEspanol(Color, "Brown", termino));
        Assert.Equal("Marrón", _variantes.TerminoEspanol(Color, "Brown"));
    }

    [Fact]
    public void Un_alias_no_admite_termino_en_espanol()
    {
        // RF-12: el término en español es de los canónicos.
        _variantes.Resolver(Color, ["Brown", "Brwon"], canonico: "Brown", alias: ["Brwon"]);

        Assert.Throws<InvalidOperationException>(() =>
            _variantes.FijarTerminoEspanol(Color, "Brwon", "Marrón"));
        Assert.Null(_variantes.TerminoEspanol(Color, "Brwon"));
    }

    [Fact]
    public void Un_valor_con_termino_en_espanol_no_pasa_a_alias_sin_borrarlo_antes()
    {
        // Moverlo al canónico sería fusionar sin preguntar; descartarlo, perder lo que cargó.
        _variantes.FijarTerminoEspanol(Color, "Brwon", "Marrón");

        Assert.Throws<InvalidOperationException>(() =>
            _variantes.Resolver(Color, ["Brown", "Brwon"], canonico: "Brown", alias: ["Brwon"]));
        Assert.False(_variantes.EstaResuelto(Color, ["Brown", "Brwon"]));
        Assert.Equal("Marrón", _variantes.TerminoEspanol(Color, "Brwon"));

        _variantes.FijarTerminoEspanol(Color, "Brwon", null);
        _variantes.Resolver(Color, ["Brown", "Brwon"], canonico: "Brown", alias: ["Brwon"]);
        Assert.Equal("Brown", _variantes.Canonico(Color, "Brwon"));
    }

    [Fact]
    public void El_canonico_conserva_su_termino_en_espanol_al_resolver()
    {
        _variantes.FijarTerminoEspanol(Color, "Brown", "Marrón");

        _variantes.Resolver(Color, ["Brown", "Brwon"], canonico: "Brown", alias: ["Brwon"]);

        Assert.Equal("Marrón", _variantes.TerminoEspanol(Color, "Brown"));
    }
}
