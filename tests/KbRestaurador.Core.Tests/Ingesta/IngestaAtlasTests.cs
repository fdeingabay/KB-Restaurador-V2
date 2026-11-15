using System.Net;
using System.Security.Cryptography;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Ingesta;

/// <summary>
/// La ingesta completa contra un Atlas falso que sirve los fixtures sintéticos: <c>filters.json</c>,
/// <c>sections-with-relations.json</c> y las búsquedas que hay en fixtures (143, 147 y 9001). Las
/// búsquedas de los demás valores responden un árbol vacío, que es una búsqueda válida.
/// </summary>
public sealed class IngestaAtlasTests : IDisposable
{
    private const string Api = "https://www.rit.edu/ipi/graphicsatlas/api/images/";
    private const string UrlFiltros = Api + "filters";
    private const string UrlCatalogo = Api + "sections/with-relations";

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    /// <summary>Los 20 valores de <c>filters.json</c>, incluidos los <c>Unknown</c>.</summary>
    private static readonly int[] ValoresDeFiltros =
        [71, 75, 83, 9002, 91, 95, 103, 107, 115, 119, 123, 127, 139, 143, 147, 167, 171, 9001, 195, 199];

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;
    private readonly AtlasFalso _atlas = new();

    public IngestaAtlasTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        _atlas.Recursos[UrlFiltros] = Fixture("filters.json");
        _atlas.Recursos[UrlCatalogo] = Fixture("sections-with-relations.json");
        _atlas.Recursos[UrlBusqueda(143)] = Fixture("process-search-143.json");
        _atlas.Recursos[UrlBusqueda(147)] = Fixture("process-search-147.json");
        _atlas.Recursos[UrlBusqueda(9001)] = Fixture("process-search-9001.json");
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public async Task Pide_filters_despues_el_catalogo_y_despues_una_busqueda_por_cada_valor()
    {
        // RF-03: una búsqueda por cada valor de cada faceta, Unknown incluido (RF-33), y nada más.
        await Ingestar();

        Assert.Equal(UrlFiltros, _atlas.Pedidos[0]);
        Assert.Equal(UrlCatalogo, _atlas.Pedidos[1]);
        Assert.Equal(
            ValoresDeFiltros.Select(UrlBusqueda).Order(),
            _atlas.Pedidos.Skip(2).Order());
    }

    [Fact]
    public async Task Termina_con_la_instantanea_completa_y_cada_recurso_con_su_url_y_su_hash()
    {
        // AC-04: el hash registrado de cada recurso coincide con el del archivo guardado.
        var instantanea = await Ingestar();

        Assert.True(instantanea.EstaCompleta);
        Assert.True(Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.EstaCompleta);

        var recursos = instantanea.Recursos();
        Assert.Equal(_atlas.Pedidos, recursos.Select(r => r.Url.AbsoluteUri));
        Assert.All(recursos, r =>
        {
            var bytes = File.ReadAllBytes(r.RutaArchivo);
            Assert.Equal(_atlas.Servido(r.Url.AbsoluteUri), bytes);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), r.Sha256);
        });
    }

    [Fact]
    public async Task Registra_las_facetas_el_catalogo_y_la_matriz()
    {
        await Ingestar();

        Assert.Equal(9, CargaFiltros.Leer(_bd).Count);
        Assert.NotEmpty(CargaCatalogo.Leer(_bd));
        Assert.Equal([4, 5, 11, 155, 159, 563, 655, 663, 9101, 9102], CargaMatriz.EspecimenesConValor(_bd, 147));
        Assert.Equal([151, 183], CargaMatriz.EspecimenesConValor(_bd, 143));
        Assert.Empty(CargaMatriz.EspecimenesConValor(_bd, 9001));
    }

    [Fact]
    public async Task Una_faceta_desconocida_en_filters_interrumpe_la_ingesta_sin_pedir_nada_mas()
    {
        // AC-52
        _atlas.Recursos[UrlFiltros] = Fixture("filters-faceta-desconocida.json");

        var error = await Assert.ThrowsAsync<IngestaInterrumpidaException>(Ingestar);

        Assert.Contains("Invented Facet", error.Message);
        Assert.Equal([UrlFiltros], _atlas.Pedidos);
        Assert.False(Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.EstaCompleta);
    }

    [Fact]
    public async Task Un_especimen_desconocido_en_una_busqueda_interrumpe_la_ingesta_sin_pedir_nada_mas()
    {
        // AC-53
        _atlas.Recursos[UrlBusqueda(147)] = Fixture("process-search-especimen-desconocido.json");

        var error = await Assert.ThrowsAsync<IngestaInterrumpidaException>(Ingestar);

        Assert.Contains("el espécimen 9999", error.Message);
        Assert.Equal(UrlBusqueda(147), _atlas.Pedidos[^1]);
        Assert.False(Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.EstaCompleta);
    }

    [Fact]
    public async Task Si_el_atlas_responde_con_error_la_ingesta_se_corta_sin_completar_la_instantanea()
    {
        _atlas.Errores.Add(UrlCatalogo);

        await Assert.ThrowsAsync<HttpRequestException>(Ingestar);

        Assert.Equal([UrlFiltros, UrlCatalogo], _atlas.Pedidos);
        Assert.False(Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.EstaCompleta);
    }

    [Fact]
    public async Task Con_una_instantanea_completa_no_hace_ningun_pedido()
    {
        // Cada base tiene una sola instantánea (sin reingesta); una completa no se reanuda.
        Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System).Completar();

        await Assert.ThrowsAsync<InvalidOperationException>(Ingestar);

        Assert.Empty(_atlas.Pedidos);
    }

    [Fact]
    public async Task Informa_el_progreso_despues_de_cada_pedido_y_el_total_una_vez_conocidas_las_facetas()
    {
        // AC-07: arranca en 0 sin total; con filters ya se conoce el total (filters + catálogo + una
        // búsqueda por valor) y al terminar los descargados son el total.
        var progreso = new ProgresoRegistrado();
        var total = 2 + ValoresDeFiltros.Length;

        await IngestarCon(progreso);

        Assert.Equal(new ProgresoIngesta(0, null), progreso.Informes[0]);
        Assert.Equal(new ProgresoIngesta(1, total), progreso.Informes[1]);
        Assert.Equal(
            Enumerable.Range(0, total + 1),
            progreso.Informes.Select(informe => informe.Descargados));
        Assert.All(progreso.Informes.Skip(1), informe => Assert.Equal(total, informe.Total));
        Assert.Equal(new ProgresoIngesta(total, total), progreso.Informes[^1]);
        Assert.Equal(total, _atlas.Pedidos.Count);
    }

    [Fact]
    public async Task Reanuda_una_ingesta_cortada_sin_volver_a_pedir_lo_descargado()
    {
        // AC-06: el corte deja N recursos guardados; al reanudar el progreso arranca en N, no se piden de
        // nuevo y cada pedido suma 1.
        _atlas.Errores.Add(UrlBusqueda(147));
        await Assert.ThrowsAsync<HttpRequestException>(Ingestar);
        var descargados = Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.Recursos()
            .Select(r => r.Url.AbsoluteUri)
            .ToList();
        var n = descargados.Count;
        Assert.True(n > 2);

        _atlas.Errores.Clear();
        _atlas.Pedidos.Clear();
        var progreso = new ProgresoRegistrado();
        var total = 2 + ValoresDeFiltros.Length;
        var instantanea = await IngestarCon(progreso);

        Assert.True(instantanea.EstaCompleta);
        Assert.Empty(_atlas.Pedidos.Intersect(descargados));
        Assert.Equal(UrlBusqueda(147), _atlas.Pedidos[0]);
        Assert.Equal(total - n, _atlas.Pedidos.Count);
        Assert.Equal(new ProgresoIngesta(n, total), progreso.Informes[0]);
        Assert.Equal(Enumerable.Range(n, total - n + 1), progreso.Informes.Select(informe => informe.Descargados));
        Assert.Equal(new ProgresoIngesta(total, total), progreso.Informes[^1]);

        Assert.Equal(total, instantanea.Recursos().Count);
        Assert.Equal([4, 5, 11, 155, 159, 563, 655, 663, 9101, 9102], CargaMatriz.EspecimenesConValor(_bd, 147));
        Assert.Equal([151, 183], CargaMatriz.EspecimenesConValor(_bd, 143));
    }

    [Fact]
    public async Task Al_reanudar_carga_lo_guardado_que_quedo_sin_cargar_y_no_repite_lo_cargado()
    {
        // Un corte entre guardar un recurso y cargarlo: el recurso está en la instantánea pero sus datos
        // no. Al reanudar se carga desde la carpeta de datos, sin pedirlo; lo ya cargado no se repite.
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, instantanea, Guardar(instantanea, UrlFiltros));
        CargaCatalogo.Cargar(_bd, instantanea, Guardar(instantanea, UrlCatalogo));
        CargaMatriz.Cargar(_bd, instantanea, 147, Guardar(instantanea, UrlBusqueda(147)));
        Guardar(instantanea, UrlBusqueda(143));

        var progreso = new ProgresoRegistrado();
        await IngestarCon(progreso);

        Assert.Empty(_atlas.Pedidos.Intersect([UrlFiltros, UrlCatalogo, UrlBusqueda(147), UrlBusqueda(143)]));
        Assert.Equal(ValoresDeFiltros.Length - 2, _atlas.Pedidos.Count);
        Assert.Equal(4, progreso.Informes[0].Descargados);
        Assert.Equal([4, 5, 11, 155, 159, 563, 655, 663, 9101, 9102], CargaMatriz.EspecimenesConValor(_bd, 147));
        Assert.Equal([151, 183], CargaMatriz.EspecimenesConValor(_bd, 143));
        Assert.True(Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.EstaCompleta);
    }

    [Fact]
    public async Task Al_reanudar_con_filters_guardado_sin_cargar_informa_el_total_sin_pedirlo()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        Guardar(instantanea, UrlFiltros);

        var progreso = new ProgresoRegistrado();
        var total = 2 + ValoresDeFiltros.Length;
        await IngestarCon(progreso);

        Assert.DoesNotContain(UrlFiltros, _atlas.Pedidos);
        Assert.Equal(UrlCatalogo, _atlas.Pedidos[0]);
        Assert.Equal(1, progreso.Informes[0].Descargados);
        Assert.Contains(new ProgresoIngesta(1, total), progreso.Informes);
        Assert.Equal(new ProgresoIngesta(total, total), progreso.Informes[^1]);
        Assert.Equal(9, CargaFiltros.Leer(_bd).Count);
    }

    [Fact]
    public async Task Al_reanudar_con_todo_descargado_completa_la_instantanea_sin_pedir_nada()
    {
        // Un corte justo antes de completar la instantánea.
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, instantanea, Guardar(instantanea, UrlFiltros));
        CargaCatalogo.Cargar(_bd, instantanea, Guardar(instantanea, UrlCatalogo));
        foreach (var valor in ValoresDeFiltros)
        {
            CargaMatriz.Cargar(_bd, instantanea, valor, Guardar(instantanea, UrlBusqueda(valor)));
        }

        var progreso = new ProgresoRegistrado();
        var total = 2 + ValoresDeFiltros.Length;
        var completa = await IngestarCon(progreso);

        Assert.Empty(_atlas.Pedidos);
        Assert.True(completa.EstaCompleta);
        Assert.Equal(new ProgresoIngesta(total, total), progreso.Informes[0]);
    }

    [Fact]
    public async Task Al_reanudar_un_recurso_guardado_que_no_coincide_con_su_hash_interrumpe_la_ingesta()
    {
        // No se carga en silencio un archivo alterado o dañado en la carpeta de datos.
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        Guardar(instantanea, UrlFiltros);
        File.WriteAllBytes(instantanea.Recursos()[0].RutaArchivo, "{}"u8.ToArray());

        var error = await Assert.ThrowsAsync<IngestaInterrumpidaException>(Ingestar);

        Assert.Contains(UrlFiltros, error.Message);
        Assert.Empty(_atlas.Pedidos);
        Assert.Empty(CargaFiltros.Leer(_bd));
        Assert.False(Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.EstaCompleta);
    }

    [Fact]
    public async Task Al_reanudar_un_recurso_guardado_cuyo_archivo_falta_interrumpe_la_ingesta()
    {
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        Guardar(instantanea, UrlFiltros);
        File.Delete(instantanea.Recursos()[0].RutaArchivo);

        var error = await Assert.ThrowsAsync<IngestaInterrumpidaException>(Ingestar);

        Assert.Contains(UrlFiltros, error.Message);
        Assert.Empty(_atlas.Pedidos);
        Assert.False(Instantanea.Abrir(_bd, _carpeta, TimeProvider.System)!.EstaCompleta);
    }

    private Task<Instantanea> Ingestar() => IngestarCon(null);

    private async Task<Instantanea> IngestarCon(IProgress<ProgresoIngesta>? progreso)
    {
        using var cliente = new ClienteAtlas(_atlas, new RelojQueNoEspera());
        return await IngestaAtlas.EjecutarAsync(_bd, _carpeta, cliente, TimeProvider.System, progreso);
    }

    /// <summary>Guarda en la instantánea, sin pedirlo al Atlas, lo que el Atlas falso serviría para la URL.</summary>
    private byte[] Guardar(Instantanea instantanea, string url)
    {
        var contenido = _atlas.Servido(url);
        instantanea.GuardarRecurso(new RecursoAtlas(new Uri(url), contenido));
        return contenido;
    }

    private static string UrlBusqueda(int idValor) => $"{Api}process-search?items={idValor}";

    private static byte[] Fixture(string nombre) => File.ReadAllBytes(Path.Combine(Fixtures, nombre));

    /// <summary>Sitio del Atlas sin red: sirve los recursos cargados y registra cada pedido.</summary>
    private sealed class AtlasFalso : HttpMessageHandler
    {
        private static readonly byte[] BusquedaVacia = "[]"u8.ToArray();

        public Dictionary<string, byte[]> Recursos { get; } = [];

        /// <summary>URLs a las que el sitio responde 500.</summary>
        public HashSet<string> Errores { get; } = [];

        public List<string> Pedidos { get; } = [];

        public byte[] Servido(string url) =>
            Recursos.TryGetValue(url, out var bytes) ? bytes : BusquedaVacia;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Pedidos.Add(url);

            if (Errores.Contains(url))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }

            if (!Recursos.ContainsKey(url) && !url.StartsWith(Api + "process-search?", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Servido(url)),
            });
        }
    }

    /// <summary>Registra cada informe en el momento, sin pasar por un contexto de sincronización.</summary>
    private sealed class ProgresoRegistrado : IProgress<ProgresoIngesta>
    {
        public List<ProgresoIngesta> Informes { get; } = [];

        public void Report(ProgresoIngesta value) => Informes.Add(value);
    }

    /// <summary>Reloj en el que las pausas entre pedidos pasan al instante.</summary>
    private sealed class RelojQueNoEspera : IReloj
    {
        public TimeSpan Ahora { get; private set; }

        public Task EsperarAsync(TimeSpan duracion, CancellationToken cancelacion)
        {
            Ahora += duracion;
            return Task.CompletedTask;
        }
    }
}
