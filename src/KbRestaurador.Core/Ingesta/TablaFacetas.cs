namespace KbRestaurador.Core.Ingesta;

/// <summary>Las tres vistas en que el Atlas agrupa las facetas, en el orden en que se presentan (RF-13).</summary>
public enum Vista
{
    Objeto,
    Superficie,
    Magnificacion,
}

/// <summary>Una fila de la tabla de RF-13: la faceta por su id, su vista y sus nombres.</summary>
public sealed record FacetaConocida(int Id, Vista Vista, string NombreAtlas, string NombreEspanol);

/// <summary>
/// La tabla de facetas de RF-13, por id de faceta. Es la única lista embebida (RF-01): los valores
/// salen de <c>filters</c>. Una faceta de <c>filters</c> que no está acá interrumpe la ingesta (RF-34).
/// </summary>
public static class TablaFacetas
{
    /// <summary>Las nueve facetas, en el orden de presentación: objeto, superficie, magnificación.</summary>
    public static IReadOnlyList<FacetaConocida> Todas { get; } =
    [
        new(31, Vista.Objeto, "Primary Support", "Soporte"),
        new(35, Vista.Objeto, "Image Color/Tone", "Color/tono de la imagen"),
        new(39, Vista.Objeto, "Image Deterioration", "Deterioro de la imagen"),
        new(7, Vista.Superficie, "Surface Sheen", "Brillo de superficie"),
        new(11, Vista.Superficie, "Surface Defects", "Defectos de superficie"),
        new(15, Vista.Magnificacion, "Image Structure", "Estructura de la imagen"),
        new(19, Vista.Magnificacion, "Magnification Indicators", "Indicadores bajo magnificación"),
        new(23, Vista.Magnificacion, "Layer Structure", "Estructura de capas"),
        new(27, Vista.Magnificacion, "Layer Structure – Textured", "Estructura de capas – texturada"),
    ];

    /// <summary>La faceta con ese id, o <c>null</c> si no está en la tabla.</summary>
    public static FacetaConocida? Buscar(int id) => Todas.FirstOrDefault(f => f.Id == id);
}
