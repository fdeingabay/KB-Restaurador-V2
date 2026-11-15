namespace KbRestaurador.Core.Datos;

/// <summary>
/// Esquema versionado de la base. La migración en la posición i lleva la base de la versión i a la
/// i + 1 (la versión se guarda en <c>PRAGMA user_version</c>). Solo se agregan migraciones al
/// final; nunca se edita una ya publicada.
/// </summary>
/// <remarks>
/// Toda tabla de datos importados del Atlas (facetas, valores, procesos, especímenes, entradas de la matriz)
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

        // 2. Facetas y valores de filters (RF-01), con el id y el nombre tal como vienen del Atlas.
        """
        CREATE TABLE faceta (
            id             INTEGER PRIMARY KEY,
            instantanea_id INTEGER NOT NULL REFERENCES instantanea (id),
            nombre         TEXT NOT NULL
        ) STRICT;

        CREATE TABLE valor (
            id             INTEGER PRIMARY KEY,
            instantanea_id INTEGER NOT NULL REFERENCES instantanea (id),
            faceta_id      INTEGER NOT NULL REFERENCES faceta (id),
            nombre         TEXT NOT NULL
        ) STRICT;

        CREATE INDEX valor_faceta ON valor (faceta_id);
        """,

        // 3. Catálogo de sections/with-relations (RF-02): secciones, tipos, procesos y especímenes, con
        // el id y el nombre tal como vienen del Atlas.
        """
        CREATE TABLE seccion (
            id             INTEGER PRIMARY KEY,
            instantanea_id INTEGER NOT NULL REFERENCES instantanea (id),
            nombre         TEXT NOT NULL
        ) STRICT;

        CREATE TABLE tipo (
            id             INTEGER PRIMARY KEY,
            instantanea_id INTEGER NOT NULL REFERENCES instantanea (id),
            seccion_id     INTEGER NOT NULL REFERENCES seccion (id),
            nombre         TEXT NOT NULL
        ) STRICT;

        CREATE TABLE proceso (
            id             INTEGER PRIMARY KEY,
            instantanea_id INTEGER NOT NULL REFERENCES instantanea (id),
            tipo_id        INTEGER NOT NULL REFERENCES tipo (id),
            nombre         TEXT NOT NULL
        ) STRICT;

        CREATE TABLE especimen (
            id             INTEGER PRIMARY KEY,
            instantanea_id INTEGER NOT NULL REFERENCES instantanea (id),
            proceso_id     INTEGER NOT NULL REFERENCES proceso (id),
            nombre         TEXT NOT NULL
        ) STRICT;

        CREATE INDEX tipo_seccion ON tipo (seccion_id);
        CREATE INDEX proceso_tipo ON proceso (tipo_id);
        CREATE INDEX especimen_proceso ON especimen (proceso_id);
        """,

        // 4. Matriz de process-search (RF-03): qué especímenes tienen cada valor.
        """
        CREATE TABLE matriz (
            valor_id       INTEGER NOT NULL REFERENCES valor (id),
            especimen_id   INTEGER NOT NULL REFERENCES especimen (id),
            instantanea_id INTEGER NOT NULL REFERENCES instantanea (id),
            PRIMARY KEY (valor_id, especimen_id)
        ) STRICT, WITHOUT ROWID;

        CREATE INDEX matriz_especimen ON matriz (especimen_id);
        """,

        // 5. Término en español de cada valor (RF-12). Lo carga el restaurador, no viene del Atlas: no
        // lleva instantanea_id. Opcional (sin fila, no hay término) y tal como se escribió.
        """
        CREATE TABLE termino_espanol (
            valor_id INTEGER PRIMARY KEY REFERENCES valor (id),
            termino  TEXT NOT NULL
        ) STRICT;
        """,

        // 6. Afirmaciones del restaurador (RF-16 a RF-19): una fila por par proceso–valor clasificado;
        // sin fila, el par está sin datos. La fuente es obligatoria: "atlas" remite al recurso
        // process-search del valor (y por él a la instantánea); "criterio" lleva justificación opcional.
        """
        CREATE TABLE afirmacion (
            proceso_id    INTEGER NOT NULL REFERENCES proceso (id),
            valor_id      INTEGER NOT NULL REFERENCES valor (id),
            clasificacion TEXT NOT NULL CHECK (clasificacion IN ('tipico', 'posible', 'excluyente')),
            fuente        TEXT NOT NULL CHECK (fuente IN ('atlas', 'criterio')),
            recurso_id    INTEGER REFERENCES recurso (id),
            justificacion TEXT,
            PRIMARY KEY (proceso_id, valor_id),
            CHECK ((fuente = 'atlas' AND recurso_id IS NOT NULL AND justificacion IS NULL)
                OR (fuente = 'criterio' AND recurso_id IS NULL))
        ) STRICT, WITHOUT ROWID;
        """,

        // 7. La ficha del último proceso abierto, para mostrarla al iniciar (RF-24). Una sola fila; sin
        // fila, nunca se abrió una ficha y se muestra la pantalla principal.
        """
        CREATE TABLE ultima_ficha (
            id         INTEGER PRIMARY KEY CHECK (id = 1),
            proceso_id INTEGER NOT NULL REFERENCES proceso (id)
        ) STRICT;
        """,

        // 8. Conjunto de control (RF-25 a RF-28): cada obra con el proceso que dictaminó el restaurador y
        // sus valores observados; la faceta sale del valor. AUTOINCREMENT para que una obra nueva no
        // herede el id de una borrada.
        """
        CREATE TABLE obra_control (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            proceso_id INTEGER NOT NULL REFERENCES proceso (id)
        ) STRICT;

        CREATE TABLE obra_valor (
            obra_id  INTEGER NOT NULL REFERENCES obra_control (id) ON DELETE CASCADE,
            valor_id INTEGER NOT NULL REFERENCES valor (id),
            PRIMARY KEY (obra_id, valor_id)
        ) STRICT, WITHOUT ROWID;
        """,

        // 9. Procesos presentes en el acervo del museo (RF-21): una fila por proceso marcado; sin fila,
        // no está marcado.
        """
        CREATE TABLE acervo (
            proceso_id INTEGER PRIMARY KEY REFERENCES proceso (id)
        ) STRICT;
        """,
    ];
}
