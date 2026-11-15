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

    private const string ConjuntoCambiado = "El conjunto de control cambió: volver a ejecutarlo.";

    public VentanaControl(BaseDeDatos bd)
    {
        _bd = bd;
        InitializeComponent();
        _procesos = CargaCatalogo.Leer(bd);
        MostrarObras();
        LimpiarEjecucion("Todavía no se ejecutó el conjunto de control.");
    }

    /// <summary>
    /// Ejecuta el conjunto de control con la base tal como está (RF-29) y muestra el reporte, la explicación
    /// de cada obra (RF-30) y el resumen (RF-31). El resultado no se guarda: cada ejecución es nueva.
    /// </summary>
    private void Ejecutar_Click(object sender, RoutedEventArgs e)
    {
        EjecucionControl ejecucion;
        VocabularioObras vocabulario;
        try
        {
            ejecucion = ReglaControl.Ejecutar(_bd);
            vocabulario = VocabularioObras.Leer(_bd);
        }
        catch (Exception ex)
        {
            LimpiarEjecucion("La ejecución falló.");
            Error($"No se pudo ejecutar el conjunto de control.\n\n{ex.Message}");
            return;
        }

        var nombres = _procesos.ToDictionary(p => p.Id, p => p.Nombre);
        string Nombre(int id) => nombres.GetValueOrDefault(id, $"proceso {id}");

        var filas = ejecucion.Obras
            .Select(r => new FilaResultado(
                $"Obra {r.Obra.Id}",
                Nombre(r.Obra.IdProceso),
                ExplicacionObra.Nombre(r.Resultado),
                ExplicacionObra.Armar(r, Nombre, vocabulario)))
            .ToList();

        GrillaResumen.ItemsSource = ejecucion.Resumen.PorResultado
            .Select(c => new FilaResumen(ExplicacionObra.Nombre(c.Resultado), c.Cantidad, $"{c.Porcentaje:0.#} %"))
            .Append(new FilaResumen("Total", ejecucion.Resumen.TotalObras, ejecucion.Resumen.TotalObras == 0 ? "—" : "100 %"))
            .ToList();
        ListaResultados.ItemsSource = filas;
        ListaResultados.SelectedItem = filas.FirstOrDefault();

        var hora = DateTime.Now.ToString("HH:mm:ss");
        TextoEjecucion.Text = filas.Count == 0
            ? $"Ejecutado a las {hora}. No hay obras en el conjunto de control."
            : $"Ejecutado a las {hora}. Elegir una obra para ver la explicación de su resultado. "
              + "Si se cambian obras o fichas, volver a ejecutar.";
    }

    private void ListaResultados_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        TextoExplicacion.Text = (ListaResultados.SelectedItem as FilaResultado)?.Explicacion ?? "";

    /// <summary>Saca el resultado mostrado, para no confundirlo con el del conjunto actual.</summary>
    private void LimpiarEjecucion(string estado)
    {
        GrillaResumen.ItemsSource = null;
        ListaResultados.ItemsSource = null;
        TextoExplicacion.Text = "";
        TextoEjecucion.Text = estado;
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

        LimpiarEjecucion(ConjuntoCambiado);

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

        LimpiarEjecucion(ConjuntoCambiado);
        MostrarObras();
    }

    private void Error(string mensaje) =>
        MessageBox.Show(this, mensaje, "KB Restaurador", MessageBoxButton.OK, MessageBoxImage.Error);
}
