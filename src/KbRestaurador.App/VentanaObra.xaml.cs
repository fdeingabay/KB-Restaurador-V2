using System.Globalization;
using System.Windows;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Validacion;

namespace KbRestaurador.App;

/// <summary>
/// El formulario de una obra de control (RF-25, RF-27): el proceso dictaminado y los valores observados.
/// Guarda con las reglas de RF-26; si la obra no las cumple, no se guarda nada y se muestra el motivo.
/// </summary>
public partial class VentanaObra : Window
{
    private readonly BaseDeDatos _bd;
    private readonly ObraDeControl? _obra;
    private readonly IReadOnlyList<VistaElegible> _vistas;

    /// <param name="obra">La obra a editar, o <c>null</c> para cargar una nueva.</param>
    public VentanaObra(
        BaseDeDatos bd, IReadOnlyList<ProcesoRegistrado> procesos, VocabularioObras vocabulario, ObraDeControl? obra)
    {
        _bd = bd;
        _obra = obra;
        InitializeComponent();

        TextoTitulo.Text = obra is null ? "Nueva obra de control" : $"Obra {obra.Id}";
        Title = $"{TextoTitulo.Text} — KB Restaurador";

        var cultura = CultureInfo.GetCultureInfo("es-AR");
        ComboProceso.ItemsSource = procesos
            .OrderBy(p => p.Nombre, StringComparer.Create(cultura, ignoreCase: true))
            .ThenBy(p => p.Id)
            .ToList();
        ComboProceso.SelectedItem = obra is null ? null : procesos.FirstOrDefault(p => p.Id == obra.IdProceso);

        _vistas = vocabulario.Elegibles(obra?.IdsValores ?? []);
        Vistas.ItemsSource = _vistas;
    }

    private void Guardar_Click(object sender, RoutedEventArgs e)
    {
        var idProceso = (ComboProceso.SelectedItem as ProcesoRegistrado)?.Id;
        var valores = _vistas
            .SelectMany(v => v.Facetas)
            .SelectMany(f => f.Valores)
            .Where(v => v.Marcado)
            .Select(v => v.IdValor)
            .ToList();

        try
        {
            if (_obra is null)
            {
                ConjuntoControl.Agregar(_bd, idProceso, valores);
            }
            else
            {
                ConjuntoControl.Editar(_bd, _obra.Id, idProceso, valores);
            }
        }
        catch (ArgumentException ex)
        {
            TextoError.Text = $"No se guardó: {Motivo(ex)}";
            return;
        }
        catch (Exception ex)
        {
            TextoError.Text = $"No se guardó por un error inesperado: {ex.Message}";
            return;
        }

        DialogResult = true;
    }

    /// <summary>El mensaje de la excepción sin el nombre del parámetro que agrega <see cref="ArgumentException"/>.</summary>
    private static string Motivo(ArgumentException ex) =>
        ex.ParamName is null ? ex.Message : ex.Message.Replace($" (Parameter '{ex.ParamName}')", "", StringComparison.Ordinal);
}
