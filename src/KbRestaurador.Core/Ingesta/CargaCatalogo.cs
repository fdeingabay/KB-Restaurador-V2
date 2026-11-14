using System.Text.Json;
using KbRestaurador.Core.Datos;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Ingesta;

/// <summary>Una sección del Atlas, con su id y su nombre tal como vienen.</summary>
public sealed record SeccionRegistrada(int Id, string Nombre);

/// <summary>Un tipo del Atlas, con su id y su nombre tal como vienen.</summary>
public sealed record TipoRegistrado(int Id, string Nombre);

/// <summary>Un espécimen (subtype del Atlas), con su id y su nombre tal como vienen.</summary>
public sealed record EspecimenRegistrado(int Id, string Nombre);

/// <summary>Un proceso registrado, con su sección, su tipo y sus especímenes.</summary>
public sealed record ProcesoRegistrado(
    int Id,
    string Nombre,
    SeccionRegistrada Seccion,
    TipoRegistrado Tipo,
    IReadOnlyList<EspecimenRegistrado> Especimenes);

/// <summary>
/// Carga el recurso <c>api/images/sections/with-relations</c> (RF-02): registra cada sección, tipo,
/// proceso y espécimen con su id y su nombre, sin corregir nada, vinculados a la instantánea (RF-05).
/// </summary>
/// <remarks>
/// Forma del recurso: un arreglo de secciones, cada una con <c>image_types</c> (los tipos), cada uno con
/// <c>images</c> (los procesos), cada uno con <c>subtypes</c> (los especímenes). Los demás campos se
/// ignoran.
/// </remarks>
public static class CargaCatalogo
{
    private const string Recurso = "sections/with-relations";

    private sealed record Tipo(int Id, string Nombre, List<Proceso> Procesos);

    private sealed record Seccion(int Id, string Nombre, List<Tipo> Tipos);

    private sealed record Proceso(int Id, string Nombre, List<EspecimenRegistrado> Especimenes);

    /// <summary>
    /// Registra el catálogo del recurso, todo en una transacción. Si el recurso no tiene la forma
    /// esperada o repite el id de una sección, un tipo, un proceso o un espécimen, lanza
    /// <see cref="IngestaInterrumpidaException"/> y no registra nada (RF-34).
    /// </summary>
    public static void Cargar(BaseDeDatos bd, Instantanea instantanea, byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(instantanea);
        ArgumentNullException.ThrowIfNull(contenido);

        // Se lee y se valida todo antes de escribir: un recurso que no cierra no deja nada a medias.
        var secciones = Interpretar(contenido);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            var insertarSeccion = Insercion(conexion, transaccion, instantanea, "seccion", padre: null);
            var insertarTipo = Insercion(conexion, transaccion, instantanea, "tipo", "seccion_id");
            var insertarProceso = Insercion(conexion, transaccion, instantanea, "proceso", "tipo_id");
            var insertarEspecimen = Insercion(conexion, transaccion, instantanea, "especimen", "proceso_id");
            try
            {
                foreach (var seccion in secciones)
                {
                    Insertar(insertarSeccion, seccion.Id, seccion.Nombre, padre: null);
                    foreach (var tipo in seccion.Tipos)
                    {
                        Insertar(insertarTipo, tipo.Id, tipo.Nombre, seccion.Id);
                        foreach (var proceso in tipo.Procesos)
                        {
                            Insertar(insertarProceso, proceso.Id, proceso.Nombre, tipo.Id);
                            foreach (var especimen in proceso.Especimenes)
                            {
                                Insertar(insertarEspecimen, especimen.Id, especimen.Nombre, proceso.Id);
                            }
                        }
                    }
                }
            }
            finally
            {
                insertarSeccion.Dispose();
                insertarTipo.Dispose();
                insertarProceso.Dispose();
                insertarEspecimen.Dispose();
            }
        });
    }

    /// <summary>Los procesos registrados con su sección, su tipo y sus especímenes, ordenados por id.</summary>
    public static IReadOnlyList<ProcesoRegistrado> Leer(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var comando = conexion.CreateCommand();
        comando.CommandText =
            "SELECT p.id, p.nombre, s.id, s.nombre, t.id, t.nombre, e.id, e.nombre FROM proceso p " +
            "JOIN tipo t ON t.id = p.tipo_id JOIN seccion s ON s.id = t.seccion_id " +
            "LEFT JOIN especimen e ON e.proceso_id = p.id ORDER BY p.id, e.id;";
        using var lector = comando.ExecuteReader();

        var procesos = new List<ProcesoRegistrado>();
        List<EspecimenRegistrado>? especimenes = null;
        while (lector.Read())
        {
            var id = lector.GetInt32(0);
            if (procesos.Count == 0 || procesos[^1].Id != id)
            {
                especimenes = [];
                procesos.Add(new ProcesoRegistrado(
                    id,
                    lector.GetString(1),
                    new SeccionRegistrada(lector.GetInt32(2), lector.GetString(3)),
                    new TipoRegistrado(lector.GetInt32(4), lector.GetString(5)),
                    especimenes));
            }

            if (!lector.IsDBNull(6))
            {
                especimenes!.Add(new EspecimenRegistrado(lector.GetInt32(6), lector.GetString(7)));
            }
        }

        return procesos;
    }

    private static SqliteCommand Insercion(
        SqliteConnection conexion, SqliteTransaction transaccion, Instantanea instantanea, string tabla, string? padre)
    {
        var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = padre is null
            ? $"INSERT INTO {tabla} (id, instantanea_id, nombre) VALUES ($id, $instantanea, $nombre);"
            : $"INSERT INTO {tabla} (id, instantanea_id, {padre}, nombre) VALUES ($id, $instantanea, $padre, $nombre);";
        comando.Parameters.Add("$id", SqliteType.Integer);
        comando.Parameters.AddWithValue("$instantanea", instantanea.Id);
        comando.Parameters.Add("$nombre", SqliteType.Text);
        if (padre is not null)
        {
            comando.Parameters.Add("$padre", SqliteType.Integer);
        }

        return comando;
    }

    private static void Insertar(SqliteCommand comando, int id, string nombre, int? padre)
    {
        comando.Parameters["$id"].Value = id;
        comando.Parameters["$nombre"].Value = nombre;
        if (padre is not null)
        {
            comando.Parameters["$padre"].Value = padre.Value;
        }

        comando.ExecuteNonQuery();
    }

    private static List<Seccion> Interpretar(byte[] contenido)
    {
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(contenido);
        }
        catch (JsonException error)
        {
            throw new IngestaInterrumpidaException($"El recurso {Recurso} no es JSON válido: {error.Message}", error);
        }

        using (documento)
        {
            // Dónde apareció cada id (el id de su padre), para interrumpir si se repite (RF-34).
            var seccionesVistas = new HashSet<int>();
            var seccionDeCadaTipo = new Dictionary<int, int>();
            var tipoDeCadaProceso = new Dictionary<int, int>();
            var procesoDeCadaEspecimen = new Dictionary<int, int>();

            var secciones = new List<Seccion>();
            foreach (var elementoSeccion in Arreglo(documento.RootElement, "el recurso"))
            {
                var (idSeccion, nombreSeccion) = IdYNombre(elementoSeccion, "una sección");
                if (!seccionesVistas.Add(idSeccion))
                {
                    throw new IngestaInterrumpidaException($"El recurso {Recurso} trae dos veces la sección {idSeccion}.");
                }

                var tipos = new List<Tipo>();
                foreach (var elementoTipo in Arreglo(
                    Propiedad(elementoSeccion, "image_types", $"la sección {idSeccion}"), $"los tipos de la sección {idSeccion}"))
                {
                    var (idTipo, nombreTipo) = IdYNombre(elementoTipo, $"un tipo de la sección {idSeccion}");
                    Registrar(seccionDeCadaTipo, idTipo, idSeccion, "el tipo", "la sección");
                    var procesos = new List<Proceso>();
                    foreach (var elementoProceso in Arreglo(
                        Propiedad(elementoTipo, "images", $"el tipo {idTipo}"), $"los procesos del tipo {idTipo}"))
                    {
                        var (idProceso, nombreProceso) = IdYNombre(elementoProceso, $"un proceso del tipo {idTipo}");
                        Registrar(tipoDeCadaProceso, idProceso, idTipo, "el proceso", "el tipo");
                        var especimenes = new List<EspecimenRegistrado>();
                        foreach (var elementoEspecimen in Arreglo(
                            Propiedad(elementoProceso, "subtypes", $"el proceso {idProceso}"),
                            $"los especímenes del proceso {idProceso}"))
                        {
                            var (idEspecimen, nombreEspecimen) =
                                IdYNombre(elementoEspecimen, $"un espécimen del proceso {idProceso}");
                            Registrar(procesoDeCadaEspecimen, idEspecimen, idProceso, "el espécimen", "el proceso");
                            especimenes.Add(new EspecimenRegistrado(idEspecimen, nombreEspecimen));
                        }

                        procesos.Add(new Proceso(idProceso, nombreProceso, especimenes));
                    }

                    tipos.Add(new Tipo(idTipo, nombreTipo, procesos));
                }

                secciones.Add(new Seccion(idSeccion, nombreSeccion, tipos));
            }

            return secciones;
        }
    }

    /// <summary>
    /// Anota en qué padre apareció el id; si ya había aparecido, interrumpe nombrando los dos lugares,
    /// porque no hay forma de saber a cuál pertenece (RF-34).
    /// </summary>
    private static void Registrar(Dictionary<int, int> padreDeCadaId, int id, int idPadre, string elDato, string elPadre)
    {
        if (!padreDeCadaId.TryAdd(id, idPadre))
        {
            throw new IngestaInterrumpidaException(
                $"El recurso {Recurso} trae dos veces {elDato} {id}: en {elPadre} {padreDeCadaId[id]} y en {elPadre} {idPadre}.");
        }
    }

    private static (int Id, string Nombre) IdYNombre(JsonElement elemento, string deQue)
    {
        var id = Entero(Propiedad(elemento, "id", deQue), $"el id de {deQue}");
        var nombre = Texto(Propiedad(elemento, "name", $"{deQue} ({id})"), $"el nombre de {deQue} ({id})");
        return (id, nombre);
    }

    private static JsonElement.ArrayEnumerator Arreglo(JsonElement elemento, string que) =>
        elemento.ValueKind == JsonValueKind.Array
            ? elemento.EnumerateArray()
            : throw Forma($"{que} no es un arreglo");

    private static JsonElement Propiedad(JsonElement elemento, string nombre, string deQue) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(nombre, out var valor)
            ? valor
            : throw Forma($"falta \"{nombre}\" en {deQue}");

    private static int Entero(JsonElement elemento, string que) =>
        elemento.ValueKind == JsonValueKind.Number && elemento.TryGetInt32(out var valor)
            ? valor
            : throw Forma($"{que} no es un número entero");

    private static string Texto(JsonElement elemento, string que) =>
        elemento.ValueKind == JsonValueKind.String
            ? elemento.GetString()!
            : throw Forma($"{que} no es un texto");

    private static IngestaInterrumpidaException Forma(string detalle) =>
        new($"El recurso {Recurso} no tiene la forma esperada: {detalle}.");
}
