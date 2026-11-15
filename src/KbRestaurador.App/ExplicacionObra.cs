using System.Text;
using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Validacion;

namespace KbRestaurador.App;

/// <summary>Una obra en el reporte de una ejecución, con su resultado y su explicación (RF-29, RF-30).</summary>
public sealed record FilaResultado(string Titulo, string Proceso, string Resultado, string Explicacion);

/// <summary>Una fila del resumen de RF-31.</summary>
public sealed record FilaResumen(string Resultado, int Cantidad, string Porcentaje);

/// <summary>
/// Arma el texto de un resultado de RF-29: los valores observados, los candidatos en orden con sus típicos
/// y posibles, y los descartados con cada afirmación excluyente que los descartó y su fuente (RF-30).
/// </summary>
public static class ExplicacionObra
{
    public static string Nombre(ResultadoControl resultado) => resultado switch
    {
        ResultadoControl.MismoProceso => "Mismo proceso",
        ResultadoControl.CandidatosQueLoContienen => "Candidatos que lo contienen",
        ResultadoControl.Incompatible => "Incompatible",
        _ => resultado.ToString(),
    };

    public static string Armar(
        ResultadoDeObra resultado, Func<int, string> nombreProceso, VocabularioObras vocabulario)
    {
        var obra = resultado.Obra;
        var texto = new StringBuilder();
        texto.AppendLine($"Obra {obra.Id}, dictaminada como {nombreProceso(obra.IdProceso)}.");
        texto.AppendLine($"Resultado: {Nombre(resultado.Resultado)}.");
        texto.AppendLine($"Valores observados: {vocabulario.Resumen(obra.IdsValores)}");
        texto.AppendLine();

        texto.AppendLine($"Candidatos, en orden ({resultado.Candidatos.Count}):");
        if (resultado.Candidatos.Count == 0)
        {
            texto.AppendLine("  Ningún proceso quedó como candidato: todos fueron descartados.");
        }

        foreach (var candidato in resultado.Candidatos)
        {
            var marca = candidato.IdProceso == obra.IdProceso ? "   ← dictaminado" : "";
            texto.AppendLine($"  {candidato.Puesto}. {nombreProceso(candidato.IdProceso)}{marca}");
            texto.AppendLine($"     Típicos ({candidato.Tipicos.Count}): {Lista(candidato.Tipicos, vocabulario)}");
            texto.AppendLine($"     Posibles ({candidato.Posibles.Count}): {Lista(candidato.Posibles, vocabulario)}");
        }

        texto.AppendLine();
        texto.AppendLine($"Descartados ({resultado.Descartados.Count}):");
        if (resultado.Descartados.Count == 0)
        {
            texto.AppendLine("  Ninguno.");
        }

        foreach (var descartado in resultado.Descartados)
        {
            var marca = descartado.IdProceso == obra.IdProceso ? "   ← dictaminado" : "";
            texto.AppendLine($"  {nombreProceso(descartado.IdProceso)}{marca}");
            foreach (var afirmacion in descartado.Excluyentes)
            {
                texto.AppendLine($"     Excluyente: {vocabulario.Valor(afirmacion.IdValor)}");
                texto.AppendLine($"       Fuente: {Fuente(afirmacion.Fuente)}");
            }
        }

        return texto.ToString();
    }

    private static string Lista(IReadOnlyList<int> valores, VocabularioObras vocabulario) =>
        valores.Count == 0 ? "ninguno" : string.Join(" · ", valores.Select(vocabulario.Valor));

    private static string Fuente(Fuente fuente) => fuente switch
    {
        FuenteAtlas atlas => $"Atlas (instantánea {atlas.IdInstantanea}), {atlas.Url.AbsoluteUri}",
        FuenteCriterio { Justificacion: null } => "criterio del restaurador, sin justificación",
        FuenteCriterio criterio => $"criterio del restaurador: {criterio.Justificacion}",
        _ => fuente.ToString(),
    };
}
