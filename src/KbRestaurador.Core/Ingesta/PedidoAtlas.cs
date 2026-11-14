using System.Globalization;

namespace KbRestaurador.Core.Ingesta;

/// <summary>
/// Un pedido al Graphics Atlas. Solo se pueden armar pedidos a las tres rutas de D-01, así que la
/// ingesta no puede pedir otra cosa (RNF-06, AC-48).
/// </summary>
public sealed record PedidoAtlas
{
    private PedidoAtlas(string ruta)
    {
        Ruta = ruta;
    }

    /// <summary>Ruta relativa al sitio del Atlas, con su consulta si la tiene.</summary>
    public string Ruta { get; }

    /// <summary>El catálogo de procesos (RF-01).</summary>
    public static PedidoAtlas Catalogo { get; } = new("identification/");

    /// <summary>La matriz completa de vectores de característica (RF-03).</summary>
    public static PedidoAtlas Matriz { get; } = new("json_process_keyword_list/");

    /// <summary>El grupo y los especímenes de un proceso del catálogo (RF-02).</summary>
    public static PedidoAtlas Proceso(int processId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(processId);
        return new($"change_process_idpage/?process_id={processId.ToString(CultureInfo.InvariantCulture)}");
    }
}
