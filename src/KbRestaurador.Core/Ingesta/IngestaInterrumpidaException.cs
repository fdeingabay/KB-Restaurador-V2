namespace KbRestaurador.Core.Ingesta;

/// <summary>
/// Un recurso del Atlas trae algo que no cierra (RF-34): la ingesta se interrumpe en vez de seguir, con
/// un mensaje que nombra el dato.
/// </summary>
public sealed class IngestaInterrumpidaException(string mensaje, Exception? causa = null)
    : Exception(mensaje, causa);
