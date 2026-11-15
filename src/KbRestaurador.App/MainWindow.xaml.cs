using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using KbRestaurador.Core.Atribucion;
using Cobertura = KbRestaurador.Core.Curaduria.Cobertura;
using UltimaFicha = KbRestaurador.Core.Curaduria.UltimaFicha;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.App;

/// <summary>
/// Pantalla principal: la lista de procesos con su cobertura (RF-20), el botón de ingesta y la
/// atribución a IPI (RF-32).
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
            ListaProcesos.ItemsSource = null;
            TextoEstado.Text = "Todavía no hay datos del Atlas. La descarga se hace una sola vez y necesita conexión.";
            return;
        }

        BotonIngesta.IsEnabled = false;
        if (!instantanea.EstaCompleta)
        {
            ListaProcesos.ItemsSource = null;
            TextoEstado.Text =
                $"La descarga iniciada el {Fecha(instantanea.IniciadaEn)} quedó incompleta. " +
                $"Para rehacerla, cerrar la aplicación y borrar la carpeta {_carpeta.Ruta}.";
            return;
        }

        var cobertura = Cobertura.Leer(_bd).ToDictionary(c => c.IdProceso);
        var procesos = CargaCatalogo.Leer(_bd).Select(p => new FilaProceso(p, cobertura[p.Id])).ToList();
        ListaProcesos.ItemsSource = procesos;
        BotonControl.IsEnabled = true;
        TextoEstado.Text =
            $"Datos del Atlas descargados el {Fecha(instantanea.CompletadaEn!.Value)}: {procesos.Count} procesos. " +
            "Doble clic (o Enter) en un proceso para abrir su ficha.";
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

        string? error = null;
        try
        {
            using var cliente = new ClienteAtlas();
            await IngestaAtlas.EjecutarAsync(_bd, _carpeta, cliente, TimeProvider.System, _cierre.Token);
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

    private static string Fecha(DateTimeOffset fecha) =>
        fecha.ToLocalTime().ToString("g", Cultura);
}
