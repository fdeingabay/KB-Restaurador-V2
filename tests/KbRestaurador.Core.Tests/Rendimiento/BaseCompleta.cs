using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Tests.Ingesta;
using KbRestaurador.Core.Validacion;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.Core.Tests.Rendimiento;

/// <summary>
/// La base completa de AC-49, armada una vez por clase de tests con las mismas operaciones que usa la
/// interfaz: la ingesta de los recursos reales, un término en español por valor, todos los pares
/// proceso-valor clasificados (alternando clasificación y fuente), 20 obras de control y la mitad de los
/// procesos en el acervo.
/// </summary>
public sealed class BaseCompleta : IAsyncLifetime
{
    public const int Obras = 20;

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    public BaseDeDatos Bd { get; private set; } = null!;

    public IReadOnlyList<ProcesoRegistrado> Procesos { get; private set; } = [];

    /// <summary>Los ids de los valores del vocabulario (sin <c>Unknown</c>).</summary>
    public IReadOnlyList<int> Valores { get; private set; } = [];

    public async Task InitializeAsync()
    {
        Bd = BaseDeDatos.Abrir(_carpeta);
        await AtlasReal.Ingestar(Bd, _carpeta);

        Procesos = CargaCatalogo.Leer(Bd);
        var vocabulario = VocabularioFacetas.Leer(Bd);
        Valores = vocabulario.SelectMany(f => f.Valores).Select(v => v.Id).ToList();

        foreach (var valor in Valores)
        {
            TerminosEspanol.Fijar(Bd, valor, $"Término {valor}");
        }

        var par = 0;
        foreach (var proceso in Procesos)
        {
            foreach (var valor in Valores)
            {
                Clasificar(Bd, proceso.Id, valor, par++);
            }
        }

        for (var obra = 0; obra < Obras; obra++)
        {
            // Un valor de cada faceta, para que las obras se parezcan a las reales.
            var valores = vocabulario
                .Where(f => f.Valores.Count > 0)
                .Select(f => f.Valores[obra % f.Valores.Count].Id)
                .ToList();
            ConjuntoControl.Agregar(Bd, Procesos[obra * 2 % Procesos.Count].Id, valores);
        }

        foreach (var proceso in Procesos.Where((_, i) => i % 2 == 0))
        {
            Acervo.Marcar(Bd, proceso.Id);
        }
    }

    /// <summary>
    /// Clasifica el par con la clasificación y la fuente que tocan a la vuelta <paramref name="vuelta"/>:
    /// así hay de las tres clasificaciones y de las dos fuentes.
    /// </summary>
    public static void Clasificar(BaseDeDatos bd, int idProceso, int idValor, int vuelta)
    {
        var clasificacion = (Clasificacion)(vuelta % 3);
        if (vuelta % 2 == 0)
        {
            Afirmaciones.ClasificarConAtlas(bd, idProceso, idValor, clasificacion);
        }
        else
        {
            Afirmaciones.ClasificarConCriterio(bd, idProceso, idValor, clasificacion, $"Justificación {vuelta}");
        }
    }

    public Task DisposeAsync()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }

        return Task.CompletedTask;
    }
}
