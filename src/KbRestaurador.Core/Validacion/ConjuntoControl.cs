using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Vocabulario;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Validacion;

/// <summary>
/// Una obra del conjunto de control: el proceso que dictaminó el restaurador y los valores observados,
/// ordenados por id. Las facetas sin ningún valor quedaron sin observar.
/// </summary>
public sealed record ObraDeControl(long Id, int IdProceso, IReadOnlyList<int> IdsValores);

/// <summary>
/// El conjunto de control (RF-25 a RF-28): obras ya dictaminadas, cada una con su proceso y uno o más
/// valores del vocabulario en cada faceta observada. Cada cambio va en su propia transacción (RNF-05).
/// </summary>
public static class ConjuntoControl
{
    /// <summary>Agrega una obra y devuelve su id.</summary>
    /// <exception cref="ArgumentException">
    /// Sin proceso dictaminado, con un proceso no registrado, sin valores, o con un valor fuera del
    /// vocabulario (no registrado o <c>Unknown</c>) o repetido (RF-26). No se guarda nada.
    /// </exception>
    public static long Agregar(BaseDeDatos bd, int? idProceso, IReadOnlyCollection<int> idsValores)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(idsValores);

        return bd.EnTransaccion((conexion, transaccion) =>
        {
            var proceso = Validar(conexion, transaccion, idProceso, idsValores);

            using var insertar = Comando(conexion, transaccion,
                "INSERT INTO obra_control (proceso_id) VALUES ($proceso) RETURNING id;");
            insertar.Parameters.AddWithValue("$proceso", proceso);
            var id = (long)insertar.ExecuteScalar()!;

            GuardarValores(conexion, transaccion, id, idsValores);
            return id;
        });
    }

    /// <summary>Reemplaza el proceso dictaminado y los valores de la obra, con las reglas de <see cref="Agregar"/> (RF-27).</summary>
    /// <exception cref="ArgumentException">
    /// La obra no existe, o los datos nuevos no cumplen las reglas de RF-26. La obra queda como estaba.
    /// </exception>
    public static void Editar(BaseDeDatos bd, long idObra, int? idProceso, IReadOnlyCollection<int> idsValores)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(idsValores);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            var proceso = Validar(conexion, transaccion, idProceso, idsValores);

            using var actualizar = Comando(conexion, transaccion,
                "UPDATE obra_control SET proceso_id = $proceso WHERE id = $obra;");
            actualizar.Parameters.AddWithValue("$proceso", proceso);
            actualizar.Parameters.AddWithValue("$obra", idObra);
            if (actualizar.ExecuteNonQuery() == 0)
            {
                throw new ArgumentException($"La obra {idObra} no está en el conjunto de control.", nameof(idObra));
            }

            using var borrar = Comando(conexion, transaccion, "DELETE FROM obra_valor WHERE obra_id = $obra;");
            borrar.Parameters.AddWithValue("$obra", idObra);
            borrar.ExecuteNonQuery();

            GuardarValores(conexion, transaccion, idObra, idsValores);
        });
    }

    /// <summary>Saca la obra del conjunto de control (RF-28), con sus valores. Si no existe, no hace nada.</summary>
    public static void Borrar(BaseDeDatos bd, long idObra)
    {
        ArgumentNullException.ThrowIfNull(bd);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            // Los valores se borran por ON DELETE CASCADE.
            using var borrar = Comando(conexion, transaccion, "DELETE FROM obra_control WHERE id = $obra;");
            borrar.Parameters.AddWithValue("$obra", idObra);
            borrar.ExecuteNonQuery();
        });
    }

    /// <summary>Las obras del conjunto de control, ordenadas por id.</summary>
    public static IReadOnlyList<ObraDeControl> Leer(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var comando = Comando(conexion, null,
            """
            SELECT o.id, o.proceso_id, v.valor_id
            FROM obra_control o JOIN obra_valor v ON v.obra_id = o.id
            ORDER BY o.id, v.valor_id;
            """);
        using var lector = comando.ExecuteReader();

        var obras = new List<ObraDeControl>();
        List<int>? valores = null;
        while (lector.Read())
        {
            var id = lector.GetInt64(0);
            if (obras.Count == 0 || obras[^1].Id != id)
            {
                valores = [];
                obras.Add(new ObraDeControl(id, lector.GetInt32(1), valores));
            }

            valores!.Add(lector.GetInt32(2));
        }

        return obras;
    }

    /// <summary>Las reglas de RF-26. Devuelve el proceso ya verificado.</summary>
    private static int Validar(
        SqliteConnection conexion, SqliteTransaction transaccion, int? idProceso, IReadOnlyCollection<int> idsValores)
    {
        if (idProceso is not { } proceso)
        {
            throw new ArgumentException("La obra no tiene proceso dictaminado.", nameof(idProceso));
        }

        using (var buscar = Comando(conexion, transaccion, "SELECT count(*) FROM proceso WHERE id = $proceso;"))
        {
            buscar.Parameters.AddWithValue("$proceso", proceso);
            if (buscar.ExecuteScalar() is 0L)
            {
                throw new ArgumentException($"El proceso {proceso} no está registrado.", nameof(idProceso));
            }
        }

        if (idsValores.Count == 0)
        {
            throw new ArgumentException("La obra no tiene ningún valor observado.", nameof(idsValores));
        }

        var vistos = new HashSet<int>();
        foreach (var idValor in idsValores)
        {
            if (!vistos.Add(idValor))
            {
                throw new ArgumentException($"El valor {idValor} está repetido en la obra.", nameof(idsValores));
            }

            using var buscar = Comando(conexion, transaccion, "SELECT nombre FROM valor WHERE id = $valor;");
            buscar.Parameters.AddWithValue("$valor", idValor);
            var nombre = (string?)buscar.ExecuteScalar()
                ?? throw new ArgumentException(
                    $"El valor {idValor} no está registrado: está fuera del vocabulario.", nameof(idsValores));

            if (string.Equals(nombre, TerminosEspanol.NombreUnknown, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    $"El valor {idValor} es {TerminosEspanol.NombreUnknown}: no está en el vocabulario y no se puede observar.",
                    nameof(idsValores));
            }
        }

        return proceso;
    }

    private static void GuardarValores(
        SqliteConnection conexion, SqliteTransaction transaccion, long idObra, IReadOnlyCollection<int> idsValores)
    {
        using var insertar = Comando(conexion, transaccion,
            "INSERT INTO obra_valor (obra_id, valor_id) VALUES ($obra, $valor);");
        insertar.Parameters.AddWithValue("$obra", idObra);
        var valor = insertar.Parameters.Add("$valor", SqliteType.Integer);
        foreach (var idValor in idsValores)
        {
            valor.Value = idValor;
            insertar.ExecuteNonQuery();
        }
    }

    private static SqliteCommand Comando(SqliteConnection conexion, SqliteTransaction? transaccion, string sql)
    {
        var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = sql;
        return comando;
    }
}
