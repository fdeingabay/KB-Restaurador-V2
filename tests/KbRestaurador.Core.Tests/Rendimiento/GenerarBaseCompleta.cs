using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Rendimiento;

/// <summary>
/// Genera la base completa de AC-49 para medir el <c>.exe</c> publicado (AC-41, AC-49). Solo actúa si está
/// la variable <see cref="Variable"/> con la ruta absoluta de la carpeta de datos a crear (por ejemplo,
/// <c>C:\...\publish\datos</c>; una relativa se resuelve contra la carpeta de los tests); sin ella no hace
/// nada. No pisa una carpeta que ya exista. Deja registrada la primera ficha como la última abierta, para
/// que el arranque incluya la reapertura de la ficha.
/// </summary>
public sealed class GenerarBaseCompleta(BaseCompleta baseCompleta) : IClassFixture<BaseCompleta>
{
    public const string Variable = "KB_BASE_COMPLETA_DESTINO";

    [Fact]
    public void Copia_la_base_completa_a_la_carpeta_de_la_variable()
    {
        var destino = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(destino))
        {
            return;
        }

        destino = Path.GetFullPath(destino);
        Assert.False(Directory.Exists(destino), $"{destino} ya existe: borrarla antes de generar la base.");

        Copiar(baseCompleta.Carpeta.Ruta, destino);

        var carpeta = new CarpetaDatos(destino);
        var bd = BaseDeDatos.Abrir(carpeta);
        UltimaFicha.Registrar(bd, baseCompleta.Procesos[0].Id);

        Assert.True(Instantanea.Abrir(bd, carpeta, TimeProvider.System)!.EstaCompleta);
        Assert.Equal(42 * 30, baseCompleta.Procesos.Sum(p => Afirmaciones.Leer(bd, p.Id).Count));
    }

    private static void Copiar(string origen, string destino)
    {
        Directory.CreateDirectory(destino);
        foreach (var archivo in Directory.GetFiles(origen))
        {
            File.Copy(archivo, Path.Combine(destino, Path.GetFileName(archivo)));
        }

        foreach (var carpeta in Directory.GetDirectories(origen))
        {
            Copiar(carpeta, Path.Combine(destino, Path.GetFileName(carpeta)));
        }
    }
}
