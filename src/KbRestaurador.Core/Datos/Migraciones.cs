namespace KbRestaurador.Core.Datos;

/// <summary>
/// Esquema versionado de la base. La migración en la posición i lleva la base de la versión i a la
/// i + 1 (la versión se guarda en <c>PRAGMA user_version</c>). Solo se agregan migraciones al
/// final; nunca se edita una ya publicada.
/// </summary>
/// <remarks>
/// Toda tabla de datos importados del Atlas (procesos, grupos, especímenes, entradas de la matriz)
/// lleva <c>instantanea_id INTEGER NOT NULL REFERENCES instantanea (id)</c> (RF-05, AC-05).
/// </remarks>
internal static class Migraciones
{
    public static readonly IReadOnlyList<string> Todas =
    [
        // 1. Instantánea de la ingesta y sus recursos crudos (RF-04).
        """
        -- Una sola instantánea por base (la reingesta está fuera de alcance): el CHECK lo garantiza.
        -- completada_en queda en NULL mientras la ingesta sigue en curso.
        CREATE TABLE instantanea (
            id            INTEGER PRIMARY KEY CHECK (id = 1),
            iniciada_en   TEXT NOT NULL,
            completada_en TEXT
        ) STRICT;

        -- Cada recurso descargado: su URL, el SHA-256 de los bytes tal como llegaron (que es también
        -- el nombre del archivo en la carpeta de recursos) y su tamaño en bytes.
        CREATE TABLE recurso (
            id             INTEGER PRIMARY KEY,
            instantanea_id INTEGER NOT NULL REFERENCES instantanea (id),
            url            TEXT NOT NULL UNIQUE,
            sha256         TEXT NOT NULL CHECK (length(sha256) = 64),
            tamano         INTEGER NOT NULL CHECK (tamano >= 0),
            descargado_en  TEXT NOT NULL
        ) STRICT;
        """,

        // 2. Decisiones sobre variantes y términos en español (RF-10 a RF-12).
        """
        -- Una fila por cada valor de un grupo ya arbitrado; la clave primaria hace la decisión
        -- definitiva. canonico = valor si quedó como distinto (rechazado, no marcado o el canónico
        -- mismo); si no, el canónico del que es alias. Los valores se identifican por su texto tal
        -- como viene en la matriz (comparación binaria, sensible a mayúsculas y espacios).
        CREATE TABLE decision_variante (
            faceta   TEXT NOT NULL,
            valor    TEXT NOT NULL,
            canonico TEXT NOT NULL,
            PRIMARY KEY (faceta, valor),
            FOREIGN KEY (faceta, canonico) REFERENCES decision_variante (faceta, valor)
        ) STRICT;

        -- El término en español de un canónico, opcional y tal como lo escribió el restaurador.
        CREATE TABLE termino_espanol (
            faceta  TEXT NOT NULL,
            valor   TEXT NOT NULL,
            termino TEXT NOT NULL,
            PRIMARY KEY (faceta, valor)
        ) STRICT;
        """,
    ];
}
