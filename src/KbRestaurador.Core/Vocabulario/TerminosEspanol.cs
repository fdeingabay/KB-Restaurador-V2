using KbRestaurador.Core.Datos;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Vocabulario;

/// <summary>
/// El término en español, opcional, de cada valor del vocabulario, por el id del valor (RF-12).
/// </summary>
/// <remarks>
/// El término se guarda tal como lo escribió el restaurador, sin recortar ni corregir. Cada cambio va
/// en su propia transacción (RNF-05). <c>Unknown</c> no admite término porque no está en el
/// vocabulario (RF-33); se reconoce por su nombre exacto en el Atlas.
/// </remarks>
public static class TerminosEspanol
{
    /// <summary>El nombre con que el Atlas registra el valor que queda fuera del vocabulario (RF-33).</summary>
    internal const string NombreUnknown = "Unknown";

    /// <summary>Carga o modifica el término en español del valor.</summary>
    /// <exception cref="ArgumentException">
    /// El término está vacío o tiene solo espacios, o el valor no está registrado.
    /// </exception>
    /// <exception cref="InvalidOperationException">El valor es <c>Unknown</c>.</exception>
    public static void Fijar(BaseDeDatos bd, int idValor, string termino)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(termino);
        if (string.IsNullOrWhiteSpace(termino))
        {
            throw new ArgumentException("El término en español no puede quedar en blanco.", nameof(termino));
        }

        bd.EnTransaccion((conexion, transaccion) =>
        {
            using var buscar = Comando(conexion, transaccion, "SELECT nombre FROM valor WHERE id = $valor;", idValor);
            var nombre = (string?)buscar.ExecuteScalar()
                ?? throw new ArgumentException($"El valor {idValor} no está registrado.", nameof(idValor));

            if (string.Equals(nombre, NombreUnknown, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"El valor {idValor} es {NombreUnknown}: no está en el vocabulario y no admite término en español.");
            }

            using var guardar = Comando(conexion, transaccion,
                """
                INSERT INTO termino_espanol (valor_id, termino) VALUES ($valor, $termino)
                ON CONFLICT (valor_id) DO UPDATE SET termino = excluded.termino;
                """,
                idValor);
            guardar.Parameters.AddWithValue("$termino", termino);
            guardar.ExecuteNonQuery();
        });
    }

    /// <summary>Borra el término en español del valor; si no tenía, no hace nada.</summary>
    public static void Borrar(BaseDeDatos bd, int idValor)
    {
        ArgumentNullException.ThrowIfNull(bd);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            using var borrar = Comando(conexion, transaccion, "DELETE FROM termino_espanol WHERE valor_id = $valor;", idValor);
            borrar.ExecuteNonQuery();
        });
    }

    /// <summary>El término en español del valor, o <c>null</c> si el restaurador no lo cargó.</summary>
    public static string? Leer(BaseDeDatos bd, int idValor)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var leer = Comando(conexion, null, "SELECT termino FROM termino_espanol WHERE valor_id = $valor;", idValor);
        return (string?)leer.ExecuteScalar();
    }

    /// <summary>Los términos en español cargados, por id de valor. Los valores sin término no figuran.</summary>
    public static IReadOnlyDictionary<int, string> LeerTodos(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var leer = conexion.CreateCommand();
        leer.CommandText = "SELECT valor_id, termino FROM termino_espanol;";
        using var lector = leer.ExecuteReader();

        var terminos = new Dictionary<int, string>();
        while (lector.Read())
        {
            terminos[lector.GetInt32(0)] = lector.GetString(1);
        }

        return terminos;
    }

    private static SqliteCommand Comando(SqliteConnection conexion, SqliteTransaction? transaccion, string sql, int idValor)
    {
        var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = sql;
        comando.Parameters.AddWithValue("$valor", idValor);
        return comando;
    }
}
