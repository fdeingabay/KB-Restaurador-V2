using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Vocabulario;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Curaduria;

/// <summary>Cómo clasificó el restaurador un par proceso–valor (RF-16). Sin datos es no tener afirmación.</summary>
public enum Clasificacion
{
    Tipico,
    Posible,
    Excluyente,
}

/// <summary>La fuente de una afirmación (RF-19).</summary>
public abstract record Fuente;

/// <summary>El Atlas: la instantánea y la URL de la búsqueda del valor registrada en ella.</summary>
public sealed record FuenteAtlas(long IdInstantanea, Uri Url) : Fuente;

/// <summary>El criterio del restaurador, con justificación opcional.</summary>
public sealed record FuenteCriterio(string? Justificacion) : Fuente;

/// <summary>Una afirmación sobre un valor del vocabulario para un proceso.</summary>
public sealed record Afirmacion(int IdValor, Clasificacion Clasificacion, Fuente Fuente);

/// <summary>
/// Las afirmaciones del restaurador (RF-16 a RF-19): típico, posible o excluyente por par proceso–valor,
/// siempre con fuente. Un par sin afirmación está sin datos; nada se clasifica solo (AC-20). Cada
/// cambio va en su propia transacción (RNF-05).
/// </summary>
public static class Afirmaciones
{
    /// <summary>
    /// Clasifica el par con fuente Atlas: la búsqueda <c>process-search</c> del valor registrada en la
    /// instantánea. Reemplaza la afirmación que hubiera.
    /// </summary>
    /// <exception cref="ArgumentException">El proceso o el valor no están registrados.</exception>
    /// <exception cref="InvalidOperationException">
    /// El valor es <c>Unknown</c>, o la búsqueda del valor no está registrada en la instantánea.
    /// </exception>
    public static void ClasificarConAtlas(BaseDeDatos bd, int idProceso, int idValor, Clasificacion clasificacion)
    {
        ArgumentNullException.ThrowIfNull(bd);
        var texto = Texto(clasificacion);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            ValidarPar(conexion, transaccion, idProceso, idValor);

            var url = new Uri(ClienteAtlas.Sitio, PedidoAtlas.Busqueda(idValor).Ruta).AbsoluteUri;
            using var buscar = Comando(conexion, transaccion, "SELECT id FROM recurso WHERE url = $url;");
            buscar.Parameters.AddWithValue("$url", url);
            var idRecurso = buscar.ExecuteScalar()
                ?? throw new InvalidOperationException(
                    $"La búsqueda del valor {idValor} ({url}) no está registrada en la instantánea: no se puede citar al Atlas.");

            Guardar(conexion, transaccion, idProceso, idValor, texto, "atlas", idRecurso, null);
        });
    }

    /// <summary>
    /// Clasifica el par con fuente criterio del restaurador. La justificación se guarda tal como se
    /// escribió; si es nula o está en blanco, queda sin justificación. Reemplaza la afirmación que hubiera.
    /// </summary>
    /// <exception cref="ArgumentException">El proceso o el valor no están registrados.</exception>
    /// <exception cref="InvalidOperationException">El valor es <c>Unknown</c>.</exception>
    public static void ClasificarConCriterio(
        BaseDeDatos bd, int idProceso, int idValor, Clasificacion clasificacion, string? justificacion)
    {
        ArgumentNullException.ThrowIfNull(bd);
        var texto = Texto(clasificacion);
        var guardada = string.IsNullOrWhiteSpace(justificacion) ? null : justificacion;

        bd.EnTransaccion((conexion, transaccion) =>
        {
            ValidarPar(conexion, transaccion, idProceso, idValor);
            Guardar(conexion, transaccion, idProceso, idValor, texto, "criterio", null, guardada);
        });
    }

    /// <summary>Pasa el par a sin datos: retira su afirmación (RF-17). Si no tenía, no hace nada.</summary>
    public static void Retirar(BaseDeDatos bd, int idProceso, int idValor)
    {
        ArgumentNullException.ThrowIfNull(bd);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            using var borrar = Comando(conexion, transaccion,
                "DELETE FROM afirmacion WHERE proceso_id = $proceso AND valor_id = $valor;");
            borrar.Parameters.AddWithValue("$proceso", idProceso);
            borrar.Parameters.AddWithValue("$valor", idValor);
            borrar.ExecuteNonQuery();
        });
    }

    /// <summary>Las afirmaciones del proceso, ordenadas por id de valor. Los pares que faltan están sin datos.</summary>
    public static IReadOnlyList<Afirmacion> Leer(BaseDeDatos bd, int idProceso)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var comando = Comando(conexion, null,
            """
            SELECT a.valor_id, a.clasificacion, a.fuente, r.instantanea_id, r.url, a.justificacion
            FROM afirmacion a LEFT JOIN recurso r ON r.id = a.recurso_id
            WHERE a.proceso_id = $proceso ORDER BY a.valor_id;
            """);
        comando.Parameters.AddWithValue("$proceso", idProceso);
        using var lector = comando.ExecuteReader();

        var afirmaciones = new List<Afirmacion>();
        while (lector.Read())
        {
            Fuente fuente = lector.GetString(2) == "atlas"
                ? new FuenteAtlas(lector.GetInt64(3), new Uri(lector.GetString(4)))
                : new FuenteCriterio(lector.IsDBNull(5) ? null : lector.GetString(5));
            afirmaciones.Add(new Afirmacion(lector.GetInt32(0), Clasificacion(lector.GetString(1)), fuente));
        }

        return afirmaciones;
    }

    private static void ValidarPar(SqliteConnection conexion, SqliteTransaction transaccion, int idProceso, int idValor)
    {
        using (var proceso = Comando(conexion, transaccion, "SELECT count(*) FROM proceso WHERE id = $proceso;"))
        {
            proceso.Parameters.AddWithValue("$proceso", idProceso);
            if (proceso.ExecuteScalar() is 0L)
            {
                throw new ArgumentException($"El proceso {idProceso} no está registrado.", nameof(idProceso));
            }
        }

        using var valor = Comando(conexion, transaccion, "SELECT nombre FROM valor WHERE id = $valor;");
        valor.Parameters.AddWithValue("$valor", idValor);
        var nombre = (string?)valor.ExecuteScalar()
            ?? throw new ArgumentException($"El valor {idValor} no está registrado.", nameof(idValor));

        if (string.Equals(nombre, TerminosEspanol.NombreUnknown, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"El valor {idValor} es {TerminosEspanol.NombreUnknown}: no está en el vocabulario y no se clasifica.");
        }
    }

    private static void Guardar(
        SqliteConnection conexion, SqliteTransaction transaccion, int idProceso, int idValor,
        string clasificacion, string fuente, object? idRecurso, string? justificacion)
    {
        using var guardar = Comando(conexion, transaccion,
            """
            INSERT INTO afirmacion (proceso_id, valor_id, clasificacion, fuente, recurso_id, justificacion)
            VALUES ($proceso, $valor, $clasificacion, $fuente, $recurso, $justificacion)
            ON CONFLICT (proceso_id, valor_id) DO UPDATE SET
                clasificacion = excluded.clasificacion, fuente = excluded.fuente,
                recurso_id = excluded.recurso_id, justificacion = excluded.justificacion;
            """);
        guardar.Parameters.AddWithValue("$proceso", idProceso);
        guardar.Parameters.AddWithValue("$valor", idValor);
        guardar.Parameters.AddWithValue("$clasificacion", clasificacion);
        guardar.Parameters.AddWithValue("$fuente", fuente);
        guardar.Parameters.AddWithValue("$recurso", idRecurso ?? DBNull.Value);
        guardar.Parameters.AddWithValue("$justificacion", (object?)justificacion ?? DBNull.Value);
        guardar.ExecuteNonQuery();
    }

    private static string Texto(Clasificacion clasificacion) => clasificacion switch
    {
        Curaduria.Clasificacion.Tipico => "tipico",
        Curaduria.Clasificacion.Posible => "posible",
        Curaduria.Clasificacion.Excluyente => "excluyente",
        _ => throw new ArgumentOutOfRangeException(nameof(clasificacion), clasificacion, "Clasificación desconocida."),
    };

    private static Clasificacion Clasificacion(string texto) => texto switch
    {
        "tipico" => Curaduria.Clasificacion.Tipico,
        "posible" => Curaduria.Clasificacion.Posible,
        "excluyente" => Curaduria.Clasificacion.Excluyente,
        _ => throw new InvalidOperationException($"Clasificación desconocida en la base: {texto}."),
    };

    private static SqliteCommand Comando(SqliteConnection conexion, SqliteTransaction? transaccion, string sql)
    {
        var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = sql;
        return comando;
    }
}
