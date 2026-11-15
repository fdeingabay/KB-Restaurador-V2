using System.ComponentModel;
using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.App;

/// <summary>
/// Una fila de la lista de procesos de la pantalla principal: el proceso, su cobertura (RF-20), que se
/// actualiza tras cada cambio en una ficha, y si está marcado como presente en el acervo (RF-21).
/// </summary>
public sealed class FilaProceso(ProcesoRegistrado proceso, CoberturaDeProceso cobertura, bool enAcervo)
    : INotifyPropertyChanged
{
    private CoberturaDeProceso _cobertura = cobertura;
    private bool _enAcervo = enAcervo;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ProcesoRegistrado Proceso { get; } = proceso;

    public int Id => Proceso.Id;

    public string Nombre => Proceso.Nombre;

    public string Seccion => Proceso.Seccion.Nombre;

    public string Tipo => Proceso.Tipo.Nombre;

    public int Especimenes => _cobertura.Especimenes;

    public int Afirmaciones => _cobertura.Afirmaciones;

    public int FacetasSinDatos => _cobertura.FacetasSinDatos;

    /// <summary>
    /// Si el proceso está marcado como presente en el acervo. La casilla de la lista lo cambia; quien
    /// la atiende lo guarda y, si no puede, lo vuelve atrás.
    /// </summary>
    public bool EnAcervo
    {
        get => _enAcervo;
        set
        {
            if (value == _enAcervo)
            {
                return;
            }

            _enAcervo = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EnAcervo)));
        }
    }

    /// <summary>Muestra la cobertura nueva, si cambió.</summary>
    public void Actualizar(CoberturaDeProceso cobertura)
    {
        if (cobertura == _cobertura)
        {
            return;
        }

        _cobertura = cobertura;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Especimenes)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Afirmaciones)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FacetasSinDatos)));
    }
}
