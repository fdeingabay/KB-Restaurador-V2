using System.Globalization;

namespace KbRestaurador.Core.Ingesta;

/// <summary>
/// Un pedido al Graphics Atlas. Solo se pueden armar pedidos a los tres recursos de D-01, así que
/// la ingesta no puede pedir otra cosa (RNF-06, AC-48). Las rutas van sin barra final: con barra,
/// el sitio responde 302.
/// </summary>
public sealed record PedidoAtlas
{
    private PedidoAtlas(string ruta)
    {
        Ruta = ruta;
    }

    /// <summary>Ruta relativa al sitio del Atlas, con su consulta si la tiene.</summary>
    public string Ruta { get; }

    /// <summary>Las facetas y sus valores (RF-01).</summary>
    public static PedidoAtlas Filtros { get; } = new("api/images/filters");

    /// <summary>El catálogo: procesos y sus especímenes (RF-02).</summary>
    public static PedidoAtlas Catalogo { get; } = new("api/images/sections/with-relations");

    /// <summary>Los especímenes que tienen un valor de faceta (RF-03).</summary>
    public static PedidoAtlas Busqueda(int idValor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(idValor);
        return new($"api/images/process-search?items={idValor.ToString(CultureInfo.InvariantCulture)}");
    }
}
