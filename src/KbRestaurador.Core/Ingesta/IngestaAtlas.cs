using KbRestaurador.Core.Datos;

namespace KbRestaurador.Core.Ingesta;

/// <summary>
/// La ingesta completa, disparada con una sola acción (AC-04): <c>filters</c>, después el catálogo y
/// después una búsqueda por cada valor registrado (RF-01 a RF-03). Cada recurso se guarda en la
/// instantánea (RF-04) antes de cargarlo, y la instantánea se completa recién al final.
/// </summary>
/// <remarks>
/// Si algo no cierra (<see cref="IngestaInterrumpidaException"/>) o el Atlas responde con error, la
/// ingesta se corta ahí, sin más pedidos, y la instantánea queda en curso, nunca completa (RF-34). Los
/// recursos ya guardados quedan en la carpeta de datos. Cada valor se busca una sola vez: los ids de
/// <c>filters</c> no se repiten (<see cref="CargaFiltros"/>) y la instantánea no admite dos veces la
/// misma URL. Reanudar una ingesta cortada es RF-06 (tanda 3).
/// </remarks>
public static class IngestaAtlas
{
    /// <summary>
    /// Inicia la instantánea y corre la ingesta completa. Falla con
    /// <see cref="InvalidOperationException"/>, sin hacer ningún pedido, si la base ya tiene una
    /// instantánea.
    /// </summary>
    public static async Task<Instantanea> EjecutarAsync(
        BaseDeDatos bd, CarpetaDatos carpeta, ClienteAtlas cliente, TimeProvider tiempo,
        CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(carpeta);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(tiempo);

        var instantanea = Instantanea.Iniciar(bd, carpeta, tiempo);

        var filtros = await Descargar(cliente, instantanea, PedidoAtlas.Filtros, cancelacion);
        CargaFiltros.Cargar(bd, instantanea, filtros);

        var catalogo = await Descargar(cliente, instantanea, PedidoAtlas.Catalogo, cancelacion);
        CargaCatalogo.Cargar(bd, instantanea, catalogo);

        // Los valores salen de lo registrado, Unknown incluido (RF-33).
        foreach (var valor in CargaFiltros.Leer(bd).SelectMany(faceta => faceta.Valores))
        {
            var busqueda = await Descargar(cliente, instantanea, PedidoAtlas.Busqueda(valor.Id), cancelacion);
            CargaMatriz.Cargar(bd, instantanea, valor.Id, busqueda);
        }

        instantanea.Completar();
        return instantanea;
    }

    private static async Task<byte[]> Descargar(
        ClienteAtlas cliente, Instantanea instantanea, PedidoAtlas pedido, CancellationToken cancelacion)
    {
        var recurso = await cliente.ObtenerAsync(pedido, cancelacion);
        instantanea.GuardarRecurso(recurso);
        return recurso.Contenido;
    }
}
