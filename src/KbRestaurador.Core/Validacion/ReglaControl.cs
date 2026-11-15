using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Validacion;

/// <summary>Los tres resultados de RF-29, respecto del proceso que dictaminó el restaurador.</summary>
public enum ResultadoControl
{
    /// <summary>Queda primero en el orden y ningún otro empata con él.</summary>
    MismoProceso,

    /// <summary>No fue descartado, pero no queda primero o empata.</summary>
    CandidatosQueLoContienen,

    /// <summary>Fue descartado, incluido el caso en que no queda ningún candidato.</summary>
    Incompatible,
}

/// <summary>
/// Un proceso descartado y todas las afirmaciones excluyentes, sobre valores observados en la obra, que
/// lo descartaron, con su fuente (RF-30), ordenadas por id de valor.
/// </summary>
public sealed record ProcesoDescartado(int IdProceso, IReadOnlyList<Afirmacion> Excluyentes);

/// <summary>
/// Un proceso no descartado, con su puesto en el orden y los valores observados que coincidieron como
/// típicos y como posibles (RF-30), ordenados por id. Los empatados comparten puesto y el siguiente
/// salta (1, 1, 3).
/// </summary>
public sealed record Candidato(int IdProceso, int Puesto, IReadOnlyList<int> Tipicos, IReadOnlyList<int> Posibles);

/// <summary>
/// El reporte de una obra: su resultado, los candidatos en orden (por puesto y, dentro de un puesto, por
/// id de proceso) y los descartados por id de proceso.
/// </summary>
public sealed record ResultadoDeObra(
    ObraDeControl Obra,
    ResultadoControl Resultado,
    IReadOnlyList<Candidato> Candidatos,
    IReadOnlyList<ProcesoDescartado> Descartados);

/// <summary>Cuántas obras obtuvieron un resultado y su porcentaje sobre el total (0 si no hay obras).</summary>
public sealed record ConteoResultado(ResultadoControl Resultado, int Cantidad, double Porcentaje);

/// <summary>El resumen de RF-31: un conteo por cada resultado, en el orden de <see cref="ResultadoControl"/>.</summary>
public sealed record ResumenControl(int TotalObras, IReadOnlyList<ConteoResultado> PorResultado);

/// <summary>Una ejecución del conjunto de control: el reporte obra por obra, ordenado por id, y el resumen.</summary>
public sealed record EjecucionControl(IReadOnlyList<ResultadoDeObra> Obras, ResumenControl Resumen);

/// <summary>
/// La regla de RF-29: ejecuta el conjunto de control contra todos los procesos registrados y sus
/// afirmaciones. Solo lee la base.
/// </summary>
public static class ReglaControl
{
    /// <summary>Ejecuta el conjunto de control y devuelve el reporte, la explicación y el resumen.</summary>
    public static EjecucionControl Ejecutar(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        // Afirmaciones de cada proceso registrado, por id de valor. Un par sin afirmación está sin datos.
        var procesos = CargaCatalogo.Leer(bd)
            .Select(p => (Id: p.Id, Afirmaciones: Afirmaciones.Leer(bd, p.Id).ToDictionary(a => a.IdValor)))
            .OrderBy(p => p.Id)
            .ToList();

        var obras = ConjuntoControl.Leer(bd).Select(o => Evaluar(o, procesos)).ToList();
        return new EjecucionControl(obras, Resumir(obras));
    }

    private static ResultadoDeObra Evaluar(
        ObraDeControl obra, IReadOnlyList<(int Id, Dictionary<int, Afirmacion> Afirmaciones)> procesos)
    {
        var descartados = new List<ProcesoDescartado>();
        var puntajes = new List<(int IdProceso, List<int> Tipicos, List<int> Posibles)>();

        foreach (var (idProceso, afirmaciones) in procesos)
        {
            var observadas = obra.IdsValores
                .Order()
                .Select(v => afirmaciones.GetValueOrDefault(v))
                .OfType<Afirmacion>()
                .ToList();

            // 1. Descarte: solo lo excluyente descarta.
            var excluyentes = observadas.Where(a => a.Clasificacion == Clasificacion.Excluyente).ToList();
            if (excluyentes.Count > 0)
            {
                descartados.Add(new ProcesoDescartado(idProceso, excluyentes));
                continue;
            }

            puntajes.Add((
                idProceso,
                observadas.Where(a => a.Clasificacion == Clasificacion.Tipico).Select(a => a.IdValor).ToList(),
                observadas.Where(a => a.Clasificacion == Clasificacion.Posible).Select(a => a.IdValor).ToList()));
        }

        // 2. Orden: por típicos y, a igualdad, por posibles. Los empatados comparten puesto (1, 1, 3).
        var ordenados = puntajes
            .OrderByDescending(p => p.Tipicos.Count)
            .ThenByDescending(p => p.Posibles.Count)
            .ThenBy(p => p.IdProceso)
            .ToList();

        var candidatos = new List<Candidato>(ordenados.Count);
        for (var i = 0; i < ordenados.Count; i++)
        {
            var (id, tipicos, posibles) = ordenados[i];
            var empataConElAnterior = i > 0
                && ordenados[i - 1].Tipicos.Count == tipicos.Count
                && ordenados[i - 1].Posibles.Count == posibles.Count;
            var puesto = empataConElAnterior ? candidatos[i - 1].Puesto : i + 1;
            candidatos.Add(new Candidato(id, puesto, tipicos, posibles));
        }

        // 3. Resultado respecto del proceso dictaminado.
        var dictaminado = candidatos.FirstOrDefault(c => c.IdProceso == obra.IdProceso);
        var resultado = dictaminado switch
        {
            null => ResultadoControl.Incompatible,
            { Puesto: 1 } when candidatos.Count(c => c.Puesto == 1) == 1 => ResultadoControl.MismoProceso,
            _ => ResultadoControl.CandidatosQueLoContienen,
        };

        return new ResultadoDeObra(obra, resultado, candidatos, descartados);
    }

    private static ResumenControl Resumir(IReadOnlyList<ResultadoDeObra> obras)
    {
        var conteos = Enum.GetValues<ResultadoControl>()
            .Select(r =>
            {
                var cantidad = obras.Count(o => o.Resultado == r);
                var porcentaje = obras.Count == 0 ? 0.0 : 100.0 * cantidad / obras.Count;
                return new ConteoResultado(r, cantidad, porcentaje);
            })
            .ToList();

        return new ResumenControl(obras.Count, conteos);
    }
}
