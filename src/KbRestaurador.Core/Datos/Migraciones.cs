namespace KbRestaurador.Core.Datos;

/// <summary>
/// Esquema versionado de la base. La migración en la posición i lleva la base de la versión i a la
/// i + 1 (la versión se guarda en <c>PRAGMA user_version</c>). Solo se agregan migraciones al
/// final; nunca se edita una ya publicada.
/// </summary>
internal static class Migraciones
{
    // Las tablas se agregan con los pasos que las necesitan (instantánea, vocabulario, etc.).
    public static readonly IReadOnlyList<string> Todas = [];
}
