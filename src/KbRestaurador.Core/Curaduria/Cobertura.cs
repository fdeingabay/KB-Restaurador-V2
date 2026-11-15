using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Curaduria;

/// <summary>
/// La cobertura de un proceso (RF-20): sus especímenes en la instantánea, sus afirmaciones (típico,
/// posible o excluyente) y cuántas de las 9 facetas de RF-13 no tienen ninguna afirmación.
/// </summary>
public sealed record CoberturaDeProceso(int IdProceso, int Especimenes, int Afirmaciones, int FacetasSinDatos);

/// <summary>La cobertura de todos los procesos, como señal de confianza (RF-20). Solo lectura.</summary>
public static class Cobertura
{
    /// <summary>
    /// La cobertura de cada proceso del catálogo, ordenada por id de proceso. Un par sin afirmación
    /// está sin datos y no cuenta; una faceta está sin datos si el proceso no tiene ninguna afirmación
    /// en ella.
    /// </summary>
    public static IReadOnlyList<CoberturaDeProceso> Leer(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var comando = conexion.CreateCommand();
        comando.CommandText =
            """
            SELECT p.id,
                   (SELECT count(*) FROM especimen e WHERE e.proceso_id = p.id),
                   (SELECT count(*) FROM afirmacion a WHERE a.proceso_id = p.id),
                   (SELECT count(DISTINCT v.faceta_id) FROM afirmacion a JOIN valor v ON v.id = a.valor_id
                    WHERE a.proceso_id = p.id)
            FROM proceso p ORDER BY p.id;
            """;
        using var lector = comando.ExecuteReader();

        var coberturas = new List<CoberturaDeProceso>();
        while (lector.Read())
        {
            coberturas.Add(new CoberturaDeProceso(
                lector.GetInt32(0),
                lector.GetInt32(1),
                lector.GetInt32(2),
                TablaFacetas.Todas.Count - lector.GetInt32(3)));
        }

        return coberturas;
    }
}
