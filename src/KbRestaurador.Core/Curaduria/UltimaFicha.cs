using KbRestaurador.Core.Datos;

namespace KbRestaurador.Core.Curaduria;

/// <summary>
/// La ficha del último proceso que el restaurador abrió, para mostrarla al iniciar (RF-24).
/// </summary>
/// <remarks>
/// Se registra al abrir la ficha, en su propia transacción (RNF-05), y no al cerrar la aplicación:
/// así un corte no la pierde (AC-31). Cerrar la ficha no la borra.
/// </remarks>
public static class UltimaFicha
{
    /// <summary>Registra el proceso como el de la última ficha abierta.</summary>
    /// <exception cref="ArgumentException">El proceso no está registrado.</exception>
    public static void Registrar(BaseDeDatos bd, int idProceso)
    {
        ArgumentNullException.ThrowIfNull(bd);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            using var buscar = conexion.CreateCommand();
            buscar.Transaction = transaccion;
            buscar.CommandText = "SELECT count(*) FROM proceso WHERE id = $proceso;";
            buscar.Parameters.AddWithValue("$proceso", idProceso);
            if (Convert.ToInt64(buscar.ExecuteScalar()) == 0)
            {
                throw new ArgumentException($"El proceso {idProceso} no está registrado.", nameof(idProceso));
            }

            using var guardar = conexion.CreateCommand();
            guardar.Transaction = transaccion;
            guardar.CommandText =
                """
                INSERT INTO ultima_ficha (id, proceso_id) VALUES (1, $proceso)
                ON CONFLICT (id) DO UPDATE SET proceso_id = excluded.proceso_id;
                """;
            guardar.Parameters.AddWithValue("$proceso", idProceso);
            guardar.ExecuteNonQuery();
        });
    }

    /// <summary>El id del proceso de la última ficha abierta, o <c>null</c> si nunca se abrió una.</summary>
    public static int? Leer(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var leer = conexion.CreateCommand();
        leer.CommandText = "SELECT proceso_id FROM ultima_ficha WHERE id = 1;";
        var id = leer.ExecuteScalar();
        return id is null ? null : Convert.ToInt32(id);
    }
}
