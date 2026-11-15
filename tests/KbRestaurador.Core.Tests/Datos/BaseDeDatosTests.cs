using KbRestaurador.Core.Datos;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Tests.Datos;

public sealed class BaseDeDatosTests : IDisposable
{
    private static readonly string[] UnaTabla = ["CREATE TABLE dato (valor TEXT NOT NULL);"];

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public void La_carpeta_de_datos_esta_junto_al_ejecutable()
    {
        var carpeta = CarpetaDatos.JuntoAlEjecutable();

        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "datos"), carpeta.Ruta);
        Assert.Equal(Path.Combine(carpeta.Ruta, "kb.sqlite"), carpeta.RutaBase);
    }

    [Fact]
    public void Abrir_crea_la_carpeta_y_la_base()
    {
        BaseDeDatos.Abrir(_carpeta);

        Assert.True(File.Exists(_carpeta.RutaBase));
    }

    [Fact]
    public void El_esquema_actual_tiene_la_instantanea_sus_recursos_las_facetas_el_catalogo_la_matriz_los_terminos_las_afirmaciones_la_ultima_ficha_el_conjunto_de_control_y_el_acervo()
    {
        var bd = BaseDeDatos.Abrir(_carpeta);

        Assert.Equal(9, bd.Version);
        using var conexion = bd.AbrirConexion();
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'instantanea';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'recurso';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'faceta';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'valor';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'seccion';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'tipo';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'proceso';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'especimen';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'matriz';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'termino_espanol';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'afirmacion';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'ultima_ficha';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'obra_control';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'obra_valor';"));
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'acervo';"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void La_base_no_admite_una_segunda_instantanea(int idDeLaSegunda)
    {
        var bd = BaseDeDatos.Abrir(_carpeta);
        using var conexion = bd.AbrirConexion();
        Ejecutar(conexion, "INSERT INTO instantanea (id, iniciada_en) VALUES (1, '2026-11-14T00:00:00.0000000+00:00');");

        var error = Assert.Throws<SqliteException>(() => Ejecutar(conexion,
            $"INSERT INTO instantanea (id, iniciada_en) VALUES ({idDeLaSegunda}, '2026-11-14T00:00:00.0000000+00:00');"));

        Assert.Equal(19, error.SqliteErrorCode); // SQLITE_CONSTRAINT
        Assert.Equal(1L, Escalar(conexion, "SELECT count(*) FROM instantanea;"));
    }

    [Fact]
    public void Un_recurso_no_puede_quedar_sin_instantanea()
    {
        var bd = BaseDeDatos.Abrir(_carpeta);
        using var conexion = bd.AbrirConexion();

        var error = Assert.Throws<SqliteException>(() => Ejecutar(conexion,
            "INSERT INTO recurso (instantanea_id, url, sha256, tamano, descargado_en) " +
            $"VALUES (1, 'https://www.rit.edu/ipi/graphicsatlas/api/images/sections/with-relations', '{new string('0', 64)}', 0, 'x');"));

        Assert.Equal(19, error.SqliteErrorCode); // SQLITE_CONSTRAINT (clave foránea)
    }

    [Fact]
    public void La_conexion_queda_en_WAL_con_sincronizacion_completa_y_claves_foraneas()
    {
        var bd = BaseDeDatos.Abrir(_carpeta);

        using var conexion = bd.AbrirConexion();
        Assert.Equal("wal", Escalar(conexion, "PRAGMA journal_mode;"));
        Assert.Equal(2L, Escalar(conexion, "PRAGMA synchronous;")); // 2 = FULL
        Assert.Equal(1L, Escalar(conexion, "PRAGMA foreign_keys;"));
    }

    [Fact]
    public void Las_migraciones_pendientes_se_aplican_una_sola_vez()
    {
        var bd = BaseDeDatos.Abrir(_carpeta, UnaTabla);
        Assert.Equal(1, bd.Version);

        string[] dos = [UnaTabla[0], "CREATE TABLE otro (id INTEGER PRIMARY KEY);"];
        bd = BaseDeDatos.Abrir(_carpeta, dos);
        Assert.Equal(2, bd.Version);

        // Si volviera a aplicar la primera, CREATE TABLE fallaría por tabla existente.
        bd = BaseDeDatos.Abrir(_carpeta, dos);
        using var conexion = bd.AbrirConexion();
        Assert.Equal(2L, Escalar(conexion, "PRAGMA user_version;"));
    }

    [Fact]
    public void Una_migracion_que_falla_no_deja_nada_a_medias()
    {
        BaseDeDatos.Abrir(_carpeta, UnaTabla);

        string[] conError = [UnaTabla[0], "CREATE TABLE nueva (x); ESTO NO ES SQL;"];
        Assert.ThrowsAny<SqliteException>(() => BaseDeDatos.Abrir(_carpeta, conError));

        var bd = BaseDeDatos.Abrir(_carpeta, UnaTabla);
        using var conexion = bd.AbrirConexion();
        Assert.Equal(1L, Escalar(conexion, "PRAGMA user_version;"));
        Assert.Equal(0L, Escalar(conexion, "SELECT count(*) FROM sqlite_master WHERE name = 'nueva';"));
    }

    [Fact]
    public void Una_base_de_una_version_mas_nueva_no_se_abre()
    {
        string[] dos = [UnaTabla[0], "CREATE TABLE otro (id INTEGER PRIMARY KEY);"];
        BaseDeDatos.Abrir(_carpeta, dos);

        var error = Assert.Throws<InvalidOperationException>(() => BaseDeDatos.Abrir(_carpeta, UnaTabla));
        Assert.Contains("más nueva", error.Message);
    }

    [Fact]
    public void Lo_guardado_en_una_transaccion_persiste_al_reabrir()
    {
        var bd = BaseDeDatos.Abrir(_carpeta, UnaTabla);

        bd.EnTransaccion((c, t) => Insertar(c, t, "guardado"));

        var reabierta = BaseDeDatos.Abrir(_carpeta, UnaTabla);
        using var conexion = reabierta.AbrirConexion();
        Assert.Equal("guardado", Escalar(conexion, "SELECT valor FROM dato;"));
    }

    [Fact]
    public void Si_la_transaccion_falla_no_se_guarda_nada()
    {
        var bd = BaseDeDatos.Abrir(_carpeta, UnaTabla);

        Assert.Throws<InvalidOperationException>(() => bd.EnTransaccion((c, t) =>
        {
            Insertar(c, t, "a medias");
            throw new InvalidOperationException("falla después de insertar");
        }));

        using var conexion = bd.AbrirConexion();
        Assert.Equal(0L, Escalar(conexion, "SELECT count(*) FROM dato;"));
    }

    private static void Insertar(SqliteConnection conexion, SqliteTransaction transaccion, string valor)
    {
        using var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = "INSERT INTO dato (valor) VALUES ($valor);";
        comando.Parameters.AddWithValue("$valor", valor);
        comando.ExecuteNonQuery();
    }

    private static void Ejecutar(SqliteConnection conexion, string sql)
    {
        using var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        comando.ExecuteNonQuery();
    }

    private static object? Escalar(SqliteConnection conexion, string sql)
    {
        using var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        return comando.ExecuteScalar();
    }
}
