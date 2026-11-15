using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Vocabulario;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Curaduria;

/// <summary>Un valor del vocabulario con la cantidad de especímenes del proceso que lo tienen (N).</summary>
public sealed record ValorDelBorrador(int Id, string Nombre, int ConValor);

/// <summary>Una faceta del borrador, con todo su vocabulario.</summary>
public sealed record FacetaDelBorrador(FacetaConocida Faceta, IReadOnlyList<ValorDelBorrador> Valores);

/// <summary>El borrador de un proceso: sus M especímenes y el N de cada valor por faceta.</summary>
public sealed record BorradorDeProceso(int IdProceso, int Especimenes, IReadOnlyList<FacetaDelBorrador> Facetas);

/// <summary>
/// El borrador del rango de cada faceta de un proceso (RF-14, RF-15): para cada valor del vocabulario,
/// en cuántos de los especímenes del proceso aparece (N de M). Los valores con N &gt; 0 son el
/// borrador; los demás figuran con 0. Es solo lectura: no clasifica nada (RF-16).
/// </summary>
public static class Borrador
{
    /// <summary>
    /// El borrador del proceso, con las facetas y los valores de <see cref="VocabularioFacetas"/>. M es la
    /// cantidad de especímenes del proceso en el catálogo.
    /// </summary>
    /// <exception cref="ArgumentException">El proceso no está registrado.</exception>
    public static BorradorDeProceso Leer(BaseDeDatos bd, int idProceso)
    {
        ArgumentNullException.ThrowIfNull(bd);

        int especimenes;
        var conValor = new Dictionary<int, int>();
        using (var conexion = bd.AbrirConexion())
        {
            using var existe = Comando(conexion, "SELECT count(*) FROM proceso WHERE id = $proceso;", idProceso);
            if ((long)existe.ExecuteScalar()! == 0)
            {
                throw new ArgumentException($"El proceso {idProceso} no está registrado.", nameof(idProceso));
            }

            using var contar = Comando(conexion, "SELECT count(*) FROM especimen WHERE proceso_id = $proceso;", idProceso);
            especimenes = (int)(long)contar.ExecuteScalar()!;

            using var porValor = Comando(conexion,
                """
                SELECT m.valor_id, count(*) FROM matriz m JOIN especimen e ON e.id = m.especimen_id
                WHERE e.proceso_id = $proceso GROUP BY m.valor_id;
                """,
                idProceso);
            using var lector = porValor.ExecuteReader();
            while (lector.Read())
            {
                conValor[lector.GetInt32(0)] = lector.GetInt32(1);
            }
        }

        var facetas = VocabularioFacetas.Leer(bd)
            .Select(f => new FacetaDelBorrador(
                f.Faceta,
                f.Valores.Select(v => new ValorDelBorrador(v.Id, v.Nombre, conValor.GetValueOrDefault(v.Id))).ToList()))
            .ToList();

        return new BorradorDeProceso(idProceso, especimenes, facetas);
    }

    private static SqliteCommand Comando(SqliteConnection conexion, string sql, int idProceso)
    {
        var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        comando.Parameters.AddWithValue("$proceso", idProceso);
        return comando;
    }
}
