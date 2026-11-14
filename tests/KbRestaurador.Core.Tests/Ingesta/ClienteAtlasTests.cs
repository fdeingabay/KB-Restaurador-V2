using System.Diagnostics;
using System.Net;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Ingesta;

public sealed class ClienteAtlasTests
{
    private static readonly TimeSpan UnSegundo = TimeSpan.FromSeconds(1);

    private readonly RelojFalso _reloj = new();

    [Fact]
    public async Task Los_pedidos_van_solo_a_los_tres_recursos_de_la_api_del_atlas()
    {
        // AC-48: sin barra final, porque con barra el sitio responde 302.
        var handler = new HandlerFalso(_reloj);
        using var cliente = new ClienteAtlas(handler, _reloj);

        await cliente.ObtenerAsync(PedidoAtlas.Filtros);
        await cliente.ObtenerAsync(PedidoAtlas.Catalogo);
        await cliente.ObtenerAsync(PedidoAtlas.Busqueda(12));

        Assert.Equal(
            [
                "https://www.rit.edu/ipi/graphicsatlas/api/images/filters",
                "https://www.rit.edu/ipi/graphicsatlas/api/images/sections/with-relations",
                "https://www.rit.edu/ipi/graphicsatlas/api/images/process-search?items=12",
            ],
            handler.Pedidos.Select(p => p.Url.AbsoluteUri));
        Assert.All(handler.Pedidos, p => Assert.Equal(HttpMethod.Get, p.Metodo));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Un_valor_sin_id_valido_no_arma_pedido(int idValor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PedidoAtlas.Busqueda(idValor));
    }

    [Fact]
    public async Task Devuelve_la_url_y_los_bytes_tal_como_llegaron()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, (byte)'[', 0x00, 0xFF, (byte)']'];
        var handler = new HandlerFalso(_reloj, _ => Respuesta(HttpStatusCode.OK, bytes));
        using var cliente = new ClienteAtlas(handler, _reloj);

        var recurso = await cliente.ObtenerAsync(PedidoAtlas.Filtros);

        Assert.Equal(new Uri("https://www.rit.edu/ipi/graphicsatlas/api/images/filters"), recurso.Url);
        Assert.Equal(bytes, recurso.Contenido);
    }

    [Fact]
    public async Task El_primer_pedido_sale_sin_esperar()
    {
        using var cliente = new ClienteAtlas(new HandlerFalso(_reloj), _reloj);

        await cliente.ObtenerAsync(PedidoAtlas.Catalogo);

        Assert.Empty(_reloj.Esperas);
    }

    [Fact]
    public async Task Entre_pedidos_seguidos_pasa_al_menos_un_segundo()
    {
        // AC-50
        var handler = new HandlerFalso(_reloj) { Latencia = TimeSpan.FromMilliseconds(300) };
        using var cliente = new ClienteAtlas(handler, _reloj);

        await cliente.ObtenerAsync(PedidoAtlas.Filtros);
        await cliente.ObtenerAsync(PedidoAtlas.Catalogo);
        await cliente.ObtenerAsync(PedidoAtlas.Busqueda(1));
        await cliente.ObtenerAsync(PedidoAtlas.Busqueda(2));

        Assert.Equal(4, handler.Pedidos.Count);
        AssertSeparadosAlMenosUnSegundo(handler.Pedidos);
    }

    [Fact]
    public async Task Si_ya_paso_un_segundo_no_espera_de_mas()
    {
        using var cliente = new ClienteAtlas(new HandlerFalso(_reloj), _reloj);

        await cliente.ObtenerAsync(PedidoAtlas.Catalogo);
        _reloj.Avanzar(TimeSpan.FromSeconds(3));
        await cliente.ObtenerAsync(PedidoAtlas.Filtros);

        Assert.Empty(_reloj.Esperas);
    }

    [Fact]
    public async Task Espera_solo_lo_que_falta_para_el_segundo()
    {
        using var cliente = new ClienteAtlas(new HandlerFalso(_reloj), _reloj);

        await cliente.ObtenerAsync(PedidoAtlas.Catalogo);
        _reloj.Avanzar(TimeSpan.FromMilliseconds(400));
        await cliente.ObtenerAsync(PedidoAtlas.Filtros);

        Assert.Equal([TimeSpan.FromMilliseconds(600)], _reloj.Esperas);
    }

    [Fact]
    public async Task Pedidos_lanzados_a_la_vez_se_hacen_de_a_uno_y_espaciados()
    {
        // AC-50: nunca dos pedidos simultáneos, aunque la ingesta los lance en paralelo.
        var handler = new HandlerFalso(_reloj) { DemoraReal = TimeSpan.FromMilliseconds(20) };
        using var cliente = new ClienteAtlas(handler, _reloj);

        await Task.WhenAll(Enumerable.Range(1, 5)
            .Select(id => Task.Run(() => cliente.ObtenerAsync(PedidoAtlas.Busqueda(id)))));

        Assert.Equal(5, handler.Pedidos.Count);
        Assert.Equal(1, handler.MaximoEnCurso);
        AssertSeparadosAlMenosUnSegundo(handler.Pedidos);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.MovedPermanently)]
    public async Task Una_respuesta_sin_exito_falla_sin_seguir_a_otra_url(HttpStatusCode estado)
    {
        var handler = new HandlerFalso(_reloj, _ =>
        {
            var respuesta = Respuesta(estado, []);
            respuesta.Headers.Location = new Uri("http://otro-sitio.example/imagen.jpg");
            return respuesta;
        });
        using var cliente = new ClienteAtlas(handler, _reloj);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => cliente.ObtenerAsync(PedidoAtlas.Catalogo));

        Assert.Equal(estado, error.StatusCode);
        Assert.Contains("https://www.rit.edu/ipi/graphicsatlas/api/images/sections/with-relations", error.Message);
        Assert.Single(handler.Pedidos);
    }

    [Fact]
    public void El_cliente_real_no_sigue_redirecciones()
    {
        // AC-48: una redirección podría llevar a otra ruta o a otro sitio.
        using var handler = ClienteAtlas.CrearHandler();

        Assert.False(handler.AllowAutoRedirect);
    }

    [Fact]
    public async Task Despues_de_un_error_tambien_espera_un_segundo()
    {
        var primero = true;
        var handler = new HandlerFalso(_reloj, _ =>
        {
            var estado = primero ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK;
            primero = false;
            return Respuesta(estado, []);
        });
        using var cliente = new ClienteAtlas(handler, _reloj);

        await Assert.ThrowsAsync<HttpRequestException>(() => cliente.ObtenerAsync(PedidoAtlas.Catalogo));
        await cliente.ObtenerAsync(PedidoAtlas.Catalogo);

        AssertSeparadosAlMenosUnSegundo(handler.Pedidos);
    }

    [Fact]
    public async Task Con_el_reloj_del_sistema_la_pausa_es_real()
    {
        // Único test que espera de verdad: comprueba RelojDelSistema con un cronómetro aparte.
        var cronometro = Stopwatch.StartNew();
        var marcas = new List<(TimeSpan Inicio, TimeSpan Fin)>();
        var handler = new HandlerFalso(_reloj, _ =>
        {
            var instante = cronometro.Elapsed;
            marcas.Add((instante, instante));
            return Respuesta(HttpStatusCode.OK, []);
        });
        using var cliente = new ClienteAtlas(handler, new RelojDelSistema());

        await cliente.ObtenerAsync(PedidoAtlas.Catalogo);
        await cliente.ObtenerAsync(PedidoAtlas.Filtros);

        Assert.True(marcas[1].Inicio - marcas[0].Fin >= UnSegundo,
            $"Pasaron {(marcas[1].Inicio - marcas[0].Fin).TotalMilliseconds} ms entre pedidos.");
    }

    private static void AssertSeparadosAlMenosUnSegundo(IReadOnlyList<PedidoRegistrado> pedidos)
    {
        for (var i = 1; i < pedidos.Count; i++)
        {
            var pausa = pedidos[i].Inicio - pedidos[i - 1].Fin;
            Assert.True(pausa >= UnSegundo, $"Entre el pedido {i} y el {i + 1} pasaron {pausa.TotalMilliseconds} ms.");
        }
    }

    private static HttpResponseMessage Respuesta(HttpStatusCode estado, byte[] contenido) =>
        new(estado) { Content = new ByteArrayContent(contenido) };

    private sealed record PedidoRegistrado(HttpMethod Metodo, Uri Url, TimeSpan Inicio, TimeSpan Fin);

    /// <summary>Reloj que no espera: avanzar el tiempo es instantáneo.</summary>
    private sealed class RelojFalso : IReloj
    {
        private readonly object _candado = new();
        private TimeSpan _ahora = TimeSpan.FromHours(1);

        public List<TimeSpan> Esperas { get; } = [];

        public TimeSpan Ahora
        {
            get { lock (_candado) { return _ahora; } }
        }

        public void Avanzar(TimeSpan duracion)
        {
            lock (_candado) { _ahora += duracion; }
        }

        public Task EsperarAsync(TimeSpan duracion, CancellationToken cancelacion)
        {
            lock (_candado)
            {
                Esperas.Add(duracion);
                _ahora += duracion;
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Hace de sitio del Atlas sin red y registra cada pedido que recibe.</summary>
    private sealed class HandlerFalso(RelojFalso reloj, Func<HttpRequestMessage, HttpResponseMessage>? responder = null)
        : HttpMessageHandler
    {
        private readonly object _candado = new();
        private int _enCurso;

        /// <summary>Lo que tarda el sitio en responder, en el reloj falso.</summary>
        public TimeSpan Latencia { get; init; } = TimeSpan.FromMilliseconds(50);

        /// <summary>Demora real, para que pedidos simultáneos llegaran a superponerse si el cliente lo permitiera.</summary>
        public TimeSpan DemoraReal { get; init; } = TimeSpan.Zero;

        public List<PedidoRegistrado> Pedidos { get; } = [];

        public int MaximoEnCurso { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_candado)
            {
                _enCurso++;
                MaximoEnCurso = Math.Max(MaximoEnCurso, _enCurso);
            }

            try
            {
                var inicio = reloj.Ahora;
                if (DemoraReal > TimeSpan.Zero)
                {
                    await Task.Delay(DemoraReal, cancellationToken);
                }

                var respuesta = responder?.Invoke(request) ?? Respuesta(HttpStatusCode.OK, [(byte)'{', (byte)'}']);
                reloj.Avanzar(Latencia);

                lock (_candado)
                {
                    Pedidos.Add(new PedidoRegistrado(request.Method, request.RequestUri!, inicio, reloj.Ahora));
                }

                return respuesta;
            }
            finally
            {
                lock (_candado) { _enCurso--; }
            }
        }
    }
}
