namespace KbRestaurador.Core.Datos;

/// <summary>
/// La única carpeta donde vive todo lo que guarda la aplicación (RNF-04): copiarla respalda todo y
/// copiarla de vuelta lo restaura.
/// </summary>
public sealed class CarpetaDatos
{
    public const string NombreCarpeta = "datos";
    public const string NombreBase = "kb.sqlite";

    public CarpetaDatos(string ruta)
    {
        Ruta = Path.GetFullPath(ruta);
    }

    public string Ruta { get; }

    public string RutaBase => Path.Combine(Ruta, NombreBase);

    /// <summary>
    /// La carpeta junto al ejecutable. Usa <see cref="AppContext.BaseDirectory"/> porque en un
    /// publish single-file <c>Assembly.Location</c> viene vacío.
    /// </summary>
    public static CarpetaDatos JuntoAlEjecutable() =>
        new(Path.Combine(AppContext.BaseDirectory, NombreCarpeta));
}
