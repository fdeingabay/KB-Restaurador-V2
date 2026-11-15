using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Vocabulario;

/// <summary>Una faceta de la tabla de RF-13 con su vocabulario: sus valores, sin <c>Unknown</c>.</summary>
public sealed record FacetaDelVocabulario(FacetaConocida Faceta, IReadOnlyList<ValorRegistrado> Valores);

/// <summary>
/// El vocabulario de cada faceta registrada: sus valores tal como vienen de <c>filters</c>, sin el que el
/// Atlas llama <c>Unknown</c> (RF-33), que queda registrado pero no se presenta ni se clasifica.
/// </summary>
public static class VocabularioFacetas
{
    /// <summary>
    /// Las facetas registradas en el orden de <see cref="TablaFacetas"/> (objeto, superficie,
    /// magnificación), cada una con sus valores ordenados por id.
    /// </summary>
    public static IReadOnlyList<FacetaDelVocabulario> Leer(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        var registradas = CargaFiltros.Leer(bd).ToDictionary(f => f.Id);

        // La ingesta interrumpe ante una faceta fuera de la tabla (RF-34), así que recorrer la tabla no
        // deja ninguna registrada afuera.
        return TablaFacetas.Todas
            .Where(conocida => registradas.ContainsKey(conocida.Id))
            .Select(conocida => new FacetaDelVocabulario(
                conocida,
                registradas[conocida.Id].Valores
                    .Where(v => !string.Equals(v.Nombre, TerminosEspanol.NombreUnknown, StringComparison.Ordinal))
                    .ToList()))
            .ToList();
    }
}
