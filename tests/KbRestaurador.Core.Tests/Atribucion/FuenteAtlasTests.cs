using KbRestaurador.Core.Atribucion;
using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Tests.Atribucion;

public sealed class FuenteAtlasTests
{
    [Fact]
    public void Nombra_la_fuente_tal_como_la_pide_RF32()
    {
        Assert.Equal("Graphics Atlas — Image Permanence Institute (IPI)", FuenteAtlas.Fuente);
    }

    [Fact]
    public void Trae_el_aviso_de_copyright_tal_como_lo_publica_el_sitio()
    {
        Assert.Equal("Copyright © Rochester Institute of Technology. All Rights Reserved.", FuenteAtlas.Aviso);
    }

    [Fact]
    public void Muestra_la_URL_del_sitio_nuevo()
    {
        Assert.Equal("https://www.rit.edu/ipi/graphicsatlas/", FuenteAtlas.Url);
    }

    [Fact]
    public void La_URL_es_el_sitio_al_que_pide_la_ingesta()
    {
        Assert.Equal(ClienteAtlas.Sitio.AbsoluteUri, FuenteAtlas.Url);
    }
}
