using System.Windows;
using KbRestaurador.Core.Datos;

namespace KbRestaurador.App;

public partial class App : Application
{
    /// <summary>La base de la carpeta de datos junto al ejecutable, abierta al arrancar.</summary>
    public BaseDeDatos Base { get; private set; } = null!;

    /// <summary>La carpeta de datos junto al ejecutable (base y recursos crudos).</summary>
    public CarpetaDatos Carpeta { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            Carpeta = CarpetaDatos.JuntoAlEjecutable();
            Base = BaseDeDatos.Abrir(Carpeta);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"No se pudo abrir la base de datos.\n\n{ex.Message}",
                "KB Restaurador",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        base.OnStartup(e);
        var principal = new MainWindow(Base, Carpeta);
        principal.Show();
        principal.AbrirUltimaFicha();
    }
}
