using System.Windows;
using System.Windows.Input;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Validacion;

namespace KbRestaurador.App;

/// <summary>Una obra en la lista del conjunto de control. La obra se nombra por su id.</summary>
public sealed record FilaObra(ObraDeControl Obra, string Titulo, string Proceso, string Valores);

/// <summary>
/// El conjunto de control (RF-25 a RF-28): la lista de obras con su proceso dictaminado y sus valores
/// observados, y las acciones de cargar, editar y borrar. Cada cambio se guarda en el momento.
/// </summary>
public partial class VentanaControl : Window
{
    private readonly BaseDeDatos _bd;
    private readonly IReadOnlyList<ProcesoRegistrado> _procesos;

    public VentanaControl(BaseDeDatos bd)
    {
        _bd = bd;
        InitializeComponent();
        _procesos = CargaCatalogo.Leer(bd);
        MostrarObras();
    }

    private void MostrarObras(long? seleccionar = null)
    {
        // El vocabulario se relee: el término en español puede haber cambiado en una ficha.
        var vocabulario = VocabularioObras.Leer(_bd);
        var nombres = _procesos.ToDictionary(p => p.Id, p => p.Nombre);
        var filas = ConjuntoControl.Leer(_bd)
            .Select(o => new FilaObra(
                o,
                $"Obra {o.Id}",
                nombres.GetValueOrDefault(o.IdProceso, $"proceso {o.IdProceso}"),
                vocabulario.Resumen(o.IdsValores)))
            .ToList();

        ListaObras.ItemsSource = filas;
        ListaObras.SelectedItem = filas.FirstOrDefault(f => f.Obra.Id == seleccionar);
        if (ListaObras.SelectedItem is not null)
        {
            ListaObras.ScrollIntoView(ListaObras.SelectedItem);
        }

        TextoEstado.Text = filas.Count switch
        {
            0 => "Todavía no hay obras. Cargar las obras ya dictaminadas con \"Nueva obra\".",
            1 => "1 obra. Doble clic (o Enter) en una obra para editarla.",
            _ => $"{filas.Count} obras. Doble clic (o Enter) en una obra para editarla.",
        };
        ActualizarBotones();
    }

    private void ActualizarBotones()
    {
        var hayObra = ListaObras.SelectedItem is FilaObra;
        BotonEditar.IsEnabled = hayObra;
        BotonBorrar.IsEnabled = hayObra;
    }

    private void Nueva_Click(object sender, RoutedEventArgs e) => AbrirFormulario(null);

    private void Editar_Click(object sender, RoutedEventArgs e) => EditarSeleccionada();

    private void ListaObras_MouseDoubleClick(object sender, MouseButtonEventArgs e) => EditarSeleccionada();

    private void ListaObras_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            EditarSeleccionada();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            BorrarSeleccionada();
            e.Handled = true;
        }
    }

    private void ListaObras_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        ActualizarBotones();

    private void Borrar_Click(object sender, RoutedEventArgs e) => BorrarSeleccionada();

    private void EditarSeleccionada()
    {
        if (ListaObras.SelectedItem is FilaObra fila)
        {
            AbrirFormulario(fila.Obra);
        }
    }

    private void AbrirFormulario(ObraDeControl? obra)
    {
        VentanaObra formulario;
        try
        {
            formulario = new VentanaObra(_bd, _procesos, VocabularioObras.Leer(_bd), obra) { Owner = this };
        }
        catch (Exception ex)
        {
            Error($"No se pudo abrir el formulario de la obra.\n\n{ex.Message}");
            return;
        }

        if (formulario.ShowDialog() != true)
        {
            return;
        }

        // Una obra nueva queda última: su id es el mayor (AUTOINCREMENT).
        MostrarObras(obra?.Id ?? ConjuntoControl.Leer(_bd).LastOrDefault()?.Id);
    }

    /// <summary>Saca la obra del conjunto de control (RF-28), después de confirmarlo.</summary>
    private void BorrarSeleccionada()
    {
        if (ListaObras.SelectedItem is not FilaObra fila)
        {
            return;
        }

        var respuesta = MessageBox.Show(
            this,
            $"¿Borrar la obra {fila.Obra.Id} ({fila.Proceso}) del conjunto de control?",
            "KB Restaurador",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (respuesta != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            ConjuntoControl.Borrar(_bd, fila.Obra.Id);
        }
        catch (Exception ex)
        {
            Error($"No se pudo borrar la obra.\n\n{ex.Message}");
        }

        MostrarObras();
    }

    private void Error(string mensaje) =>
        MessageBox.Show(this, mensaje, "KB Restaurador", MessageBoxButton.OK, MessageBoxImage.Error);
}
