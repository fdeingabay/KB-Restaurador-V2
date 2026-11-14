using System.Globalization;
using System.Security.Cryptography;
using KbRestaurador.Core.Datos;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Ingesta;

/// <summary>Un recurso de la instantánea: la URL, el SHA-256 de sus bytes y el archivo que los guarda.</summary>
public sealed record RecursoGuardado(Uri Url, string Sha256, long Tamano, DateTimeOffset DescargadoEn, string RutaArchivo);

/// <summary>
/// La instantánea de la ingesta (RF-04): su fecha y, por cada recurso descargado, la URL, el hash y
/// los bytes crudos en la carpeta de recursos. Cada base tiene una sola; una vez completa no admite
/// más recursos (la reingesta está fuera de alcance).
/// </summary>
public sealed class Instantanea
{
    /// <summary>El id de la única instantánea de la base (el esquema no admite otro).</summary>
    private const long IdUnico = 1;

    private readonly BaseDeDatos _bd;
    private readonly CarpetaDatos _carpeta;
    private readonly TimeProvider _tiempo;

    private Instantanea(BaseDeDatos bd, CarpetaDatos carpeta, TimeProvider tiempo, DateTimeOffset iniciadaEn, DateTimeOffset? completadaEn)
    {
        _bd = bd;
        _carpeta = carpeta;
        _tiempo = tiempo;
        IniciadaEn = iniciadaEn;
        CompletadaEn = completadaEn;
    }

    /// <summary>El id con el que la referencian los datos importados (RF-05).</summary>
    public long Id => IdUnico;

    public DateTimeOffset IniciadaEn { get; }

    public DateTimeOffset? CompletadaEn { get; private set; }

    public bool EstaCompleta => CompletadaEn is not null;

    /// <summary>La instantánea registrada en la base, completa o en curso; <c>null</c> si no hay ninguna.</summary>
    public static Instantanea? Abrir(BaseDeDatos bd, CarpetaDatos carpeta, TimeProvider tiempo)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(carpeta);
        ArgumentNullException.ThrowIfNull(tiempo);

        using var conexion = bd.AbrirConexion();
        using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT iniciada_en, completada_en FROM instantanea WHERE id = $id;";
        comando.Parameters.AddWithValue("$id", IdUnico);
        using var lector = comando.ExecuteReader();
        if (!lector.Read())
        {
            return null;
        }

        var completadaEn = lector.IsDBNull(1) ? (DateTimeOffset?)null : LeerFecha(lector.GetString(1));
        return new Instantanea(bd, carpeta, tiempo, LeerFecha(lector.GetString(0)), completadaEn);
    }

    /// <summary>Registra una instantánea nueva, en curso. Falla si la base ya tiene una.</summary>
    public static Instantanea Iniciar(BaseDeDatos bd, CarpetaDatos carpeta, TimeProvider tiempo)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(carpeta);
        ArgumentNullException.ThrowIfNull(tiempo);

        var iniciadaEn = tiempo.GetUtcNow();
        bd.EnTransaccion((conexion, transaccion) =>
        {
            if (Escalar(conexion, transaccion, "SELECT count(*) FROM instantanea;") is not 0L)
            {
                throw new InvalidOperationException(
                    "La base ya tiene una instantánea: cada base tiene una sola y no se vuelve a ingestar.");
            }

            using var comando = Comando(conexion, transaccion,
                "INSERT INTO instantanea (id, iniciada_en) VALUES ($id, $iniciada);");
            comando.Parameters.AddWithValue("$id", IdUnico);
            comando.Parameters.AddWithValue("$iniciada", EscribirFecha(iniciadaEn));
            comando.ExecuteNonQuery();
        });

        return new Instantanea(bd, carpeta, tiempo, iniciadaEn, completadaEn: null);
    }

    /// <summary>
    /// Guarda los bytes del recurso en un archivo nombrado por su SHA-256 y lo registra en su propia
    /// transacción. Falla si la instantánea está completa o si la URL ya está registrada.
    /// </summary>
    /// <remarks>
    /// El archivo se escribe y se baja a disco antes de registrar la fila: un corte en el medio puede
    /// dejar un archivo sin fila (que no cuenta), pero nunca una fila sin su archivo.
    /// </remarks>
    public RecursoGuardado GuardarRecurso(RecursoAtlas recurso)
    {
        ArgumentNullException.ThrowIfNull(recurso);

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(recurso.Contenido));
        var descargadoEn = _tiempo.GetUtcNow();
        var url = recurso.Url.AbsoluteUri;

        _bd.EnTransaccion((conexion, transaccion) =>
        {
            // Se mira en la base y no en esta instancia: otra pudo haberla completado.
            if (Escalar(conexion, transaccion, "SELECT completada_en IS NOT NULL FROM instantanea WHERE id = 1;") is not 0L)
            {
                throw new InvalidOperationException("La instantánea está completa: no admite más recursos.");
            }

            using (var existe = Comando(conexion, transaccion, "SELECT count(*) FROM recurso WHERE url = $url;"))
            {
                existe.Parameters.AddWithValue("$url", url);
                if (existe.ExecuteScalar() is not 0L)
                {
                    throw new InvalidOperationException($"El recurso {url} ya está en la instantánea.");
                }
            }

            EscribirArchivo(sha256, recurso.Contenido);

            using var insertar = Comando(conexion, transaccion,
                "INSERT INTO recurso (instantanea_id, url, sha256, tamano, descargado_en) " +
                "VALUES ($instantanea, $url, $sha256, $tamano, $descargado);");
            insertar.Parameters.AddWithValue("$instantanea", IdUnico);
            insertar.Parameters.AddWithValue("$url", url);
            insertar.Parameters.AddWithValue("$sha256", sha256);
            insertar.Parameters.AddWithValue("$tamano", recurso.Contenido.LongLength);
            insertar.Parameters.AddWithValue("$descargado", EscribirFecha(descargadoEn));
            insertar.ExecuteNonQuery();
        });

        return new RecursoGuardado(recurso.Url, sha256, recurso.Contenido.LongLength, descargadoEn, RutaArchivo(sha256));
    }

    /// <summary>Marca la instantánea como completa. Falla si ya lo estaba.</summary>
    public void Completar()
    {
        var completadaEn = _tiempo.GetUtcNow();
        _bd.EnTransaccion((conexion, transaccion) =>
        {
            using var comando = Comando(conexion, transaccion,
                "UPDATE instantanea SET completada_en = $completada WHERE id = $id AND completada_en IS NULL;");
            comando.Parameters.AddWithValue("$completada", EscribirFecha(completadaEn));
            comando.Parameters.AddWithValue("$id", IdUnico);
            if (comando.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException("La instantánea ya estaba completa.");
            }
        });

        CompletadaEn = completadaEn;
    }

    /// <summary>Los recursos registrados, en el orden en que se guardaron.</summary>
    public IReadOnlyList<RecursoGuardado> Recursos()
    {
        using var conexion = _bd.AbrirConexion();
        using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT url, sha256, tamano, descargado_en FROM recurso WHERE instantanea_id = $id ORDER BY id;";
        comando.Parameters.AddWithValue("$id", IdUnico);
        using var lector = comando.ExecuteReader();

        var recursos = new List<RecursoGuardado>();
        while (lector.Read())
        {
            var sha256 = lector.GetString(1);
            recursos.Add(new RecursoGuardado(
                new Uri(lector.GetString(0)), sha256, lector.GetInt64(2), LeerFecha(lector.GetString(3)), RutaArchivo(sha256)));
        }

        return recursos;
    }

    private string RutaArchivo(string sha256) => Path.Combine(_carpeta.RutaRecursos, sha256);

    private void EscribirArchivo(string sha256, byte[] contenido)
    {
        Directory.CreateDirectory(_carpeta.RutaRecursos);
        var final = RutaArchivo(sha256);
        var temporal = final + ".tmp";

        // Primero a un temporal bajado a disco y después se renombra: el archivo final está entero o
        // no está. Si ya existía (otra URL con el mismo contenido, o un resto de un corte), se
        // reemplaza por los mismos bytes.
        using (var archivo = new FileStream(temporal, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            archivo.Write(contenido);
            archivo.Flush(flushToDisk: true);
        }

        File.Move(temporal, final, overwrite: true);
    }

    private static string EscribirFecha(DateTimeOffset fecha) =>
        fecha.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset LeerFecha(string texto) =>
        DateTimeOffset.Parse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static SqliteCommand Comando(SqliteConnection conexion, SqliteTransaction transaccion, string sql)
    {
        var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = sql;
        return comando;
    }

    private static object? Escalar(SqliteConnection conexion, SqliteTransaction transaccion, string sql)
    {
        using var comando = Comando(conexion, transaccion, sql);
        return comando.ExecuteScalar();
    }
}
