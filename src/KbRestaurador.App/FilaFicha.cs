using System.ComponentModel;
using System.Runtime.CompilerServices;
using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.App;

/// <summary>Una opción de una lista desplegable: el valor y su texto en español.</summary>
public sealed record Opcion<T>(T Valor, string Texto);

/// <summary>El estado de un par en la ficha: sin datos o una de las tres clasificaciones (RF-16).</summary>
public enum EstadoPar
{
    SinDatos,
    Tipico,
    Posible,
    Excluyente,
}

/// <summary>La fuente que eligió el restaurador para la afirmación (RF-19).</summary>
public enum FuenteElegida
{
    Atlas,
    Criterio,
}

/// <summary>
/// Una fila de la ficha: un valor del vocabulario con su término en español, su N de M y su afirmación.
/// Cada cambio se guarda en el momento, en su propia transacción (RNF-05). Una clasificación sin fuente
/// no se guarda (RF-19): la fila queda pendiente hasta que se elige la fuente.
/// </summary>
public sealed class FilaFicha : INotifyPropertyChanged
{
    public static IReadOnlyList<Opcion<EstadoPar>> OpcionesEstado { get; } =
    [
        new(EstadoPar.SinDatos, "Sin datos"),
        new(EstadoPar.Tipico, "Típico"),
        new(EstadoPar.Posible, "Posible"),
        new(EstadoPar.Excluyente, "Excluyente"),
    ];

    public static IReadOnlyList<Opcion<FuenteElegida>> OpcionesFuente { get; } =
    [
        new(FuenteElegida.Atlas, "Atlas"),
        new(FuenteElegida.Criterio, "Criterio del restaurador"),
    ];

    private readonly BaseDeDatos _bd;
    private readonly int _idProceso;

    private string _termino;
    private EstadoPar _estado;
    private FuenteElegida? _fuente;
    private string _justificacion = "";
    private string _referenciaAtlas = "";
    private string _aviso = "";

    public FilaFicha(BaseDeDatos bd, int idProceso, string faceta, FilaDeFicha fila, int especimenes)
    {
        _bd = bd;
        _idProceso = idProceso;
        Faceta = faceta;
        IdValor = fila.IdValor;
        NombreAtlas = fila.NombreAtlas;
        NDeM = $"{fila.ConValor} de {especimenes}";
        _termino = fila.TerminoEspanol ?? "";
        MostrarAfirmacion(fila.Afirmacion);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Se guardó o se retiró la afirmación del par.</summary>
    public event EventHandler? AfirmacionGuardada;

    /// <summary>El título de la faceta, para agrupar las filas.</summary>
    public string Faceta { get; }

    public int IdValor { get; }

    public string NombreAtlas { get; }

    public string NDeM { get; }

    /// <summary>El término en español; vale para el valor en todas las fichas (RF-12). En blanco, se borra.</summary>
    public string Termino
    {
        get => _termino;
        set
        {
            value ??= "";
            if (value == _termino)
            {
                return;
            }

            try
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    TerminosEspanol.Borrar(_bd, IdValor);
                }
                else
                {
                    TerminosEspanol.Fijar(_bd, IdValor, value);
                }

                _termino = value;
                Aviso = "";
            }
            catch (Exception ex)
            {
                Aviso = $"No se guardó el término: {ex.Message}";
            }

            Avisar();
        }
    }

    public EstadoPar Estado
    {
        get => _estado;
        set
        {
            if (value == _estado)
            {
                return;
            }

            _estado = value;
            Avisar();
            Guardar();
        }
    }

    /// <summary>La fuente elegida; <c>null</c> si todavía no se eligió (o el par está sin datos).</summary>
    public FuenteElegida? Fuente
    {
        get => _fuente;
        set
        {
            if (value == _fuente)
            {
                return;
            }

            _fuente = value;
            Avisar();
            Avisar(nameof(EsCriterio));
            Avisar(nameof(EsAtlas));
            Guardar();
        }
    }

    public bool EsCriterio => _fuente == FuenteElegida.Criterio;

    public bool EsAtlas => _fuente == FuenteElegida.Atlas;

    /// <summary>La justificación de una afirmación con fuente criterio del restaurador (opcional).</summary>
    public string Justificacion
    {
        get => _justificacion;
        set
        {
            value ??= "";
            if (value == _justificacion)
            {
                return;
            }

            _justificacion = value;
            Avisar();
            if (EsCriterio)
            {
                Guardar();
            }
        }
    }

    /// <summary>La URL de la búsqueda del Atlas registrada en la instantánea, si la fuente es Atlas.</summary>
    public string ReferenciaAtlas
    {
        get => _referenciaAtlas;
        private set
        {
            _referenciaAtlas = value;
            Avisar();
        }
    }

    /// <summary>Un aviso sobre la fila: falta la fuente o algo no se guardó. Vacío si todo está guardado.</summary>
    public string Aviso
    {
        get => _aviso;
        private set
        {
            _aviso = value;
            Avisar();
            Avisar(nameof(EstaPendiente));
        }
    }

    /// <summary>La fila tiene un cambio que no se guardó.</summary>
    public bool EstaPendiente => _aviso.Length > 0;

    private void Guardar()
    {
        try
        {
            if (_estado == EstadoPar.SinDatos)
            {
                Afirmaciones.Retirar(_bd, _idProceso, IdValor);
            }
            else if (_fuente is null)
            {
                Aviso = "Falta elegir la fuente: no se guardó.";
                return;
            }
            else if (_fuente == FuenteElegida.Atlas)
            {
                Afirmaciones.ClasificarConAtlas(_bd, _idProceso, IdValor, Clasificacion(_estado));
            }
            else
            {
                Afirmaciones.ClasificarConCriterio(_bd, _idProceso, IdValor, Clasificacion(_estado), _justificacion);
            }

            // Se muestra lo que quedó en la base.
            MostrarAfirmacion(Afirmaciones.Leer(_bd, _idProceso).SingleOrDefault(a => a.IdValor == IdValor));
            Aviso = "";
            AfirmacionGuardada?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Aviso = $"No se guardó: {ex.Message}";
        }
    }

    private void MostrarAfirmacion(Afirmacion? afirmacion)
    {
        _estado = afirmacion?.Clasificacion switch
        {
            null => EstadoPar.SinDatos,
            Core.Curaduria.Clasificacion.Tipico => EstadoPar.Tipico,
            Core.Curaduria.Clasificacion.Posible => EstadoPar.Posible,
            _ => EstadoPar.Excluyente,
        };

        switch (afirmacion?.Fuente)
        {
            case Core.Curaduria.FuenteAtlas atlas:
                _fuente = FuenteElegida.Atlas;
                _justificacion = "";
                _referenciaAtlas = atlas.Url.AbsoluteUri;
                break;
            case FuenteCriterio criterio:
                _fuente = FuenteElegida.Criterio;
                _justificacion = criterio.Justificacion ?? "";
                _referenciaAtlas = "";
                break;
            default:
                _fuente = null;
                _justificacion = "";
                _referenciaAtlas = "";
                break;
        }

        Avisar(nameof(Estado));
        Avisar(nameof(Fuente));
        Avisar(nameof(EsCriterio));
        Avisar(nameof(EsAtlas));
        Avisar(nameof(Justificacion));
        Avisar(nameof(ReferenciaAtlas));
    }

    private static Clasificacion Clasificacion(EstadoPar estado) => estado switch
    {
        EstadoPar.Tipico => Core.Curaduria.Clasificacion.Tipico,
        EstadoPar.Posible => Core.Curaduria.Clasificacion.Posible,
        EstadoPar.Excluyente => Core.Curaduria.Clasificacion.Excluyente,
        _ => throw new ArgumentOutOfRangeException(nameof(estado), estado, "Sin datos no es una clasificación."),
    };

    private void Avisar([CallerMemberName] string? propiedad = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propiedad));
}
