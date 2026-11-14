using KbRestaurador.Core.Normalizacion;

namespace KbRestaurador.Core.Tests.Normalizacion;

public sealed class DetectorVariantesTests
{
    [Fact]
    public void Cada_par_de_variantes_queda_en_un_mismo_grupo_sin_fusionarse()
    {
        // AC-10: los grupos son propuestas; cada valor conserva su texto original.
        var grupos = DetectorVariantes.Agrupar(
            ["Brown", "black", "Applied Color", "Brwon", "Black", "Applied color"]);

        Assert.Equal(
            [
                ["Brown", "Brwon"],
                ["black", "Black"],
                ["Applied Color", "Applied color"],
            ],
            grupos);
    }

    [Fact]
    public void Los_grupos_encadenados_se_unen_aunque_los_extremos_esten_lejos()
    {
        // AC-13: abcdef ≈ abcdxy (2) y abcdxy ≈ abwzxy (2), pero abcdef y abwzxy están a 4.
        var grupos = DetectorVariantes.Agrupar(["abcdef", "abwzxy", "abcdxy"]);

        Assert.Equal([["abcdef", "abwzxy", "abcdxy"]], grupos);
    }

    [Fact]
    public void Coinciden_si_solo_difieren_en_mayusculas_aunque_esten_lejos()
    {
        // Distancia de Levenshtein 12: los agrupa la regla de mayúsculas, no la de distancia.
        var grupos = DetectorVariantes.Agrupar(["APPLIED COLOR", "applied color"]);

        Assert.Equal([["APPLIED COLOR", "applied color"]], grupos);
    }

    [Fact]
    public void Coinciden_si_solo_difieren_en_espacios_aunque_esten_lejos()
    {
        // Distancia de Levenshtein 8: los agrupa la regla de espacios, incluidos los internos.
        var grupos = DetectorVariantes.Agrupar(["Applied", " A p p l i e d "]);

        Assert.Equal([["Applied", " A p p l i e d "]], grupos);
    }

    [Fact]
    public void A_distancia_2_se_agrupan_y_a_distancia_3_no()
    {
        // Brown–Brwon: 2. Brown–Green: 3. Brwon–Green: 3.
        var grupos = DetectorVariantes.Agrupar(["Brown", "Green", "Brwon"]);

        Assert.Equal([["Brown", "Brwon"]], grupos);
    }

    [Fact]
    public void Los_valores_sin_variantes_no_forman_grupo()
    {
        var grupos = DetectorVariantes.Agrupar(["Albumen", "Cyanotype", "Salted paper"]);

        Assert.Empty(grupos);
    }

    [Fact]
    public void Un_valor_repetido_no_es_variante_de_si_mismo()
    {
        var grupos = DetectorVariantes.Agrupar(["Albumen", "Albumen", "Cyanotype", "Albumen"]);

        Assert.Empty(grupos);
    }

    [Fact]
    public void Un_valor_repetido_aparece_una_sola_vez_en_su_grupo()
    {
        var grupos = DetectorVariantes.Agrupar(["Brown", "Brwon", "Brown"]);

        Assert.Equal([["Brown", "Brwon"]], grupos);
    }

    [Fact]
    public void Sin_valores_no_hay_grupos()
    {
        Assert.Empty(DetectorVariantes.Agrupar([]));
    }
}
