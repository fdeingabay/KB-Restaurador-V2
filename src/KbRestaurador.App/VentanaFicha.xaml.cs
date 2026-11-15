using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;

namespace KbRestaurador.App;

/// <summary>Una vista de la ficha (pestaña): su nombre en español y sus filas, agrupadas por faceta.</summary>
public sealed record PestanaVista(string Nombre, ListCollectionView Filas);

/// <summary>
/// La ficha de un proceso (RF-13 a RF-19): las tres vistas en orden, cada faceta con sus nombres en español
/// y en el Atlas, y por valor su término en español, N de M y afirmación con fuente. <c>Unknown</c> no
/// aparece porque no está en el vocabulario (RF-33).
/// </summary>
public partial class VentanaFicha : Window
{
    private readonly List<FilaFicha> _filas = [];

    public VentanaFicha(BaseDeDatos bd, int idProceso)
    {
        InitializeComponent();

        var ficha = FichaProceso.Leer(bd, idProceso);
        IdProceso = idProceso;
        Title = $"{ficha.Proceso.Nombre} — KB Restaurador";
        TextoProceso.Text = ficha.Proceso.Nombre;
        TextoDetalle.Text =
            $"Sección: {ficha.Proceso.Seccion.Nombre} · Tipo: {ficha.Proceso.Tipo.Nombre} · " +
            $"{ficha.Especimenes} especímenes en el Atlas. Cada cambio se guarda en el momento.";

        var pestanas = new List<PestanaVista>();
        foreach (var vista in ficha.Vistas)
        {
            var filas = vista.Facetas
                .SelectMany(f => f.Filas.Select(fila => new FilaFicha(
                    bd, idProceso, $"{f.Faceta.NombreEspanol} · {f.Faceta.NombreAtlas}", fila, ficha.Especimenes)))
                .ToList();
            _filas.AddRange(filas);
            filas.ForEach(f => f.AfirmacionGuardada += (_, _) => AfirmacionesCambiadas?.Invoke(this, EventArgs.Empty));

            var vistaAgrupada = new ListCollectionView(filas);
            vistaAgrupada.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaFicha.Faceta)));
            pestanas.Add(new PestanaVista(vista.NombreEspanol, vistaAgrupada));
        }

        Vistas.ItemsSource = pestanas;
        Vistas.SelectedIndex = 0;
        Closing += AlCerrar;
    }

    public int IdProceso { get; }

    /// <summary>Se guardó o se retiró una afirmación del proceso: cambia su cobertura (RF-20).</summary>
    public event EventHandler? AfirmacionesCambiadas;

    /// <summary>Si quedan filas sin guardar (clasificación sin fuente o error), pregunta antes de cerrar.</summary>
    private void AlCerrar(object? sender, CancelEventArgs e)
    {
        // Un texto en edición se guarda al perder el foco; al cerrar puede no perderlo.
        (Keyboard.FocusedElement as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

        var pendientes = _filas.Count(f => f.EstaPendiente);
        if (pendientes == 0)
        {
            return;
        }

        var respuesta = MessageBox.Show(
            this,
            $"Hay {pendientes} {(pendientes == 1 ? "fila que no se guardó" : "filas que no se guardaron")} " +
            "(ver la columna Aviso). Si cierra la ficha, esos cambios se pierden.\n\n¿Cerrar igual?",
            "KB Restaurador",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        e.Cancel = respuesta != MessageBoxResult.Yes;
    }
}
