using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Validacion;

namespace KbRestaurador.Core.Tests.Validacion;

/// <summary>
/// El conjunto de control: obras que el restaurador ya dictaminó, cada una con su proceso y los valores
/// observados, uno o más por faceta observada (RF-25 a RF-28). Con <c>filters.json</c> y
/// <c>sections-with-relations.json</c> sintéticos.
/// </summary>
public sealed class ConjuntoControlTests : IDisposable
{
    private const int Chromogenic = 163;
    private const int Intaglio = 4;
    private const int Paper = 147;
    private const int Matte = 75;
    private const int Glossy = 83;
    private const int PurpleRed = 171;
    private const int UnknownSoporte = 143;
    private const int Inexistente = 999_999;

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;

    public ConjuntoControlTests()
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

    [Fact]
    public void Recien_ingestada_el_conjunto_de_control_esta_vacio()
    {
        Assert.Empty(ConjuntoControl.Leer(_bd));
    }

    [Fact]
    public void Una_obra_con_varios_valores_en_una_faceta_conserva_su_proceso_y_sus_valores_al_reabrir()
    {
        // AC-33: valores en algunas facetas y dos en Surface Sheen (75 Matte, 83 Glossy). Las demás
        // facetas quedan sin observar. Los valores se leen ordenados por id.
        var id = ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, Glossy, Matte]);

        var obra = Assert.Single(ConjuntoControl.Leer(Reabrir()));
        Assert.Equal(id, obra.Id);
        Assert.Equal(Chromogenic, obra.IdProceso);
        Assert.Equal([Matte, Glossy, Paper], obra.IdsValores);
    }

    [Fact]
    public void Cada_obra_tiene_su_id_y_se_leen_ordenadas_por_id()
    {
        var primera = ConjuntoControl.Agregar(_bd, Chromogenic, [Paper]);
        var segunda = ConjuntoControl.Agregar(_bd, Intaglio, [Matte]);

        Assert.NotEqual(primera, segunda);
        Assert.Equal(
            [(primera, Chromogenic), (segunda, Intaglio)],
            ConjuntoControl.Leer(_bd).Select(o => (o.Id, o.IdProceso)));
    }

    [Fact]
    public void Una_obra_sin_proceso_dictaminado_no_se_guarda()
    {
        // AC-34, primer caso.
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Agregar(_bd, null, [Paper]));

        Assert.Empty(ConjuntoControl.Leer(Reabrir()));
    }

    [Fact]
    public void Una_obra_sin_ningun_valor_observado_no_se_guarda()
    {
        // AC-34, segundo caso.
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Agregar(_bd, Chromogenic, []));

        Assert.Empty(ConjuntoControl.Leer(Reabrir()));
    }

    [Fact]
    public void Una_obra_con_un_valor_no_registrado_no_se_guarda()
    {
        // AC-34, tercer caso: un valor fuera del vocabulario, aunque los demás sean válidos.
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, Inexistente]));

        Assert.Empty(ConjuntoControl.Leer(Reabrir()));
    }

    [Fact]
    public void Una_obra_con_Unknown_no_se_guarda()
    {
        // RF-33: Unknown no está en el vocabulario y no se puede elegir como observación.
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, UnknownSoporte]));

        Assert.Empty(ConjuntoControl.Leer(Reabrir()));
    }

    [Fact]
    public void Una_obra_con_un_proceso_no_registrado_no_se_guarda()
    {
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Agregar(_bd, Inexistente, [Paper]));

        Assert.Empty(ConjuntoControl.Leer(Reabrir()));
    }

    [Fact]
    public void Una_obra_con_un_valor_repetido_no_se_guarda()
    {
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, Paper]));

        Assert.Empty(ConjuntoControl.Leer(Reabrir()));
    }

    [Fact]
    public void Al_editar_el_proceso_y_un_valor_la_obra_conserva_los_cambios_al_reabrir()
    {
        // AC-35: cambia el proceso y Matte pasa a Glossy; Paper queda.
        var id = ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, Matte]);

        ConjuntoControl.Editar(_bd, id, Intaglio, [Paper, Glossy]);

        var obra = Assert.Single(ConjuntoControl.Leer(Reabrir()));
        Assert.Equal(id, obra.Id);
        Assert.Equal(Intaglio, obra.IdProceso);
        Assert.Equal([Glossy, Paper], obra.IdsValores);
    }

    [Fact]
    public void Una_edicion_que_no_cumple_las_reglas_no_cambia_la_obra()
    {
        // RF-27: las mismas reglas de RF-26; la obra queda como estaba.
        var id = ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, Matte]);

        Assert.Throws<ArgumentException>(() => ConjuntoControl.Editar(_bd, id, null, [Glossy]));
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Editar(_bd, id, Intaglio, []));
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Editar(_bd, id, Intaglio, [Glossy, Inexistente]));
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Editar(_bd, id, Intaglio, [Glossy, UnknownSoporte]));
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Editar(_bd, id, Inexistente, [Glossy]));
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Editar(_bd, id, Intaglio, [Glossy, Glossy]));

        var obra = Assert.Single(ConjuntoControl.Leer(Reabrir()));
        Assert.Equal(Chromogenic, obra.IdProceso);
        Assert.Equal([Matte, Paper], obra.IdsValores);
    }

    [Fact]
    public void Editar_una_obra_que_no_existe_falla()
    {
        Assert.Throws<ArgumentException>(() => ConjuntoControl.Editar(_bd, 1, Chromogenic, [Paper]));

        Assert.Empty(ConjuntoControl.Leer(_bd));
    }

    [Fact]
    public void Una_obra_borrada_deja_de_figurar_en_el_conjunto_de_control_y_las_demas_quedan()
    {
        // AC-36 (parte del núcleo): la ejecución lee el conjunto de control, así que tampoco la ejecuta.
        var borrada = ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, PurpleRed]);
        var queda = ConjuntoControl.Agregar(_bd, Intaglio, [Matte]);

        ConjuntoControl.Borrar(_bd, borrada);

        var obra = Assert.Single(ConjuntoControl.Leer(Reabrir()));
        Assert.Equal(queda, obra.Id);
        Assert.Equal([Matte], obra.IdsValores);
    }

    [Fact]
    public void Borrar_una_obra_que_no_existe_no_hace_nada()
    {
        var id = ConjuntoControl.Agregar(_bd, Chromogenic, [Paper]);

        ConjuntoControl.Borrar(_bd, id + 1);

        Assert.Equal(id, Assert.Single(ConjuntoControl.Leer(_bd)).Id);
    }

    [Fact]
    public void El_id_de_una_obra_borrada_no_se_vuelve_a_usar()
    {
        // La interfaz nombra las obras por su id: una obra nueva no puede heredar el de una borrada.
        var borrada = ConjuntoControl.Agregar(_bd, Chromogenic, [Paper]);
        ConjuntoControl.Borrar(_bd, borrada);

        var nueva = ConjuntoControl.Agregar(Reabrir(), Chromogenic, [Paper]);

        Assert.NotEqual(borrada, nueva);
    }
}
