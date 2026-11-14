using System.Diagnostics;

namespace KbRestaurador.Core.Ingesta;

/// <summary>Mide el tiempo entre pedidos y espera. Se reemplaza en los tests para no esperar de verdad.</summary>
internal interface IReloj
{
    /// <summary>Tiempo transcurrido desde un origen fijo; solo sirve para restar.</summary>
    TimeSpan Ahora { get; }

    Task EsperarAsync(TimeSpan duracion, CancellationToken cancelacion);
}

internal sealed class RelojDelSistema : IReloj
{
    private readonly Stopwatch _cronometro = Stopwatch.StartNew();

    public TimeSpan Ahora => _cronometro.Elapsed;

    public Task EsperarAsync(TimeSpan duracion, CancellationToken cancelacion) =>
        Task.Delay(duracion, cancelacion);
}
