using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Curaduria;

/// <summary>Los procesos que el restaurador marcó como presentes en el acervo del museo (RF-21).</summary>
/// <remarks>Cada marca y cada desmarca va en su propia transacción (RNF-05).</remarks>
public static class Acervo
{
    /// <summary>Marca el proceso como presente en el acervo; si ya estaba marcado, no cambia nada.</summary>
    /// <exception cref="ArgumentException">El proceso no está registrado.</exception>
    public static void Marcar(BaseDeDatos bd, int idProceso)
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

            using var marcar = conexion.CreateCommand();
            marcar.Transaction = transaccion;
            marcar.CommandText = "INSERT INTO acervo (proceso_id) VALUES ($proceso) ON CONFLICT (proceso_id) DO NOTHING;";
            marcar.Parameters.AddWithValue("$proceso", idProceso);
            marcar.ExecuteNonQuery();
        });
    }

    /// <summary>Saca el proceso del acervo; si no estaba marcado, no hace nada.</summary>
    public static void Desmarcar(BaseDeDatos bd, int idProceso)
    {
        ArgumentNullException.ThrowIfNull(bd);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            using var desmarcar = conexion.CreateCommand();
            desmarcar.Transaction = transaccion;
            desmarcar.CommandText = "DELETE FROM acervo WHERE proceso_id = $proceso;";
            desmarcar.Parameters.AddWithValue("$proceso", idProceso);
            desmarcar.ExecuteNonQuery();
        });
    }

    /// <summary>Los ids de los procesos marcados.</summary>
    public static IReadOnlySet<int> Leer(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var leer = conexion.CreateCommand();
        leer.CommandText = "SELECT proceso_id FROM acervo;";
        using var lector = leer.ExecuteReader();

        var marcados = new HashSet<int>();
        while (lector.Read())
        {
            marcados.Add(lector.GetInt32(0));
        }

        return marcados;
    }
}

/// <summary>
/// El filtro de la lista de procesos: solo los del acervo (RF-22) y por una parte del nombre, sin
/// distinguir mayúsculas (RF-23). Los dos se combinan.
/// </summary>
/// <param name="SoloAcervo">Si se muestran solo los procesos marcados como presentes en el acervo.</param>
/// <param name="Fragmento">
/// La parte del nombre a buscar, tal cual (sin recortar espacios); <c>null</c> o vacío no filtra. Solo se
/// busca en el nombre del proceso, no en la sección ni en el tipo.
/// </param>
public sealed record FiltroProcesos(bool SoloAcervo, string? Fragmento)
{
    /// <summary>Si el proceso figura en la lista con este filtro.</summary>
    public bool Incluye(ProcesoRegistrado proceso, IReadOnlySet<int> acervo)
    {
        ArgumentNullException.ThrowIfNull(proceso);
        ArgumentNullException.ThrowIfNull(acervo);

        if (SoloAcervo && !acervo.Contains(proceso.Id))
        {
            return false;
        }

        return string.IsNullOrEmpty(Fragmento)
            || proceso.Nombre.Contains(Fragmento, StringComparison.OrdinalIgnoreCase);
    }
}
