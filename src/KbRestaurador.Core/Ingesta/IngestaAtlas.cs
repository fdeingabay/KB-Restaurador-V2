using System.Security.Cryptography;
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
/// recursos ya guardados quedan en la carpeta de datos y la próxima ejecución reanuda desde ahí (RF-06):
/// un recurso ya guardado no se vuelve a pedir, se lee de la carpeta (verificando su hash) y se carga si
/// sus datos no quedaron registrados.
/// </remarks>
public static class IngestaAtlas
{
    /// <summary>
    /// Inicia la instantánea, o reanuda la que quedó en curso, y corre la ingesta hasta completarla.
    /// Falla con <see cref="InvalidOperationException"/>, sin hacer ningún pedido, si la base ya tiene
    /// una instantánea completa.
    /// </summary>
    /// <param name="progreso">
    /// Recibe los descargados y el total (RF-07): al empezar (en una reanudación, con lo ya descargado),
    /// después de cada pedido y cuando se conoce el total.
    /// </param>
    public static async Task<Instantanea> EjecutarAsync(
        BaseDeDatos bd, CarpetaDatos carpeta, ClienteAtlas cliente, TimeProvider tiempo,
        IProgress<ProgresoIngesta>? progreso = null, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(carpeta);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(tiempo);

        var instantanea = Instantanea.Abrir(bd, carpeta, tiempo);
        if (instantanea is { EstaCompleta: true })
        {
            throw new InvalidOperationException(
                "La base ya tiene una instantánea completa: cada base tiene una sola y no se vuelve a ingestar.");
        }

        instantanea ??= Instantanea.Iniciar(bd, carpeta, tiempo);
        var ingesta = new Ejecucion(cliente, instantanea, progreso, cancelacion);

        // En una reanudación con las facetas ya registradas, el total se conoce desde el primer informe.
        if (CargaFiltros.Leer(bd).Count > 0)
        {
            ingesta.Total = Total(bd);
        }

        ingesta.Informar();

        var filtros = await ingesta.Obtener(PedidoAtlas.Filtros);
        if (CargaFiltros.Leer(bd).Count == 0)
        {
            CargaFiltros.Cargar(bd, instantanea, filtros);
        }

        // Los valores salen de lo registrado, Unknown incluido (RF-33).
        var valores = CargaFiltros.Leer(bd).SelectMany(faceta => faceta.Valores).ToList();
        ingesta.Total = Total(bd);
        ingesta.Informar();

        var catalogo = await ingesta.Obtener(PedidoAtlas.Catalogo);
        if (CargaCatalogo.Leer(bd).Count == 0)
        {
            CargaCatalogo.Cargar(bd, instantanea, catalogo);
        }

        ingesta.Informar();

        foreach (var valor in valores)
        {
            var busqueda = await ingesta.Obtener(PedidoAtlas.Busqueda(valor.Id));

            // Una búsqueda cargada deja filas; una vacía no deja ninguna, y volver a cargarla no registra nada.
            if (CargaMatriz.EspecimenesConValor(bd, valor.Id).Count == 0)
            {
                CargaMatriz.Cargar(bd, instantanea, valor.Id, busqueda);
            }

            ingesta.Informar();
        }

        instantanea.Completar();
        return instantanea;
    }

    /// <summary>Los recursos a descargar: <c>filters</c>, el catálogo y una búsqueda por valor registrado.</summary>
    private static int Total(BaseDeDatos bd) => 2 + CargaFiltros.Leer(bd).Sum(faceta => faceta.Valores.Count);

    /// <summary>Una corrida de la ingesta: lo ya guardado en la instantánea, lo descargado y el progreso.</summary>
    private sealed class Ejecucion(
        ClienteAtlas cliente, Instantanea instantanea,
        IProgress<ProgresoIngesta>? progreso, CancellationToken cancelacion)
    {
        private readonly Dictionary<string, RecursoGuardado> _guardados =
            instantanea.Recursos().ToDictionary(r => r.Url.AbsoluteUri, StringComparer.Ordinal);

        private ProgresoIngesta? _ultimo;

        public int? Total { get; set; }

        /// <summary>
        /// Los bytes del recurso: de la carpeta de datos si ya está en la instantánea (sin pedirlo), o
        /// del Atlas, guardándolo antes de devolverlo.
        /// </summary>
        public async Task<byte[]> Obtener(PedidoAtlas pedido)
        {
            var url = new Uri(ClienteAtlas.Sitio, pedido.Ruta).AbsoluteUri;
            if (_guardados.TryGetValue(url, out var guardado))
            {
                return Leer(guardado);
            }

            var recurso = await cliente.ObtenerAsync(pedido, cancelacion);
            _guardados[recurso.Url.AbsoluteUri] = instantanea.GuardarRecurso(recurso);
            return recurso.Contenido;
        }

        /// <summary>Informa el progreso si cambió desde el último informe.</summary>
        public void Informar()
        {
            var actual = new ProgresoIngesta(_guardados.Count, Total);
            if (actual != _ultimo)
            {
                _ultimo = actual;
                progreso?.Report(actual);
            }
        }

        /// <summary>
        /// Lee un recurso guardado y verifica que sus bytes sean los registrados: un archivo alterado,
        /// dañado o faltante interrumpe la ingesta en vez de cargarse (RF-34).
        /// </summary>
        private static byte[] Leer(RecursoGuardado guardado)
        {
            byte[] contenido;
            try
            {
                contenido = File.ReadAllBytes(guardado.RutaArchivo);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IngestaInterrumpidaException(
                    $"No se pudo leer el archivo guardado del recurso {guardado.Url.AbsoluteUri} ({guardado.RutaArchivo}).", ex);
            }

            if (Convert.ToHexStringLower(SHA256.HashData(contenido)) != guardado.Sha256)
            {
                throw new IngestaInterrumpidaException(
                    $"El archivo guardado del recurso {guardado.Url.AbsoluteUri} ({guardado.RutaArchivo}) " +
                    "no coincide con el hash registrado.");
            }

            return contenido;
        }
    }
}
