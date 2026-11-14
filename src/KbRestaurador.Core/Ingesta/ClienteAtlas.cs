namespace KbRestaurador.Core.Ingesta;

/// <summary>Un recurso descargado del Atlas: la URL pedida y los bytes tal como llegaron.</summary>
public sealed record RecursoAtlas(Uri Url, byte[] Contenido);

/// <summary>
/// Cliente HTTP del Graphics Atlas. Solo pide las rutas de <see cref="PedidoAtlas"/> en
/// <see cref="Sitio"/> (RNF-06, AC-48), de a un pedido por vez y con al menos
/// <see cref="PausaMinima"/> entre el fin de un pedido y el comienzo del siguiente (RNF-09, AC-50).
/// </summary>
public sealed class ClienteAtlas : IDisposable
{
    /// <summary>El sitio del Atlas (D-01). Responde solo por HTTP.</summary>
    public static readonly Uri Sitio = new("http://graphicsatlas.org/");

    /// <summary>Tiempo mínimo entre dos pedidos (RNF-09).</summary>
    public static readonly TimeSpan PausaMinima = TimeSpan.FromSeconds(1);

    private readonly HttpClient _http;
    private readonly IReloj _reloj;
    private readonly SemaphoreSlim _deAUno = new(1, 1);
    private TimeSpan? _finDelUltimo;

    public ClienteAtlas()
        : this(CrearHandler(), new RelojDelSistema())
    {
    }

    internal ClienteAtlas(HttpMessageHandler handler, IReloj reloj)
    {
        _http = new HttpClient(handler);
        _reloj = reloj;
    }

    /// <summary>
    /// Sin seguir redirecciones: una redirección llevaría el pedido a otra ruta o a otro sitio
    /// (AC-48). Una respuesta 3xx se informa como error.
    /// </summary>
    internal static SocketsHttpHandler CrearHandler() => new() { AllowAutoRedirect = false };

    /// <summary>
    /// Descarga el recurso del pedido. Si se llama desde varias tareas a la vez, los pedidos se
    /// hacen igual de a uno. Falla con <see cref="HttpRequestException"/> si el Atlas no responde
    /// con éxito (2xx).
    /// </summary>
    public async Task<RecursoAtlas> ObtenerAsync(PedidoAtlas pedido, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);

        await _deAUno.WaitAsync(cancelacion);
        try
        {
            await EsperarPausaAsync(cancelacion);

            var url = new Uri(Sitio, pedido.Ruta);
            try
            {
                using var respuesta = await _http.GetAsync(url, cancelacion);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw new HttpRequestException(
                        $"El Atlas respondió {(int)respuesta.StatusCode} ({respuesta.ReasonPhrase}) al pedir {url}.",
                        inner: null,
                        respuesta.StatusCode);
                }

                var contenido = await respuesta.Content.ReadAsByteArrayAsync(cancelacion);
                return new RecursoAtlas(url, contenido);
            }
            finally
            {
                // También después de un error: el pedido igual llegó (o pudo llegar) al sitio.
                _finDelUltimo = _reloj.Ahora;
            }
        }
        finally
        {
            _deAUno.Release();
        }
    }

    private async Task EsperarPausaAsync(CancellationToken cancelacion)
    {
        if (_finDelUltimo is not { } fin)
        {
            return;
        }

        // En bucle porque un temporizador puede despertar apenas antes de lo pedido.
        for (var falta = fin + PausaMinima - _reloj.Ahora; falta > TimeSpan.Zero; falta = fin + PausaMinima - _reloj.Ahora)
        {
            await _reloj.EsperarAsync(falta, cancelacion);
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _deAUno.Dispose();
    }
}
