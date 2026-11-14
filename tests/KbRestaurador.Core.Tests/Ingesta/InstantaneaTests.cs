using System.Security.Cryptography;
using System.Text;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Ingesta;

public sealed class InstantaneaTests : IDisposable
{
    private static readonly DateTimeOffset Inicio = new(2026, 11, 14, 10, 0, 0, TimeSpan.Zero);

    private static readonly RecursoAtlas Catalogo = new(
        new Uri("https://www.rit.edu/ipi/graphicsatlas/api/images/sections/with-relations"),
        Encoding.UTF8.GetBytes("{\"catálogo\": []}"));

    private static readonly RecursoAtlas Busqueda12 = new(
        new Uri("https://www.rit.edu/ipi/graphicsatlas/api/images/process-search?items=12"),
        [0xEF, 0xBB, 0xBF, 0x00, 0xFF, (byte)'<']);

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly TiempoFalso _tiempo = new(Inicio);
    private readonly BaseDeDatos _bd;

    public InstantaneaTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public void Una_base_nueva_no_tiene_instantanea()
    {
        Assert.Null(Instantanea.Abrir(_bd, _carpeta, _tiempo));
    }

    [Fact]
    public void Al_iniciar_queda_registrada_con_su_fecha_y_en_curso()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);

        Assert.Equal(Inicio, instantanea.IniciadaEn);
        Assert.False(instantanea.EstaCompleta);
        Assert.Null(instantanea.CompletadaEn);
        Assert.Empty(instantanea.Recursos());
    }

    [Fact]
    public void El_archivo_guardado_tiene_el_hash_registrado()
    {
        // AC-04: el hash registrado de cada recurso coincide con el del archivo guardado.
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);

        instantanea.GuardarRecurso(Catalogo);
        instantanea.GuardarRecurso(Busqueda12);

        var recursos = instantanea.Recursos();
        Assert.Equal(2, recursos.Count);
        foreach (var (guardado, original) in recursos.Zip([Catalogo, Busqueda12]))
        {
            Assert.Equal(original.Url, guardado.Url);
            Assert.Equal(Sha256(original.Contenido), guardado.Sha256);
            Assert.Equal(original.Contenido.Length, guardado.Tamano);
            Assert.Equal(Path.Combine(_carpeta.RutaRecursos, guardado.Sha256), guardado.RutaArchivo);
            Assert.Equal(original.Contenido, File.ReadAllBytes(guardado.RutaArchivo));
            Assert.Equal(guardado.Sha256, Sha256(File.ReadAllBytes(guardado.RutaArchivo)));
        }
    }

    [Fact]
    public void Cada_recurso_registra_cuando_se_descargo()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);

        _tiempo.Ahora = Inicio.AddSeconds(3);
        instantanea.GuardarRecurso(Catalogo);
        _tiempo.Ahora = Inicio.AddSeconds(7);
        instantanea.GuardarRecurso(Busqueda12);

        Assert.Equal([Inicio.AddSeconds(3), Inicio.AddSeconds(7)], instantanea.Recursos().Select(r => r.DescargadoEn));
    }

    [Fact]
    public void Una_segunda_instantanea_no_se_inicia()
    {
        Instantanea.Iniciar(_bd, _carpeta, _tiempo);

        var error = Assert.Throws<InvalidOperationException>(() => Instantanea.Iniciar(_bd, _carpeta, _tiempo));
        Assert.Contains("ya tiene una instantánea", error.Message);
    }

    [Fact]
    public void Completar_registra_la_fecha_y_despues_no_admite_mas_recursos()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);
        instantanea.GuardarRecurso(Catalogo);

        _tiempo.Ahora = Inicio.AddMinutes(5);
        instantanea.Completar();

        Assert.True(instantanea.EstaCompleta);
        Assert.Equal(Inicio.AddMinutes(5), instantanea.CompletadaEn);
        Assert.Throws<InvalidOperationException>(() => instantanea.GuardarRecurso(Busqueda12));
        Assert.Throws<InvalidOperationException>(() => instantanea.Completar());
        Assert.Single(instantanea.Recursos());
        Assert.False(File.Exists(Path.Combine(_carpeta.RutaRecursos, Sha256(Busqueda12.Contenido))));
    }

    [Fact]
    public void Una_instantanea_completada_desde_otra_instancia_tampoco_admite_recursos()
    {
        var una = Instantanea.Iniciar(_bd, _carpeta, _tiempo);
        var otra = Instantanea.Abrir(_bd, _carpeta, _tiempo)!;

        otra.Completar();

        Assert.Throws<InvalidOperationException>(() => una.GuardarRecurso(Catalogo));
        Assert.Empty(una.Recursos());
    }

    [Fact]
    public void Una_url_repetida_no_deja_archivo_ni_fila_nuevos()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);
        instantanea.GuardarRecurso(Catalogo);
        var otroContenido = Catalogo with { Contenido = Encoding.UTF8.GetBytes("otra versión") };

        var error = Assert.Throws<InvalidOperationException>(() => instantanea.GuardarRecurso(otroContenido));

        Assert.Contains(Catalogo.Url.AbsoluteUri, error.Message);
        Assert.Single(instantanea.Recursos());
        Assert.Equal([Sha256(Catalogo.Contenido)], ArchivosDeRecursos());
    }

    [Fact]
    public void Al_reabrir_la_base_estan_la_instantanea_en_curso_y_sus_recursos()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);
        instantanea.GuardarRecurso(Catalogo);

        var reabierta = Instantanea.Abrir(BaseDeDatos.Abrir(_carpeta), _carpeta, _tiempo);

        Assert.NotNull(reabierta);
        Assert.Equal(Inicio, reabierta.IniciadaEn);
        Assert.False(reabierta.EstaCompleta);
        Assert.Equal([Catalogo.Url], reabierta.Recursos().Select(r => r.Url));

        // Retomada, sigue admitiendo recursos.
        reabierta.GuardarRecurso(Busqueda12);
        Assert.Equal(2, reabierta.Recursos().Count);
    }

    [Fact]
    public void Al_reabrir_la_base_una_instantanea_completa_sigue_completa()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);
        instantanea.GuardarRecurso(Catalogo);
        _tiempo.Ahora = Inicio.AddMinutes(5);
        instantanea.Completar();

        var reabierta = Instantanea.Abrir(BaseDeDatos.Abrir(_carpeta), _carpeta, _tiempo);

        Assert.NotNull(reabierta);
        Assert.True(reabierta.EstaCompleta);
        Assert.Equal(Inicio.AddMinutes(5), reabierta.CompletadaEn);
        Assert.Single(reabierta.Recursos());
    }

    [Fact]
    public void Archivos_sueltos_en_la_carpeta_de_recursos_no_cuentan_ni_molestan()
    {
        // Lo que puede dejar un corte de energía entre escribir el archivo y registrar la fila.
        var sha = Sha256(Catalogo.Contenido);
        Directory.CreateDirectory(_carpeta.RutaRecursos);
        File.WriteAllText(Path.Combine(_carpeta.RutaRecursos, sha + ".tmp"), "a medio escribir");
        File.WriteAllText(Path.Combine(_carpeta.RutaRecursos, new string('a', 64)), "sin fila");

        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);
        Assert.Empty(instantanea.Recursos());

        var guardado = instantanea.GuardarRecurso(Catalogo);

        Assert.Equal(Catalogo.Contenido, File.ReadAllBytes(guardado.RutaArchivo));
        Assert.False(File.Exists(Path.Combine(_carpeta.RutaRecursos, sha + ".tmp")));
        Assert.Single(instantanea.Recursos());
    }

    [Fact]
    public void La_fila_del_recurso_remite_a_la_instantanea()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, _tiempo);
        instantanea.GuardarRecurso(Catalogo);

        using var conexion = _bd.AbrirConexion();
        using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT instantanea_id FROM recurso;";
        Assert.Equal(instantanea.Id, (long)comando.ExecuteScalar()!);
    }

    private string[] ArchivosDeRecursos() =>
        Directory.GetFiles(_carpeta.RutaRecursos).Select(Path.GetFileName).Order().ToArray()!;

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private sealed class TiempoFalso(DateTimeOffset ahora) : TimeProvider
    {
        public DateTimeOffset Ahora { get; set; } = ahora;

        public override DateTimeOffset GetUtcNow() => Ahora;
    }
}
