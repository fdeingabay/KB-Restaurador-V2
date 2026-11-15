using KbRestaurador.Core.Ingesta;

namespace KbRestaurador.Core.Atribucion;

/// <summary>La atribución que la pantalla principal muestra sin ninguna acción (RF-32, AC-40).</summary>
public static class FuenteAtlas
{
    public const string Fuente = "Graphics Atlas — Image Permanence Institute (IPI)";

    /// <summary>El aviso tal como lo publica el sitio, sin traducir.</summary>
    public const string Aviso = "Copyright © Rochester Institute of Technology. All Rights Reserved.";

    /// <summary>El mismo sitio al que pide la ingesta.</summary>
    public static string Url => ClienteAtlas.Sitio.AbsoluteUri;
}
