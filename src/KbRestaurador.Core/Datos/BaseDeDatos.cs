using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Datos;

/// <summary>
/// Acceso a la base SQLite de la carpeta de datos, en modo WAL y con el esquema al día.
/// Cada dato guardado va en su propia transacción (RNF-05) mediante <see cref="EnTransaccion"/>.
/// </summary>
public sealed class BaseDeDatos
{
    private readonly string _cadenaConexion;

    private BaseDeDatos(string cadenaConexion, int version)
    {
        _cadenaConexion = cadenaConexion;
        Version = version;
    }

    /// <summary>Versión del esquema de la base abierta.</summary>
    public int Version { get; }

    /// <summary>Abre (o crea) la base de la carpeta y aplica las migraciones pendientes.</summary>
    public static BaseDeDatos Abrir(CarpetaDatos carpeta) => Abrir(carpeta, Migraciones.Todas);

    internal static BaseDeDatos Abrir(CarpetaDatos carpeta, IReadOnlyList<string> migraciones)
    {
        Directory.CreateDirectory(carpeta.Ruta);

        var cadena = new SqliteConnectionStringBuilder
        {
            DataSource = carpeta.RutaBase,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
            // Sin pool: al cerrar la última conexión no queda ningún archivo abierto, así la
            // carpeta se puede copiar o reemplazar con la aplicación cerrada (RNF-04).
            Pooling = false,
        }.ToString();

        using var conexion = AbrirConexion(cadena);
        ActivarWal(conexion);
        var version = Migrar(conexion, migraciones);
        return new BaseDeDatos(cadena, version);
    }

    /// <summary>Conexión abierta y configurada. Quien la pide la cierra.</summary>
    public SqliteConnection AbrirConexion() => AbrirConexion(_cadenaConexion);

    /// <summary>Ejecuta <paramref name="accion"/> en una transacción: o se guarda entera o nada.</summary>
    public void EnTransaccion(Action<SqliteConnection, SqliteTransaction> accion) =>
        EnTransaccion<object?>((c, t) =>
        {
            accion(c, t);
            return null;
        });

    /// <inheritdoc cref="EnTransaccion(Action{SqliteConnection, SqliteTransaction})"/>
    public T EnTransaccion<T>(Func<SqliteConnection, SqliteTransaction, T> accion)
    {
        using var conexion = AbrirConexion();
        using var transaccion = conexion.BeginTransaction();
        var resultado = accion(conexion, transaccion);
        transaccion.Commit();
        return resultado;
    }

    private static SqliteConnection AbrirConexion(string cadena)
    {
        var conexion = new SqliteConnection(cadena);
        conexion.Open();
        // En WAL, FULL sincroniza el WAL en cada commit: un corte de energía no pierde ninguna
        // transacción confirmada (AC-46). Con NORMAL podrían perderse las últimas.
        Ejecutar(conexion, "PRAGMA synchronous = FULL;");
        return conexion;
    }

    private static void ActivarWal(SqliteConnection conexion)
    {
        // El modo WAL queda grabado en el archivo; se pide en cada apertura por si la base vino de
        // otro lado.
        using var comando = conexion.CreateCommand();
        comando.CommandText = "PRAGMA journal_mode = WAL;";
        var modo = (string?)comando.ExecuteScalar();
        if (!string.Equals(modo, "wal", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"No se pudo activar el modo WAL en la base (quedó en '{modo}').");
        }
    }

    private static int Migrar(SqliteConnection conexion, IReadOnlyList<string> migraciones)
    {
        var version = LeerVersion(conexion);
        if (version > migraciones.Count)
        {
            throw new InvalidOperationException(
                $"La base de datos es de una versión más nueva de la aplicación (esquema {version}; " +
                $"esta versión conoce hasta el {migraciones.Count}). Abrila con una versión más nueva.");
        }

        for (var i = version; i < migraciones.Count; i++)
        {
            // Cada migración, con su número de versión, se aplica entera o no se aplica.
            using var transaccion = conexion.BeginTransaction();
            Ejecutar(conexion, migraciones[i], transaccion);
            Ejecutar(conexion, $"PRAGMA user_version = {i + 1};", transaccion);
            transaccion.Commit();
        }

        return migraciones.Count;
    }

    private static int LeerVersion(SqliteConnection conexion)
    {
        using var comando = conexion.CreateCommand();
        comando.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(comando.ExecuteScalar());
    }

    private static void Ejecutar(SqliteConnection conexion, string sql, SqliteTransaction? transaccion = null)
    {
        using var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = sql;
        comando.ExecuteNonQuery();
    }
}
