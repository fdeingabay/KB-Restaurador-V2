namespace KbRestaurador.Core.Ingesta;

/// <summary>
/// El progreso de la ingesta (RF-07): los recursos descargados en la instantánea y el total a
/// descargar, que se conoce recién con las facetas registradas (<c>null</c> antes).
/// </summary>
public sealed record ProgresoIngesta(int Descargados, int? Total);
