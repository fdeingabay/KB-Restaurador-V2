using System.Net;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Ingesta;

/// <summary>
/// Los recursos reales de la descarga del 2026-11-15 (D-07), en <c>Fixtures/Reales</c>, y una ingesta
/// completa contra ellos sin red: un Atlas falso sirve cada archivo en su URL. <c>manifiesto.tsv</c> lleva
/// la URL, el archivo, el SHA256, el tamaño y la fecha de cada recurso tal como los registró la instantánea.
/// </summary>
internal static class AtlasReal
{
    public static readonly string Carpeta = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reales");

    public sealed record RecursoDelManifiesto(string Url, string Archivo, string Sha256, int Tamano);

    public static List<RecursoDelManifiesto> Manifiesto() =>
        File.ReadAllLines(Path.Combine(Carpeta, "manifiesto.tsv"))
            .Skip(1)
            .Where(l => l.Length > 0)
            .Select(l => l.Split('\t'))
            .Select(c => new RecursoDelManifiesto(c[0], c[1], c[2], int.Parse(c[3])))
            .ToList();

    /// <summary>Ingesta completa de los recursos reales. Devuelve la instantánea y las URL pedidas.</summary>
    public static async Task<(Instantanea Instantanea, List<string> Pedidos)> Ingestar(BaseDeDatos bd, CarpetaDatos carpeta)
    {
        var atlas = new AtlasDeFixtures(Manifiesto().ToDictionary(
            r => r.Url,
            r => File.ReadAllBytes(Path.Combine(Carpeta, r.Archivo))));
        using var cliente = new ClienteAtlas(atlas, new RelojQueNoEspera());
        var instantanea = await IngestaAtlas.EjecutarAsync(bd, carpeta, cliente, TimeProvider.System);
        return (instantanea, atlas.Pedidos);
    }

    /// <summary>Sirve cada recurso del manifiesto en su URL; cualquier otra URL responde 404.</summary>
    private sealed class AtlasDeFixtures(Dictionary<string, byte[]> recursos) : HttpMessageHandler
    {
        public List<string> Pedidos { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Pedidos.Add(url);

            return Task.FromResult(recursos.TryGetValue(url, out var bytes)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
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
