using System.Diagnostics;
using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Validacion;
using Xunit.Abstractions;

namespace KbRestaurador.Core.Tests.Rendimiento;

/// <summary>
/// AC-49 (RNF-08) en el núcleo: con la base completa, buscar un proceso, abrir su ficha y guardar una
/// afirmación responden en menos de 500 ms p95. Cada operación hace lo mismo que la interfaz: la búsqueda
/// filtra la lista que ya está en memoria; abrir la ficha la lee y la registra como la última; guardar
/// clasifica el par y vuelve a leer la cobertura de la lista. La medición en el <c>.exe</c> es aparte.
/// </summary>
public sealed class RendimientoTests(BaseCompleta baseCompleta, ITestOutputHelper salida) : IClassFixture<BaseCompleta>
{
    private const int Veces = 100;

    private static readonly TimeSpan Limite = TimeSpan.FromMilliseconds(500);

    private static readonly string?[] Fragmentos = ["", "s", "si", "silver", "PRINT", "gelatin", "zz"];

    [Fact]
    public void La_base_tiene_todos_los_pares_clasificados_y_al_menos_20_obras()
    {
        var bd = baseCompleta.Bd;

        Assert.Equal(42 * 30, baseCompleta.Procesos.Sum(p => Afirmaciones.Leer(bd, p.Id).Count));
        Assert.True(ConjuntoControl.Leer(bd).Count >= 20);
    }

    [Fact]
    public void Buscar_un_proceso_responde_en_menos_de_500_ms_p95()
    {
        var acervo = Acervo.Leer(baseCompleta.Bd);

        var p95 = P95("buscar", vuelta =>
        {
            var filtro = new FiltroProcesos(vuelta % 2 == 0, Fragmentos[vuelta % Fragmentos.Length]);
            _ = baseCompleta.Procesos.Count(p => filtro.Incluye(p, acervo));
        });

        Assert.True(p95 < Limite, $"p95 = {p95.TotalMilliseconds:F1} ms");
    }

    [Fact]
    public void Abrir_una_ficha_responde_en_menos_de_500_ms_p95()
    {
        var bd = baseCompleta.Bd;

        var p95 = P95("abrir la ficha", vuelta =>
        {
            var proceso = baseCompleta.Procesos[vuelta % baseCompleta.Procesos.Count].Id;
            _ = FichaProceso.Leer(bd, proceso);
            UltimaFicha.Registrar(bd, proceso);
        });

        Assert.True(p95 < Limite, $"p95 = {p95.TotalMilliseconds:F1} ms");
    }

    [Fact]
    public void Guardar_una_afirmacion_responde_en_menos_de_500_ms_p95()
    {
        var bd = baseCompleta.Bd;

        var p95 = P95("guardar una afirmación", vuelta =>
        {
            var proceso = baseCompleta.Procesos[vuelta % baseCompleta.Procesos.Count].Id;
            var valor = baseCompleta.Valores[vuelta * 7 % baseCompleta.Valores.Count];
            // Reclasifica un par ya clasificado: la base sigue completa.
            BaseCompleta.Clasificar(bd, proceso, valor, vuelta + 1);
            _ = Cobertura.Leer(bd);
        });

        Assert.True(p95 < Limite, $"p95 = {p95.TotalMilliseconds:F1} ms");
    }

    /// <summary>
    /// Corre la operación <see cref="Veces"/> veces (la primera incluida) y devuelve el percentil 95 de
    /// sus duraciones.
    /// </summary>
    private TimeSpan P95(string operacion, Action<int> accion)
    {
        var tiempos = new List<TimeSpan>(Veces);
        for (var vuelta = 0; vuelta < Veces; vuelta++)
        {
            var reloj = Stopwatch.StartNew();
            accion(vuelta);
            tiempos.Add(reloj.Elapsed);
        }

        tiempos.Sort();
        var p95 = tiempos[(int)Math.Ceiling(0.95 * Veces) - 1];
        salida.WriteLine(
            $"{operacion}: p95 {p95.TotalMilliseconds:F1} ms, máximo {tiempos[^1].TotalMilliseconds:F1} ms ({Veces} veces)");
        return p95;
    }
}
