using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.App;

/// <summary>Un valor del vocabulario que se puede marcar como observado en una obra.</summary>
public sealed class ValorElegible(int idValor, string etiqueta, bool marcado)
{
    public int IdValor { get; } = idValor;

    public string Etiqueta { get; } = etiqueta;

    public bool Marcado { get; set; } = marcado;
}

/// <summary>Una faceta del formulario de obra, con todo su vocabulario.</summary>
public sealed record FacetaElegible(string Titulo, IReadOnlyList<ValorElegible> Valores);

/// <summary>Una vista del formulario de obra, con su nombre en español y sus facetas.</summary>
public sealed record VistaElegible(string Nombre, IReadOnlyList<FacetaElegible> Facetas);

/// <summary>
/// El vocabulario para cargar y mostrar obras de control: las facetas en las vistas de RF-13, sin
/// <c>Unknown</c> (RF-33), y cada valor con su nombre del Atlas y, si lo hay, su término en español.
/// </summary>
public sealed class VocabularioObras
{
    private readonly IReadOnlyList<FacetaDelVocabulario> _facetas;
    private readonly IReadOnlyDictionary<int, string> _terminos;
    private readonly Dictionary<int, FacetaDelVocabulario> _facetaDeValor;

    private VocabularioObras(IReadOnlyList<FacetaDelVocabulario> facetas, IReadOnlyDictionary<int, string> terminos)
    {
        _facetas = facetas;
        _terminos = terminos;
        _facetaDeValor = facetas
            .SelectMany(f => f.Valores.Select(v => (v.Id, Faceta: f)))
            .ToDictionary(p => p.Id, p => p.Faceta);
    }

    public static VocabularioObras Leer(BaseDeDatos bd) =>
        new(VocabularioFacetas.Leer(bd), TerminosEspanol.LeerTodos(bd));

    /// <summary>Las vistas en orden, con cada valor marcado si está entre los observados.</summary>
    public IReadOnlyList<VistaElegible> Elegibles(IReadOnlyCollection<int> observados) =>
        _facetas
            .GroupBy(f => f.Faceta.Vista)
            .OrderBy(g => g.Key)
            .Select(g => new VistaElegible(
                FichaProceso.NombreEspanol(g.Key),
                g.Select(f => new FacetaElegible(
                    Titulo(f),
                    f.Valores
                        .Select(v => new ValorElegible(v.Id, Etiqueta(v.Id, v.Nombre), observados.Contains(v.Id)))
                        .ToList())).ToList()))
            .ToList();

    /// <summary>Los valores observados agrupados por faceta, en el orden de RF-13: "Faceta: a, b · Faceta: c".</summary>
    public string Resumen(IReadOnlyCollection<int> observados)
    {
        var partes = _facetas
            .Select(f => (Faceta: f, Valores: f.Valores.Where(v => observados.Contains(v.Id)).ToList()))
            .Where(p => p.Valores.Count > 0)
            .Select(p => $"{p.Faceta.Faceta.NombreEspanol}: {string.Join(", ", p.Valores.Select(v => Etiqueta(v.Id, v.Nombre)))}")
            .ToList();

        // La base no admite valores fuera del vocabulario (RF-26); si apareciera uno, se muestra igual.
        partes.AddRange(observados.Where(id => !_facetaDeValor.ContainsKey(id)).Select(id => $"valor {id}"));
        return string.Join(" · ", partes);
    }

    /// <summary>Un valor con su faceta: "Faceta: valor (término)".</summary>
    public string Valor(int idValor)
    {
        if (!_facetaDeValor.TryGetValue(idValor, out var faceta))
        {
            return $"valor {idValor}";
        }

        var valor = faceta.Valores.First(v => v.Id == idValor);
        return $"{faceta.Faceta.NombreEspanol}: {Etiqueta(valor.Id, valor.Nombre)}";
    }

    private static string Titulo(FacetaDelVocabulario faceta) =>
        $"{faceta.Faceta.NombreEspanol} · {faceta.Faceta.NombreAtlas}";

    private string Etiqueta(int idValor, string nombreAtlas) =>
        _terminos.TryGetValue(idValor, out var termino) ? $"{nombreAtlas} ({termino})" : nombreAtlas;
}
