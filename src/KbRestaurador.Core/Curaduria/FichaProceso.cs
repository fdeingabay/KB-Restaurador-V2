using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.Core.Curaduria;

/// <summary>
/// Un valor del vocabulario en la ficha: su nombre en el Atlas, el término en español si el restaurador
/// lo cargó (RF-12), en cuántos especímenes del proceso aparece (N) y su afirmación; sin afirmación, el
/// par está sin datos (RF-18).
/// </summary>
public sealed record FilaDeFicha(int IdValor, string NombreAtlas, string? TerminoEspanol, int ConValor, Afirmacion? Afirmacion);

/// <summary>Una faceta de la ficha, con todo su vocabulario.</summary>
public sealed record FacetaDeFicha(FacetaConocida Faceta, IReadOnlyList<FilaDeFicha> Filas);

/// <summary>Una de las tres vistas de RF-13, con su nombre en español y sus facetas.</summary>
public sealed record VistaDeFicha(Vista Vista, string NombreEspanol, IReadOnlyList<FacetaDeFicha> Facetas);

/// <summary>La ficha de un proceso: el proceso, sus M especímenes y las facetas agrupadas por vista.</summary>
public sealed record FichaDeProceso(ProcesoRegistrado Proceso, int Especimenes, IReadOnlyList<VistaDeFicha> Vistas);

/// <summary>
/// La ficha de un proceso (RF-13 a RF-19): junta el borrador, los términos en español y las afirmaciones,
/// con las facetas en las vistas objeto, superficie y magnificación. Es solo lectura.
/// </summary>
public static class FichaProceso
{
    /// <summary>La ficha del proceso.</summary>
    /// <exception cref="ArgumentException">El proceso no está registrado.</exception>
    public static FichaDeProceso Leer(BaseDeDatos bd, int idProceso)
    {
        ArgumentNullException.ThrowIfNull(bd);

        // El borrador valida que el proceso esté registrado.
        var borrador = Borrador.Leer(bd, idProceso);
        var proceso = CargaCatalogo.Leer(bd).Single(p => p.Id == idProceso);
        var terminos = TerminosEspanol.LeerTodos(bd);
        var afirmaciones = Afirmaciones.Leer(bd, idProceso).ToDictionary(a => a.IdValor);

        var vistas = borrador.Facetas
            .GroupBy(f => f.Faceta.Vista)
            .OrderBy(g => g.Key)
            .Select(g => new VistaDeFicha(
                g.Key,
                NombreEspanol(g.Key),
                g.Select(f => new FacetaDeFicha(
                    f.Faceta,
                    f.Valores.Select(v => new FilaDeFicha(
                        v.Id,
                        v.Nombre,
                        terminos.GetValueOrDefault(v.Id),
                        v.ConValor,
                        afirmaciones.GetValueOrDefault(v.Id))).ToList())).ToList()))
            .ToList();

        return new FichaDeProceso(proceso, borrador.Especimenes, vistas);
    }

    /// <summary>El nombre en español de la vista: Objeto, Superficie o Magnificación.</summary>
    public static string NombreEspanol(Vista vista) => vista switch
    {
        Vista.Objeto => "Objeto",
        Vista.Superficie => "Superficie",
        Vista.Magnificacion => "Magnificación",
        _ => throw new ArgumentOutOfRangeException(nameof(vista), vista, "Vista desconocida."),
    };
}
