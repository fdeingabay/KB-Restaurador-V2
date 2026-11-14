using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Ingesta;

public sealed class TablaFacetasTests
{
    [Fact]
    public void Tiene_las_nueve_facetas_de_RF13_en_orden_de_presentacion()
    {
        FacetaConocida[] esperadas =
        [
            new(31, Vista.Objeto, "Primary Support", "Soporte"),
            new(35, Vista.Objeto, "Image Color/Tone", "Color/tono de la imagen"),
            new(39, Vista.Objeto, "Image Deterioration", "Deterioro de la imagen"),
            new(7, Vista.Superficie, "Surface Sheen", "Brillo de superficie"),
            new(11, Vista.Superficie, "Surface Defects", "Defectos de superficie"),
            new(15, Vista.Magnificacion, "Image Structure", "Estructura de la imagen"),
            new(19, Vista.Magnificacion, "Magnification Indicators", "Indicadores bajo magnificación"),
            new(23, Vista.Magnificacion, "Layer Structure", "Estructura de capas"),
            new(27, Vista.Magnificacion, "Layer Structure – Textured", "Estructura de capas – texturada"),
        ];

        Assert.Equal(esperadas, TablaFacetas.Todas);
    }

    [Fact]
    public void Busca_por_id()
    {
        Assert.Equal("Surface Sheen", TablaFacetas.Buscar(7)?.NombreAtlas);
        Assert.Null(TablaFacetas.Buscar(43));
    }
}
