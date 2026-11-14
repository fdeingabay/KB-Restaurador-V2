namespace KbRestaurador.Core.Datos;

/// <summary>
/// La única carpeta donde vive todo lo que guarda la aplicación (RNF-04): copiarla respalda todo y
/// copiarla de vuelta lo restaura.
/// </summary>
public sealed class CarpetaDatos
{
    public const string NombreCarpeta = "datos";
    public const string NombreBase = "kb.sqlite";
    public const string NombreRecursos = "recursos";

    public CarpetaDatos(string ruta)
    {
        Ruta = Path.GetFullPath(ruta);
    }

    public string Ruta { get; }

    public string RutaBase => Path.Combine(Ruta, NombreBase);

    /// <summary>Recursos crudos de la instantánea, cada uno en un archivo nombrado por su SHA-256 (RF-04).</summary>
    public string RutaRecursos => Path.Combine(Ruta, NombreRecursos);

    /// <summary>
    /// La carpeta junto al ejecutable. Usa <see cref="AppContext.BaseDirectory"/> porque en un
    /// publish single-file <c>Assembly.Location</c> viene vacío.
    /// </summary>
    public static CarpetaDatos JuntoAlEjecutable() =>
        new(Path.Combine(AppContext.BaseDirectory, NombreCarpeta));
}
