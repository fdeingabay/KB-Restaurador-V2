using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Curaduria;

/// <summary>
/// Marcas de acervo (RF-21) y filtro de la lista de procesos por acervo (RF-22) y por nombre (RF-23).
/// Con <c>filters.json</c> y <c>sections-with-relations.json</c> sintéticos. Procesos: 4 Intaglio,
/// 43 Continuous Inkjet, 47 Inkjet, 51 Solid Inkjet, 147 Dry Imbibition, 163 Chromogenic,
/// 167 Chromogenic Film, 9001 Invented Test Process, 9003 Invented Process Without Specimens.
/// </summary>
public sealed class AcervoTests : IDisposable
{
    private const int Intaglio = 4;
    private const int ContinuousInkjet = 43;
    private const int Inkjet = 47;
    private const int SolidInkjet = 51;
    private const int Chromogenic = 163;
    private const int ChromogenicFilm = 167;
    private const int Inexistente = 999_999;

    private static readonly int[] Todos = [4, 43, 47, 51, 147, 163, 167, 9001, 9003];

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;

    public AcervoTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, instantanea, File.ReadAllBytes(Path.Combine(Fixtures, "filters.json")));
        CargaCatalogo.Cargar(_bd, instantanea, File.ReadAllBytes(Path.Combine(Fixtures, "sections-with-relations.json")));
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

    /// <summary>Los ids de los procesos del catálogo que muestra la lista con ese filtro, en orden.</summary>
    private IEnumerable<int> Lista(FiltroProcesos filtro)
    {
        var acervo = Acervo.Leer(_bd);
        return CargaCatalogo.Leer(_bd).Where(p => filtro.Incluye(p, acervo)).Select(p => p.Id);
    }

    // RF-21: marcar y desmarcar.

    [Fact]
    public void Sin_marcas_el_acervo_esta_vacio()
    {
        Assert.Empty(Acervo.Leer(_bd));
    }

    [Fact]
    public void Sin_marcas_el_acervo_tambien_esta_vacio_en_una_base_vacia()
    {
        var vacia = BaseDeDatos.Abrir(new CarpetaDatos(Path.Combine(_carpeta.Ruta, "vacia")));

        Assert.Empty(Acervo.Leer(vacia));
    }

    [Fact]
    public void Los_procesos_marcados_quedan_en_el_acervo_al_reabrir()
    {
        // RNF-05: cada marca se guarda en su transacción, así un cierre abrupto no la pierde.
        Acervo.Marcar(_bd, Chromogenic);
        Acervo.Marcar(_bd, Intaglio);

        Assert.Equal([Intaglio, Chromogenic], Acervo.Leer(Reabrir()).Order());
    }

    [Fact]
    public void Marcar_dos_veces_el_mismo_proceso_lo_deja_marcado_una_vez()
    {
        Acervo.Marcar(_bd, Chromogenic);

        Acervo.Marcar(_bd, Chromogenic);

        Assert.Equal([Chromogenic], Acervo.Leer(Reabrir()));
    }

    [Fact]
    public void Desmarcar_saca_al_proceso_del_acervo_y_deja_a_los_demas()
    {
        Acervo.Marcar(_bd, Chromogenic);
        Acervo.Marcar(_bd, Intaglio);

        Acervo.Desmarcar(_bd, Chromogenic);

        Assert.Equal([Intaglio], Acervo.Leer(Reabrir()));
    }

    [Fact]
    public void Desmarcar_un_proceso_no_marcado_no_hace_nada()
    {
        Acervo.Marcar(_bd, Intaglio);

        Acervo.Desmarcar(_bd, Chromogenic);

        Assert.Equal([Intaglio], Acervo.Leer(Reabrir()));
    }

    [Fact]
    public void Un_proceso_no_registrado_no_se_marca()
    {
        Acervo.Marcar(_bd, Intaglio);

        Assert.Throws<ArgumentException>(() => Acervo.Marcar(_bd, Inexistente));
        Assert.Equal([Intaglio], Acervo.Leer(Reabrir()));
    }

    // RF-22: filtro por acervo.

    [Fact]
    public void Sin_filtro_la_lista_muestra_todos_los_procesos()
    {
        Acervo.Marcar(_bd, Chromogenic);

        Assert.Equal(Todos, Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: null)));
    }

    [Fact]
    public void Con_el_filtro_de_acervo_la_lista_muestra_exactamente_los_N_marcados()
    {
        // AC-28.
        Acervo.Marcar(_bd, Chromogenic);
        Acervo.Marcar(_bd, Intaglio);
        Acervo.Marcar(_bd, SolidInkjet);

        Assert.Equal([Intaglio, SolidInkjet, Chromogenic], Lista(new FiltroProcesos(SoloAcervo: true, Fragmento: null)));
    }

    [Fact]
    public void Con_el_filtro_de_acervo_y_nada_marcado_la_lista_queda_vacia()
    {
        Assert.Empty(Lista(new FiltroProcesos(SoloAcervo: true, Fragmento: null)));
    }

    [Fact]
    public void Con_el_filtro_de_acervo_activo_desmarcar_uno_deja_N_menos_1_sin_ese_proceso()
    {
        // AC-29.
        var filtro = new FiltroProcesos(SoloAcervo: true, Fragmento: null);
        Acervo.Marcar(_bd, Chromogenic);
        Acervo.Marcar(_bd, Intaglio);
        Acervo.Marcar(_bd, SolidInkjet);
        Assert.Equal(3, Lista(filtro).Count());

        Acervo.Desmarcar(_bd, SolidInkjet);

        Assert.Equal([Intaglio, Chromogenic], Lista(filtro));
    }

    // RF-23: búsqueda por parte del nombre.

    [Theory]
    [InlineData("inkjet")]
    [InlineData("INKJET")]
    [InlineData("InKjEt")]
    public void La_busqueda_muestra_exactamente_los_procesos_cuyo_nombre_contiene_el_fragmento_sin_distinguir_mayusculas(string fragmento)
    {
        // AC-30: 0 faltantes y 0 sobrantes.
        Assert.Equal([ContinuousInkjet, Inkjet, SolidInkjet], Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: fragmento)));
    }

    [Fact]
    public void La_busqueda_encuentra_el_fragmento_en_cualquier_parte_del_nombre()
    {
        Assert.Equal([Chromogenic, ChromogenicFilm], Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: "romog")));
        Assert.Equal([ChromogenicFilm], Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: "film")));
    }

    [Fact]
    public void Un_fragmento_que_ningun_nombre_contiene_deja_la_lista_vacia()
    {
        Assert.Empty(Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: "daguerreotype")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Sin_fragmento_la_busqueda_no_filtra(string? fragmento)
    {
        Assert.Equal(Todos, Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: fragmento)));
    }

    [Fact]
    public void El_fragmento_se_busca_tal_cual_sin_recortar_espacios()
    {
        // " inkjet" está en "Continuous Inkjet" y "Solid Inkjet", pero no al comienzo de "Inkjet".
        Assert.Equal([ContinuousInkjet, SolidInkjet], Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: " inkjet")));
    }

    [Fact]
    public void La_busqueda_no_mira_la_seccion_ni_el_tipo()
    {
        // "Photographic" es una sección y "Dye Imbibition", el tipo de Dry Imbibition.
        Assert.Empty(Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: "photographic")));
        Assert.Empty(Lista(new FiltroProcesos(SoloAcervo: false, Fragmento: "dye")));
    }

    [Fact]
    public void La_busqueda_y_el_filtro_de_acervo_se_combinan()
    {
        Acervo.Marcar(_bd, Chromogenic);
        Acervo.Marcar(_bd, Inkjet);
        Acervo.Marcar(_bd, Intaglio);

        Assert.Equal([Inkjet], Lista(new FiltroProcesos(SoloAcervo: true, Fragmento: "inkjet")));
    }
}
