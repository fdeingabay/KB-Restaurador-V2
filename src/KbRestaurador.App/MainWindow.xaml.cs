using System.Globalization;
using System.Net.Http;
using System.Windows;
using KbRestaurador.Core.Atribucion;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.App;

/// <summary>
/// Pantalla principal: la lista de procesos, el botón de ingesta y la atribución a IPI (RF-32).
/// </summary>
public partial class MainWindow : Window
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    private readonly BaseDeDatos _bd;
    private readonly CarpetaDatos _carpeta;
    private readonly CancellationTokenSource _cierre = new();

    public MainWindow(BaseDeDatos bd, CarpetaDatos carpeta)
    {
        _bd = bd;
        _carpeta = carpeta;
        InitializeComponent();

        TextoFuente.Text = FuenteAtlas.Fuente;
        TextoAviso.Text = FuenteAtlas.Aviso;
        TextoUrl.Text = FuenteAtlas.Url;

        Closed += (_, _) => _cierre.Cancel();
        MostrarEstado();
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

        var procesos = CargaCatalogo.Leer(_bd);
        ListaProcesos.ItemsSource = procesos;
        TextoEstado.Text =
            $"Datos del Atlas descargados el {Fecha(instantanea.CompletadaEn!.Value)}: {procesos.Count} procesos.";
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
