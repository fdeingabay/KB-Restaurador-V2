using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Curaduria;

/// <summary>
/// La ficha del último proceso abierto, para mostrarla al iniciar (RF-24). Con
/// <c>filters.json</c> y <c>sections-with-relations.json</c> sintéticos: 163 Chromogenic y 4 Intaglio.
/// </summary>
public sealed class UltimaFichaTests : IDisposable
{
    private const int Chromogenic = 163;
    private const int Intaglio = 4;
    private const int Inexistente = 999_999;

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;

    public UltimaFichaTests()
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
    public void Si_nunca_se_abrio_una_ficha_no_hay_ultima_ficha()
    {
        // AC-32: sin última ficha, se muestra la pantalla principal.
        Assert.Null(UltimaFicha.Leer(Reabrir()));
    }

    [Fact]
    public void Si_nunca_se_abrio_una_ficha_tampoco_hay_ultima_ficha_en_una_base_vacia()
    {
        var vacia = BaseDeDatos.Abrir(new CarpetaDatos(Path.Combine(_carpeta.Ruta, "vacia")));

        Assert.Null(UltimaFicha.Leer(vacia));
    }

    [Fact]
    public void Al_abrir_una_ficha_y_reabrir_la_aplicacion_la_ultima_ficha_es_la_de_ese_proceso()
    {
        // AC-31: se guarda al abrir la ficha, no al cerrar la aplicación, así un corte no la pierde.
        UltimaFicha.Registrar(_bd, Chromogenic);

        Assert.Equal(Chromogenic, UltimaFicha.Leer(Reabrir()));
    }

    [Fact]
    public void Al_abrir_otra_ficha_la_ultima_ficha_pasa_a_ser_la_nueva()
    {
        UltimaFicha.Registrar(_bd, Chromogenic);

        UltimaFicha.Registrar(_bd, Intaglio);

        Assert.Equal(Intaglio, UltimaFicha.Leer(Reabrir()));
    }

    [Fact]
    public void Volver_a_abrir_la_misma_ficha_la_deja_como_ultima()
    {
        UltimaFicha.Registrar(_bd, Chromogenic);

        UltimaFicha.Registrar(_bd, Chromogenic);

        Assert.Equal(Chromogenic, UltimaFicha.Leer(Reabrir()));
    }

    [Fact]
    public void Un_proceso_no_registrado_no_se_guarda_como_ultima_ficha()
    {
        UltimaFicha.Registrar(_bd, Chromogenic);

        Assert.Throws<ArgumentException>(() => UltimaFicha.Registrar(_bd, Inexistente));
        Assert.Equal(Chromogenic, UltimaFicha.Leer(Reabrir()));
    }
}
