using KbRestaurador.Core.Datos;
using Microsoft.Data.Sqlite;

namespace KbRestaurador.Core.Normalizacion;

/// <summary>
/// Las decisiones del restaurador sobre los grupos de variantes (RF-10, RF-11) y los términos en
/// español de los canónicos (RF-12).
/// </summary>
/// <remarks>
/// Los valores se identifican por faceta y texto, tal como vienen en la matriz y con comparación
/// ordinal. Cada decisión se guarda en su propia transacción (RNF-05) y es definitiva: un valor ya
/// arbitrado no se vuelve a arbitrar.
/// </remarks>
public sealed class Variantes
{
    private readonly BaseDeDatos _bd;

    public Variantes(BaseDeDatos bd)
    {
        ArgumentNullException.ThrowIfNull(bd);
        _bd = bd;
    }

    /// <summary>
    /// Registra <paramref name="canonico"/> como término canónico del grupo y los valores de
    /// <paramref name="alias"/> como sus alias (RF-11). Los demás valores del grupo quedan como
    /// distintos (RF-10).
    /// </summary>
    /// <exception cref="ArgumentException">
    /// El grupo tiene menos de dos valores o alguno repetido, el canónico no está en el grupo, o
    /// algún alias está repetido, fuera del grupo o es el canónico.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Algún valor del grupo ya fue arbitrado, o algún alias tiene término en español.
    /// </exception>
    public void Resolver(string faceta, IReadOnlyCollection<string> grupo, string canonico, IReadOnlyCollection<string> alias)
    {
        ArgumentNullException.ThrowIfNull(faceta);
        ArgumentNullException.ThrowIfNull(canonico);
        ArgumentNullException.ThrowIfNull(alias);
        var valores = ValidarGrupo(grupo);

        if (!valores.Contains(canonico))
        {
            throw new ArgumentException($"El canónico '{canonico}' no está en el grupo.", nameof(canonico));
        }

        var marcados = new HashSet<string>(StringComparer.Ordinal);
        foreach (var valor in alias)
        {
            ArgumentNullException.ThrowIfNull(valor, nameof(alias));
            if (!marcados.Add(valor))
            {
                throw new ArgumentException($"El alias '{valor}' está repetido.", nameof(alias));
            }

            if (!valores.Contains(valor))
            {
                throw new ArgumentException($"El alias '{valor}' no está en el grupo.", nameof(alias));
            }

            if (valor == canonico)
            {
                throw new ArgumentException($"'{valor}' no puede ser alias de sí mismo.", nameof(alias));
            }
        }

        _bd.EnTransaccion((conexion, transaccion) =>
        {
            ExigirSinArbitrar(conexion, transaccion, faceta, grupo);

            foreach (var valor in marcados)
            {
                if (LeerTermino(conexion, transaccion, faceta, valor) is not null)
                {
                    throw new InvalidOperationException(
                        $"'{valor}' tiene término en español: hay que borrarlo antes de marcarlo como alias.");
                }
            }

            // El canónico va primero: los alias lo referencian.
            InsertarDecision(conexion, transaccion, faceta, canonico, canonico);
            foreach (var valor in grupo.Where(v => v != canonico))
            {
                InsertarDecision(conexion, transaccion, faceta, valor, marcados.Contains(valor) ? canonico : valor);
            }
        });
    }

    /// <summary>Rechaza el grupo: todos sus valores quedan como distintos (RF-10).</summary>
    /// <exception cref="ArgumentException">El grupo tiene menos de dos valores o alguno repetido.</exception>
    /// <exception cref="InvalidOperationException">Algún valor del grupo ya fue arbitrado.</exception>
    public void Rechazar(string faceta, IReadOnlyCollection<string> grupo)
    {
        ArgumentNullException.ThrowIfNull(faceta);
        ValidarGrupo(grupo);

        _bd.EnTransaccion((conexion, transaccion) =>
        {
            ExigirSinArbitrar(conexion, transaccion, faceta, grupo);
            foreach (var valor in grupo)
            {
                InsertarDecision(conexion, transaccion, faceta, valor, valor);
            }
        });
    }

    /// <summary>Si todos los valores del grupo ya fueron arbitrados.</summary>
    public bool EstaResuelto(string faceta, IReadOnlyCollection<string> grupo)
    {
        ArgumentNullException.ThrowIfNull(faceta);
        ArgumentNullException.ThrowIfNull(grupo);

        using var conexion = _bd.AbrirConexion();
        return grupo.All(valor => LeerCanonico(conexion, null, faceta, valor) is not null);
    }

    /// <summary>El canónico del que <paramref name="valor"/> es alias; si no es alias, el valor mismo.</summary>
    public string Canonico(string faceta, string valor)
    {
        ArgumentNullException.ThrowIfNull(faceta);
        ArgumentNullException.ThrowIfNull(valor);

        using var conexion = _bd.AbrirConexion();
        return LeerCanonico(conexion, null, faceta, valor) ?? valor;
    }

    /// <summary>
    /// Carga o modifica el término en español de un canónico (RF-12), tal como se escribió;
    /// con <c>null</c> lo borra.
    /// </summary>
    /// <exception cref="ArgumentException">El término está vacío o tiene solo espacios.</exception>
    /// <exception cref="InvalidOperationException">El valor es alias de otro.</exception>
    public void FijarTerminoEspanol(string faceta, string valor, string? termino)
    {
        ArgumentNullException.ThrowIfNull(faceta);
        ArgumentNullException.ThrowIfNull(valor);
        if (termino is not null && string.IsNullOrWhiteSpace(termino))
        {
            throw new ArgumentException("El término en español no puede quedar en blanco.", nameof(termino));
        }

        _bd.EnTransaccion((conexion, transaccion) =>
        {
            if (termino is null)
            {
                using var borrar = Comando(conexion, transaccion,
                    "DELETE FROM termino_espanol WHERE faceta = $faceta AND valor = $valor;");
                borrar.Parameters.AddWithValue("$faceta", faceta);
                borrar.Parameters.AddWithValue("$valor", valor);
                borrar.ExecuteNonQuery();
                return;
            }

            var canonico = LeerCanonico(conexion, transaccion, faceta, valor);
            if (canonico is not null && canonico != valor)
            {
                throw new InvalidOperationException(
                    $"'{valor}' es alias de '{canonico}': el término en español va en el canónico.");
            }

            using var guardar = Comando(conexion, transaccion,
                """
                INSERT INTO termino_espanol (faceta, valor, termino) VALUES ($faceta, $valor, $termino)
                ON CONFLICT (faceta, valor) DO UPDATE SET termino = excluded.termino;
                """);
            guardar.Parameters.AddWithValue("$faceta", faceta);
            guardar.Parameters.AddWithValue("$valor", valor);
            guardar.Parameters.AddWithValue("$termino", termino);
            guardar.ExecuteNonQuery();
        });
    }

    /// <summary>El término en español del valor, o <c>null</c> si no se cargó.</summary>
    public string? TerminoEspanol(string faceta, string valor)
    {
        ArgumentNullException.ThrowIfNull(faceta);
        ArgumentNullException.ThrowIfNull(valor);

        using var conexion = _bd.AbrirConexion();
        return LeerTermino(conexion, null, faceta, valor);
    }

    /// <summary>Los valores del grupo, si tiene dos o más y ninguno repetido.</summary>
    private static HashSet<string> ValidarGrupo(IReadOnlyCollection<string> grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);

        var valores = new HashSet<string>(StringComparer.Ordinal);
        foreach (var valor in grupo)
        {
            ArgumentNullException.ThrowIfNull(valor, nameof(grupo));
            if (!valores.Add(valor))
            {
                throw new ArgumentException($"El valor '{valor}' está repetido en el grupo.", nameof(grupo));
            }
        }

        if (valores.Count < 2)
        {
            throw new ArgumentException("Un grupo de variantes tiene al menos dos valores.", nameof(grupo));
        }

        return valores;
    }

    private static void ExigirSinArbitrar(SqliteConnection conexion, SqliteTransaction transaccion, string faceta, IEnumerable<string> grupo)
    {
        foreach (var valor in grupo)
        {
            if (LeerCanonico(conexion, transaccion, faceta, valor) is not null)
            {
                throw new InvalidOperationException(
                    $"'{valor}' ya fue arbitrado en la faceta '{faceta}': la decisión es definitiva.");
            }
        }
    }

    private static void InsertarDecision(SqliteConnection conexion, SqliteTransaction transaccion, string faceta, string valor, string canonico)
    {
        using var comando = Comando(conexion, transaccion,
            "INSERT INTO decision_variante (faceta, valor, canonico) VALUES ($faceta, $valor, $canonico);");
        comando.Parameters.AddWithValue("$faceta", faceta);
        comando.Parameters.AddWithValue("$valor", valor);
        comando.Parameters.AddWithValue("$canonico", canonico);
        comando.ExecuteNonQuery();
    }

    private static string? LeerCanonico(SqliteConnection conexion, SqliteTransaction? transaccion, string faceta, string valor)
    {
        using var comando = Comando(conexion, transaccion,
            "SELECT canonico FROM decision_variante WHERE faceta = $faceta AND valor = $valor;");
        comando.Parameters.AddWithValue("$faceta", faceta);
        comando.Parameters.AddWithValue("$valor", valor);
        return (string?)comando.ExecuteScalar();
    }

    private static string? LeerTermino(SqliteConnection conexion, SqliteTransaction? transaccion, string faceta, string valor)
    {
        using var comando = Comando(conexion, transaccion,
            "SELECT termino FROM termino_espanol WHERE faceta = $faceta AND valor = $valor;");
        comando.Parameters.AddWithValue("$faceta", faceta);
        comando.Parameters.AddWithValue("$valor", valor);
        return (string?)comando.ExecuteScalar();
    }

    private static SqliteCommand Comando(SqliteConnection conexion, SqliteTransaction? transaccion, string sql)
    {
        var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = sql;
        return comando;
    }
}
