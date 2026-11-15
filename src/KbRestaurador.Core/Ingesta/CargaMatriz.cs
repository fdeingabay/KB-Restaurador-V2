using System.Text.Json;
using KbRestaurador.Core.Datos;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Ingesta;

/// <summary>
/// Carga cada recurso <c>api/images/process-search?items=&lt;id del valor&gt;</c> (RF-03): registra qué
/// especímenes tienen el valor, vinculados a la instantánea (RF-05). <c>Unknown</c> se registra como
/// cualquier otro valor (RF-33).
/// </summary>
/// <remarks>
/// Forma del recurso: el mismo árbol que <c>sections/with-relations</c>, recortado a los especímenes que
/// tienen el valor (secciones → <c>image_types</c> → <c>images</c> → <c>subtypes</c>). Se leen solo los
/// ids de los procesos y de los especímenes; los demás campos se ignoran. Requiere que ya estén cargados
/// <see cref="CargaFiltros"/> y <see cref="CargaCatalogo"/>.
/// </remarks>
public static class CargaMatriz
{
    private const string Recurso = "process-search";

    private sealed record Aparicion(int IdEspecimen, int IdProceso);

    /// <summary>
    /// Registra los especímenes que tienen el valor, todo en una transacción. Si el valor no está
    /// registrado, si el recurso nombra un espécimen que no está en el catálogo o bajo otro proceso que el
    /// del catálogo, si repite un espécimen o si no tiene la forma esperada, lanza
    /// <see cref="IngestaInterrumpidaException"/> y no registra nada (RF-34).
    /// </summary>
    public static void Cargar(BaseDeDatos bd, Instantanea instantanea, int idValor, byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(bd);
        ArgumentNullException.ThrowIfNull(instantanea);
        ArgumentNullException.ThrowIfNull(contenido);

        // Se lee y se valida todo antes de escribir: un recurso que no cierra no deja nada a medias.
        var apariciones = Interpretar(idValor, contenido);

        bd.EnTransaccion((conexion, transaccion) =>
        {
            Validar(conexion, transaccion, idValor, apariciones);

            using var insertar = conexion.CreateCommand();
            insertar.Transaction = transaccion;
            insertar.CommandText =
                "INSERT INTO matriz (valor_id, especimen_id, instantanea_id) VALUES ($valor, $especimen, $instantanea);";
            insertar.Parameters.AddWithValue("$valor", idValor);
            var especimen = insertar.Parameters.Add("$especimen", SqliteType.Integer);
            insertar.Parameters.AddWithValue("$instantanea", instantanea.Id);
            foreach (var aparicion in apariciones)
            {
                especimen.Value = aparicion.IdEspecimen;
                insertar.ExecuteNonQuery();
            }
        });
    }

    /// <summary>Los ids de los especímenes registrados con el valor, ordenados.</summary>
    public static IReadOnlyList<int> EspecimenesConValor(BaseDeDatos bd, int idValor)
    {
        ArgumentNullException.ThrowIfNull(bd);

        using var conexion = bd.AbrirConexion();
        using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT especimen_id FROM matriz WHERE valor_id = $valor ORDER BY especimen_id;";
        comando.Parameters.AddWithValue("$valor", idValor);
        using var lector = comando.ExecuteReader();

        var especimenes = new List<int>();
        while (lector.Read())
        {
            especimenes.Add(lector.GetInt32(0));
        }

        return especimenes;
    }

    /// <summary>
    /// Contrasta el recurso con lo ya registrado: el valor tiene que estar en <c>filters</c> y cada
    /// espécimen en el catálogo, bajo el mismo proceso (RF-34).
    /// </summary>
    private static void Validar(
        SqliteConnection conexion, SqliteTransaction transaccion, int idValor, List<Aparicion> apariciones)
    {
        using (var valor = conexion.CreateCommand())
        {
            valor.Transaction = transaccion;
            valor.CommandText = "SELECT count(*) FROM valor WHERE id = $valor;";
            valor.Parameters.AddWithValue("$valor", idValor);
            if ((long)valor.ExecuteScalar()! == 0)
            {
                throw new IngestaInterrumpidaException(
                    $"El recurso {Recurso} es del valor {idValor}, que no está entre los valores de filters.");
            }
        }

        using var proceso = conexion.CreateCommand();
        proceso.Transaction = transaccion;
        proceso.CommandText = "SELECT proceso_id FROM especimen WHERE id = $especimen;";
        var especimen = proceso.Parameters.Add("$especimen", SqliteType.Integer);
        foreach (var aparicion in apariciones)
        {
            especimen.Value = aparicion.IdEspecimen;
            switch (proceso.ExecuteScalar())
            {
                case null:
                    throw new IngestaInterrumpidaException(
                        $"El recurso {Recurso} del valor {idValor} nombra el espécimen {aparicion.IdEspecimen} " +
                        $"(en el proceso {aparicion.IdProceso}), que no está en el catálogo.");
                case long idProceso when idProceso != aparicion.IdProceso:
                    throw new IngestaInterrumpidaException(
                        $"El recurso {Recurso} del valor {idValor} pone el espécimen {aparicion.IdEspecimen} " +
                        $"en el proceso {aparicion.IdProceso}, pero el catálogo lo tiene en el proceso {idProceso}.");
            }
        }
    }

    private static List<Aparicion> Interpretar(int idValor, byte[] contenido)
    {
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(contenido);
        }
        catch (JsonException error)
        {
            throw new IngestaInterrumpidaException(
                $"El recurso {Recurso} del valor {idValor} no es JSON válido: {error.Message}", error);
        }

        using (documento)
        {
            // En qué proceso apareció cada espécimen, para interrumpir si se repite (RF-34).
            var procesoDeCadaEspecimen = new Dictionary<int, int>();
            var apariciones = new List<Aparicion>();
            foreach (var seccion in Arreglo(idValor, documento.RootElement, "el recurso"))
            {
                var idSeccion = Entero(idValor, Propiedad(idValor, seccion, "id", "una sección"), "el id de una sección");
                foreach (var tipo in Arreglo(
                    idValor, Propiedad(idValor, seccion, "image_types", $"la sección {idSeccion}"),
                    $"los tipos de la sección {idSeccion}"))
                {
                    var idTipo = Entero(
                        idValor, Propiedad(idValor, tipo, "id", $"un tipo de la sección {idSeccion}"),
                        $"el id de un tipo de la sección {idSeccion}");
                    foreach (var elementoProceso in Arreglo(
                        idValor, Propiedad(idValor, tipo, "images", $"el tipo {idTipo}"), $"los procesos del tipo {idTipo}"))
                    {
                        var idProceso = Entero(
                            idValor, Propiedad(idValor, elementoProceso, "id", $"un proceso del tipo {idTipo}"),
                            $"el id de un proceso del tipo {idTipo}");
                        foreach (var elementoEspecimen in Arreglo(
                            idValor, Propiedad(idValor, elementoProceso, "subtypes", $"el proceso {idProceso}"),
                            $"los especímenes del proceso {idProceso}"))
                        {
                            var idEspecimen = Entero(
                                idValor, Propiedad(idValor, elementoEspecimen, "id", $"un espécimen del proceso {idProceso}"),
                                $"el id de un espécimen del proceso {idProceso}");
                            if (!procesoDeCadaEspecimen.TryAdd(idEspecimen, idProceso))
                            {
                                var previo = procesoDeCadaEspecimen[idEspecimen];
                                var donde = previo == idProceso
                                    ? $" en el proceso {idProceso}"
                                    : $": en el proceso {previo} y en el proceso {idProceso}";
                                throw new IngestaInterrumpidaException(
                                    $"El recurso {Recurso} del valor {idValor} trae dos veces el espécimen {idEspecimen}{donde}.");
                            }

                            apariciones.Add(new Aparicion(idEspecimen, idProceso));
                        }
                    }
                }
            }

            return apariciones;
        }
    }

    private static JsonElement.ArrayEnumerator Arreglo(int idValor, JsonElement elemento, string que) =>
        elemento.ValueKind == JsonValueKind.Array
            ? elemento.EnumerateArray()
            : throw Forma(idValor, $"{que} no es un arreglo");

    private static JsonElement Propiedad(int idValor, JsonElement elemento, string nombre, string deQue) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(nombre, out var valor)
            ? valor
            : throw Forma(idValor, $"falta \"{nombre}\" en {deQue}");

    private static int Entero(int idValor, JsonElement elemento, string que) =>
        elemento.ValueKind == JsonValueKind.Number && elemento.TryGetInt32(out var valor)
            ? valor
            : throw Forma(idValor, $"{que} no es un número entero");

    private static IngestaInterrumpidaException Forma(int idValor, string detalle) =>
        new($"El recurso {Recurso} del valor {idValor} no tiene la forma esperada: {detalle}.");
}
