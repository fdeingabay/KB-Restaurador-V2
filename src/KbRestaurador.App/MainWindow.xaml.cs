using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using KbRestaurador.Core.Atribucion;
using Acervo = KbRestaurador.Core.Curaduria.Acervo;
using Cobertura = KbRestaurador.Core.Curaduria.Cobertura;
using FiltroProcesos = KbRestaurador.Core.Curaduria.FiltroProcesos;
using UltimaFicha = KbRestaurador.Core.Curaduria.UltimaFicha;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.App;

/// <summary>
/// Pantalla principal: la lista de procesos con su cobertura (RF-20), la marca de acervo (RF-21), el
/// filtro de acervo y la búsqueda por nombre (RF-22, RF-23), el botón de ingesta y la atribución a IPI
/// (RF-32).
/// </summary>
public partial class MainWindow : Window
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    private readonly BaseDeDatos _bd;
    private readonly CarpetaDatos _carpeta;
    private readonly CancellationTokenSource _cierre = new();
    private VentanaFicha? _ficha;
    private VentanaControl? _control;

    public MainWindow(BaseDeDatos bd, CarpetaDatos carpeta)
    {
        _bd = bd;
        _carpeta = carpeta;
        InitializeComponent();

        TextoFuente.Text = FuenteAtlas.Fuente;
        TextoAviso.Text = FuenteAtlas.Aviso;
        TextoUrl.Text = FuenteAtlas.Url;

        Closing += (_, e) => e.Cancel = !CerrarFicha();
        Closed += (_, _) => _cierre.Cancel();
        MostrarEstado();
    }

    /// <summary>
    /// Abre la ficha del último proceso que el restaurador abrió, si hay (RF-24). Se llama con la
    /// pantalla principal ya visible, para que la ficha quede encima.
    /// </summary>
    public void AbrirUltimaFicha()
    {
        if (ListaProcesos.ItemsSource is not IReadOnlyList<FilaProceso> procesos
            || UltimaFicha.Leer(_bd) is not int id
            || procesos.FirstOrDefault(p => p.Id == id) is not { } proceso)
        {
            return;
        }

        ListaProcesos.SelectedItem = proceso;
        ListaProcesos.ScrollIntoView(proceso);
        AbrirFicha();
    }

    /// <summary>
    /// Muestra el estado de la instantánea. La lista de procesos se llena solo con una instantánea
    /// completa: una ingesta cortada deja datos parciales.
    /// </summary>
    private void MostrarEstado()
    {
        var instantanea = Instantanea.Abrir(_bd, _carpeta, TimeProvider.System);
        if (instantanea is null)
        {
            BotonIngesta.IsEnabled = true;
            MostrarProcesos(null);
            TextoEstado.Text = "Todavía no hay datos del Atlas. La descarga se hace una sola vez y necesita conexión.";
            return;
        }

        if (!instantanea.EstaCompleta)
        {
            // Una ingesta cortada se reanuda sin volver a pedir lo ya descargado (RF-06).
            BotonIngesta.Content = "Reanudar descarga del Atlas";
            BotonIngesta.IsEnabled = true;
            MostrarProcesos(null);
            TextoEstado.Text =
                $"La descarga iniciada el {Fecha(instantanea.IniciadaEn)} quedó incompleta " +
                $"({instantanea.Recursos().Count} recursos descargados). Se puede reanudar sin volver a bajar lo ya descargado.";
            return;
        }

        BotonIngesta.Content = "Descargar datos del Atlas";
        BotonIngesta.IsEnabled = false;
        var cobertura = Cobertura.Leer(_bd).ToDictionary(c => c.IdProceso);
        var acervo = Acervo.Leer(_bd);
        var procesos = CargaCatalogo.Leer(_bd)
            .Select(p => new FilaProceso(p, cobertura[p.Id], acervo.Contains(p.Id)))
            .ToList();
        MostrarProcesos(procesos);
        BotonControl.IsEnabled = true;
        TextoEstado.Text =
            $"Datos del Atlas descargados el {Fecha(instantanea.CompletadaEn!.Value)}: {procesos.Count} procesos. " +
            "Doble clic (o Enter) en un proceso para abrir su ficha.";
    }

    /// <summary>
    /// Llena la lista con los procesos, o la vacía con <c>null</c>. La búsqueda y el filtro de acervo
    /// solo se habilitan con procesos.
    /// </summary>
    private void MostrarProcesos(IReadOnlyList<FilaProceso>? procesos)
    {
        ListaProcesos.ItemsSource = procesos;
        TextoBusqueda.IsEnabled = procesos is not null;
        CasillaSoloAcervo.IsEnabled = procesos is not null;
        AplicarFiltro();
    }

    /// <summary>
    /// Muestra solo los procesos que pasan la búsqueda y el filtro de acervo (RF-22, RF-23). Se vuelve a
    /// aplicar tras cada cambio en el filtro y en el acervo, así un proceso desmarcado con el filtro activo
    /// deja de figurar (AC-29).
    /// </summary>
    private void AplicarFiltro()
    {
        if (ListaProcesos.ItemsSource is not IReadOnlyList<FilaProceso> procesos)
        {
            TextoCantidad.Text = "";
            return;
        }

        var filtro = new FiltroProcesos(CasillaSoloAcervo.IsChecked == true, TextoBusqueda.Text);
        var acervo = procesos.Where(p => p.EnAcervo).Select(p => p.Id).ToHashSet();
        var vista = CollectionViewSource.GetDefaultView(procesos);
        vista.Filter = o => o is FilaProceso fila && filtro.Incluye(fila.Proceso, acervo);

        var visibles = procesos.Count(p => filtro.Incluye(p.Proceso, acervo));
        TextoCantidad.Text = $"Se muestran {visibles} de {procesos.Count} procesos.";
    }

    private void Filtro_Cambio(object sender, RoutedEventArgs e) => AplicarFiltro();

    /// <summary>Guarda la marca de acervo que el restaurador acaba de cambiar (RF-21).</summary>
    private void CasillaAcervo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: FilaProceso fila })
        {
            return;
        }

        try
        {
            if (fila.EnAcervo)
            {
                Acervo.Marcar(_bd, fila.Id);
            }
            else
            {
                Acervo.Desmarcar(_bd, fila.Id);
            }
        }
        catch (Exception ex)
        {
            fila.EnAcervo = !fila.EnAcervo;
            MessageBox.Show(this, $"No se pudo guardar la marca de acervo.\n\n{ex.Message}", "KB Restaurador",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }

        AplicarFiltro();
    }

    /// <summary>Vuelve a leer la cobertura de todos los procesos, sin perder la selección (AC-23).</summary>
    private void ActualizarCobertura()
    {
        if (ListaProcesos.ItemsSource is not IReadOnlyList<FilaProceso> procesos)
        {
            return;
        }

        var cobertura = Cobertura.Leer(_bd).ToDictionary(c => c.IdProceso);
        foreach (var fila in procesos)
        {
            fila.Actualizar(cobertura[fila.Id]);
        }
    }

    private void ListaProcesos_MouseDoubleClick(object sender, MouseButtonEventArgs e) => AbrirFicha();

    private void ListaProcesos_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AbrirFicha();
            e.Handled = true;
        }
    }

    /// <summary>Abre la ficha del proceso elegido. Hay una sola ficha abierta a la vez.</summary>
    private void AbrirFicha()
    {
        if (ListaProcesos.SelectedItem is not FilaProceso proceso)
        {
            return;
        }

        if (_ficha is not null && _ficha.IdProceso == proceso.Id)
        {
            _ficha.Activate();
            return;
        }

        if (!CerrarFicha())
        {
            return;
        }

        try
        {
            var ficha = new VentanaFicha(_bd, proceso.Id) { Owner = this };
            // Se registra al abrir, no al cerrar la aplicación, para que un corte no la pierda (AC-31).
            UltimaFicha.Registrar(_bd, proceso.Id);
            _ficha = ficha;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No se pudo abrir la ficha.\n\n{ex.Message}", "KB Restaurador",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _ficha.AfirmacionesCambiadas += (_, _) => ActualizarCobertura();
        _ficha.Closed += (sender, _) =>
        {
            if (ReferenceEquals(sender, _ficha))
            {
                _ficha = null;
            }
        };
        _ficha.Show();
    }

    /// <summary>Cierra la ficha abierta, si hay. Devuelve <c>false</c> si el restaurador decidió no cerrarla.</summary>
    private bool CerrarFicha()
    {
        _ficha?.Close();
        return _ficha is null;
    }

    /// <summary>Abre el conjunto de control. Hay una sola ventana del conjunto abierta a la vez.</summary>
    private void BotonControl_Click(object sender, RoutedEventArgs e)
    {
        if (_control is not null)
        {
            _control.Activate();
            return;
        }

        try
        {
            _control = new VentanaControl(_bd) { Owner = this };
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No se pudo abrir el conjunto de control.\n\n{ex.Message}", "KB Restaurador",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _control.Closed += (_, _) => _control = null;
        _control.Show();
    }

    private async void BotonIngesta_Click(object sender, RoutedEventArgs e)
    {
        BotonIngesta.IsEnabled = false;
        TextoEstado.Text = "Descargando los datos del Atlas, de a un pedido por segundo…";

        // Progress<T> se crea en el hilo de la interfaz y le devuelve cada aviso a ese hilo (RF-07).
        var progreso = new Progress<ProgresoIngesta>(MostrarProgreso);

        string? error = null;
        try
        {
            using var cliente = new ClienteAtlas();
            await IngestaAtlas.EjecutarAsync(_bd, _carpeta, cliente, TimeProvider.System, progreso, _cierre.Token);
        }
        catch (OperationCanceledException) when (_cierre.IsCancellationRequested)
        {
            return;
        }
        catch (IngestaInterrumpidaException ex)
        {
            error = $"La descarga se interrumpió porque un dato del Atlas no cierra:\n\n{ex.Message}";
        }
        catch (HttpRequestException ex)
        {
            error = $"La descarga se interrumpió porque el Atlas no respondió como se esperaba:\n\n{ex.Message}";
        }
        catch (Exception ex)
        {
            error = $"La descarga se interrumpió por un error inesperado:\n\n{ex.Message}";
        }

        MostrarEstado();
        if (error is not null)
        {
            MessageBox.Show(this, error, "KB Restaurador", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Muestra los recursos descargados y, una vez conocidas las facetas, el total a descargar (RF-07,
    /// AC-06, AC-07).
    /// </summary>
    private void MostrarProgreso(ProgresoIngesta progreso)
    {
        TextoEstado.Text = progreso.Total is int total
            ? $"Descargando los datos del Atlas, de a un pedido por segundo: {progreso.Descargados} de {total} recursos."
            : $"Descargando los datos del Atlas, de a un pedido por segundo: {progreso.Descargados} recursos (el total se conoce con las facetas).";
    }

    private static string Fecha(DateTimeOffset fecha) =>
        fecha.ToLocalTime().ToString("g", Cultura);
}
