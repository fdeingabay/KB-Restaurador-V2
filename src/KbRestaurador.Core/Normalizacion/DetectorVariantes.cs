using System.Text;

namespace KbRestaurador.Core.Normalizacion;

/// <summary>
/// Detecta, dentro de una faceta, los grupos de valores que pueden ser variantes de un mismo valor
/// (RF-09). Solo propone: no fusiona ni cambia ningún texto; eso lo decide el restaurador (RF-10).
/// </summary>
public static class DetectorVariantes
{
    /// <summary>Distancia de Levenshtein máxima entre dos variantes (RF-09).</summary>
    private const int DistanciaMaxima = 2;

    /// <summary>
    /// Agrupa los valores de una faceta. Dos valores son vecinos si coinciden ignorando mayúsculas
    /// y todos los espacios, o si su distancia de Levenshtein es de 2 o menos; un grupo reúne todos
    /// los valores conectados por esa relación. Devuelve solo los grupos de dos o más valores, en
    /// el orden de la primera aparición y con cada valor tal como vino.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> Agrupar(IEnumerable<string> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);

        var distintos = valores.Distinct(StringComparer.Ordinal).ToArray();
        var claves = Array.ConvertAll(distintos, Clave);

        // Unión-búsqueda: cada valor apunta a un representante de su grupo.
        var padre = new int[distintos.Length];
        for (var i = 0; i < padre.Length; i++)
        {
            padre[i] = i;
        }

        for (var i = 0; i < distintos.Length; i++)
        {
            for (var j = i + 1; j < distintos.Length; j++)
            {
                if (claves[i] == claves[j] || DistanciaHasta(distintos[i], distintos[j], DistanciaMaxima) <= DistanciaMaxima)
                {
                    Unir(padre, i, j);
                }
            }
        }

        // GroupBy conserva el orden de la primera aparición, tanto de los grupos como de sus valores.
        return Enumerable.Range(0, distintos.Length)
            .GroupBy(i => Raiz(padre, i))
            .Where(g => g.Count() > 1)
            .Select(g => (IReadOnlyList<string>)g.Select(i => distintos[i]).ToArray())
            .ToArray();
    }

    /// <summary>El valor sin espacios y en mayúsculas, para la coincidencia de RF-09.</summary>
    private static string Clave(string valor)
    {
        var sb = new StringBuilder(valor.Length);
        foreach (var c in valor)
        {
            if (!char.IsWhiteSpace(c))
            {
                sb.Append(char.ToUpperInvariant(c));
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// La distancia de Levenshtein entre <paramref name="a"/> y <paramref name="b"/>, o
    /// <paramref name="tope"/> + 1 si ya se sabe que la supera.
    /// </summary>
    private static int DistanciaHasta(string a, string b, int tope)
    {
        if (Math.Abs(a.Length - b.Length) > tope)
        {
            return tope + 1;
        }

        var anterior = new int[b.Length + 1];
        var actual = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            anterior[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            actual[0] = i;
            var minimoFila = actual[0];
            for (var j = 1; j <= b.Length; j++)
            {
                var sustitucion = anterior[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                actual[j] = Math.Min(sustitucion, Math.Min(anterior[j], actual[j - 1]) + 1);
                minimoFila = Math.Min(minimoFila, actual[j]);
            }

            if (minimoFila > tope)
            {
                return tope + 1;
            }

            (anterior, actual) = (actual, anterior);
        }

        return anterior[b.Length];
    }

    private static int Raiz(int[] padre, int i)
    {
        while (padre[i] != i)
        {
            padre[i] = padre[padre[i]];
            i = padre[i];
        }

        return i;
    }

    private static void Unir(int[] padre, int i, int j)
    {
        var ri = Raiz(padre, i);
        var rj = Raiz(padre, j);
        if (ri != rj)
        {
            padre[Math.Max(ri, rj)] = Math.Min(ri, rj);
        }
    }
}
