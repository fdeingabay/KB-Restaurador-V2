using System.Text.Json;
using KbRestaurador.Core.Datos;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Ingesta;

/// <summary>Un valor de faceta registrado, con el id y el nombre tal como vienen del Atlas.</summary>
public sealed record ValorRegistrado(int Id, string Nombre);

/// <summary>Una faceta registrada, con el id y el nombre del Atlas y sus valores.</summary>
public sealed record FacetaRegistrada(int Id, string Nombre, IReadOnlyList<ValorRegistrado> Valores);

/// <summary>
/// Carga el recurso <c>api/images/filters</c> (RF-01): registra cada faceta y cada valor con su id y
/// su nombre, sin corregir nada, vinculados a la instantánea (RF-05). <c>Unknown</c> se registra
/// como cualquier otro valor (RF-33).
/// </summary>
/// <remarks>
/// Forma del recurso: un arreglo de secciones (las vistas), cada una con <c>types</c> (las facetas),
/// cada una con <c>items</c> (los valores). Los demás campos se ignoran.
/// </remarks>
public static class CargaFiltros
{
    private const string Recurso = "filters";

    /// <summary>
    /// Registra las facetas y los valores del recurso, todo en una transacción. Si el recurso trae una
    /// faceta que no está en <see cref="TablaFacetas"/>, repite el id de una faceta o de un valor, o no
    /// tiene la forma esperada, lanza
    /// <see cref="IngestaInterrumpidaException"/> y no registra nada (RF-34).
    /// </summary>
    public static void Cargar(BaseDeDatos bd, Instantanea instantanea, byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(instantanea);
        ArgumentNullException.ThrowIfNull(contenido);

        // Se lee y se valida todo antes de escribir: un recurso que no cierra no deja nada a medias.
        var facetas = Interpretar(contenido);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            using var insertarFaceta = conexion.CreateCommand();
            insertarFaceta.Transaction = transaccion;
            insertarFaceta.CommandText = "INSERT INTO faceta (id, instantanea_id, nombre) VALUES ($id, $instantanea, $nombre);";
            var idFaceta = insertarFaceta.Parameters.Add("$id", SqliteType.Integer);
            insertarFaceta.Parameters.AddWithValue("$instantanea", instantanea.Id);
            var nombreFaceta = insertarFaceta.Parameters.Add("$nombre", SqliteType.Text);

            using var insertarValor = conexion.CreateCommand();
            insertarValor.Transaction = transaccion;
            insertarValor.CommandText =
                "INSERT INTO valor (id, instantanea_id, faceta_id, nombre) VALUES ($id, $instantanea, $faceta, $nombre);";
            var idValor = insertarValor.Parameters.Add("$id", SqliteType.Integer);
            insertarValor.Parameters.AddWithValue("$instantanea", instantanea.Id);
            var facetaDelValor = insertarValor.Parameters.Add("$faceta", SqliteType.Integer);
            var nombreValor = insertarValor.Parameters.Add("$nombre", SqliteType.Text);

            foreach (var faceta in facetas)
            {
                idFaceta.Value = faceta.Id;
                nombreFaceta.Value = faceta.Nombre;
                insertarFaceta.ExecuteNonQuery();

                foreach (var valor in faceta.Valores)
                {
                    idValor.Value = valor.Id;
                    facetaDelValor.Value = faceta.Id;
                    nombreValor.Value = valor.Nombre;
                    insertarValor.ExecuteNonQuery();
                }
            }
        });
    }

    /// <summary>Las facetas registradas con sus valores, ordenadas por id.</summary>
    public static IReadOnlyList<FacetaRegistrada> Leer(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var comando = conexion.CreateCommand();
        comando.CommandText =
            "SELECT f.id, f.nombre, v.id, v.nombre FROM faceta f LEFT JOIN valor v ON v.faceta_id = f.id " +
            "ORDER BY f.id, v.id;";
        using var lector = comando.ExecuteReader();

        var facetas = new List<FacetaRegistrada>();
        List<ValorRegistrado>? valores = null;
        while (lector.Read())
        {
            var id = lector.GetInt32(0);
            if (facetas.Count == 0 || facetas[^1].Id != id)
            {
                valores = [];
                facetas.Add(new FacetaRegistrada(id, lector.GetString(1), valores));
            }

            if (!lector.IsDBNull(2))
            {
                valores!.Add(new ValorRegistrado(lector.GetInt32(2), lector.GetString(3)));
            }
        }

        return facetas;
    }

    private static List<FacetaRegistrada> Interpretar(byte[] contenido)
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
            var seccionDeCadaFaceta = new Dictionary<int, int>();
            var facetaDeCadaValor = new Dictionary<int, int>();

            var facetas = new List<FacetaRegistrada>();
            foreach (var seccion in Arreglo(documento.RootElement, "el recurso"))
            {
                var idSeccion = Entero(Propiedad(seccion, "id", "una sección"), "el id de una sección");
                foreach (var tipo in Arreglo(Propiedad(seccion, "types", "una sección"), "types de una sección"))
                {
                    var id = Entero(Propiedad(tipo, "id", "una faceta"), "el id de una faceta");
                    var nombre = Texto(Propiedad(tipo, "name", $"la faceta {id}"), $"el nombre de la faceta {id}");
                    if (TablaFacetas.Buscar(id) is null)
                    {
                        throw new IngestaInterrumpidaException(
                            $"El recurso {Recurso} trae la faceta {id} \"{nombre}\", que no está en la tabla de facetas conocidas (RF-13).");
                    }

                    Registrar(seccionDeCadaFaceta, id, idSeccion, "la faceta", "la sección");
                    var valores = new List<ValorRegistrado>();
                    foreach (var item in Arreglo(Propiedad(tipo, "items", $"la faceta {id}"), $"los valores de la faceta {id}"))
                    {
                        var idValor = Entero(Propiedad(item, "id", $"un valor de la faceta {id}"), $"el id de un valor de la faceta {id}");
                        var nombreValor = Texto(
                            Propiedad(item, "name", $"el valor {idValor}"), $"el nombre del valor {idValor}");
                        Registrar(facetaDeCadaValor, idValor, id, "el valor", "la faceta");
                        valores.Add(new ValorRegistrado(idValor, nombreValor));
                    }

                    facetas.Add(new FacetaRegistrada(id, nombre, valores));
                }
            }

            return facetas;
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
            var donde = padreDeCadaId[id] == idPadre
                ? $" en {elPadre} {idPadre}"
                : $": en {elPadre} {padreDeCadaId[id]} y en {elPadre} {idPadre}";
            throw new IngestaInterrumpidaException($"El recurso {Recurso} trae dos veces {elDato} {id}{donde}.");
        }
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
