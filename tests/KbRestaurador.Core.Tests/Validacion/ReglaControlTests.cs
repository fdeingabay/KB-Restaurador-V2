using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Validacion;

namespace KbRestaurador.Core.Tests.Validacion;

/// <summary>
/// La regla de RF-29 con su explicación (RF-30) y su resumen (RF-31), sobre un conjunto de control de
/// prueba calculado a mano (AC-37 a AC-39). Con <c>filters.json</c> y <c>sections-with-relations.json</c>
/// sintéticos, y la búsqueda de 147 Paper guardada como recurso para poder citar al Atlas.
/// </summary>
/// <remarks>
/// <para>Procesos del catálogo sintético (9): 4 Intaglio, 43 Continuous Inkjet, 47 Inkjet, 51 Solid
/// Inkjet, 147 Dry Imbibition, 163 Chromogenic, 167 Chromogenic Film, 9001 y 9003 (sin especímenes).</para>
/// <para>Afirmaciones de la base de prueba (lo que no figura está sin datos):</para>
/// <list type="bullet">
/// <item>163 Chromogenic: 147 Paper típico, 75 Matte típico, 83 Glossy posible, 119 Pigment particles
/// excluyente (magnificación).</item>
/// <item>167 Chromogenic Film: 147 Paper típico, 75 Matte posible.</item>
/// <item>4 Intaglio: 147 Paper excluyente con fuente Atlas (objeto).</item>
/// <item>147 Dry Imbibition: 83 Glossy excluyente (superficie).</item>
/// <item>Los nueve procesos: 139 Textured excluyente (magnificación).</item>
/// <item>107 Continuous in tone: sin datos para todos.</item>
/// </list>
/// <para>Obras, con el resultado calculado a mano. "T/P" es la cantidad de típicos y de posibles; el
/// puesto es el de una competencia (los empatados comparten puesto y el siguiente salta: 1, 1, 3), y
/// dentro de un puesto los procesos van por id.</para>
/// <list type="number">
/// <item>Dictamen 163; Paper, Matte, Glossy (dos en Brillo de superficie), Continuous in tone (sin
/// datos); las demás facetas sin observar. Descartados: 4 (Paper), 147 (Glossy). Orden: 163 2T/1P (1),
/// 167 1T/1P (2), 43, 47, 51, 9001, 9003 0T/0P (3). <b>Mismo proceso.</b></item>
/// <item>Dictamen 163; Paper, Glossy. Descartados: 4 (Paper), 147 (Glossy). Orden: 163 1T/1P (1), 167
/// 1T/0P (2) — desempate por posibles —, 43, 47, 51, 9001, 9003 (3). <b>Mismo proceso.</b></item>
/// <item>Dictamen 167; Paper. Descartado: 4 (Paper). Orden: 163 y 167 1T/0P (1, empate), 43, 47, 51,
/// 147, 9001, 9003 (3). <b>Candidatos que lo contienen.</b></item>
/// <item>Dictamen 163; Paper, Pigment particles. Descartados: 4 (Paper), 163 (Pigment particles).
/// Orden: 167 1T/0P (1), 43, 47, 51, 147, 9001, 9003 (2). <b>Incompatible.</b></item>
/// <item>Dictamen 51; Textured, Paper. Descartados los nueve: 4 por Textured y Paper, los demás por
/// Textured. Sin candidatos. <b>Incompatible.</b></item>
/// </list>
/// <para>Resumen: 5 obras; mismo proceso 2 (40 %), candidatos 1 (20 %), incompatible 2 (40 %).</para>
/// </remarks>
public sealed class ReglaControlTests : IDisposable
{
    // Procesos.
    private const int Intaglio = 4;
    private const int ContinuousInkjet = 43;
    private const int Inkjet = 47;
    private const int SolidInkjet = 51;
    private const int DryImbibition = 147;
    private const int Chromogenic = 163;
    private const int ChromogenicFilm = 167;
    private const int InventadoTest = 9001;
    private const int InventadoSinEspecimenes = 9003;

    // Valores: objeto, superficie y magnificación.
    private const int Paper = 147;
    private const int Matte = 75;
    private const int Glossy = 83;
    private const int ContinuousInTone = 107;
    private const int PigmentParticles = 119;
    private const int Textured = 139;

    private static readonly int[] TodosLosProcesos =
    [
        Intaglio, ContinuousInkjet, Inkjet, SolidInkjet, DryImbibition,
        Chromogenic, ChromogenicFilm, InventadoTest, InventadoSinEspecimenes,
    ];

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private static readonly Uri UrlBusquedaPaper =
        new("https://www.rit.edu/ipi/graphicsatlas/api/images/process-search?items=147");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;
    private readonly Instantanea _instantanea;

    public ReglaControlTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        _instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, _instantanea, Fixture("filters.json"));
        CargaCatalogo.Cargar(_bd, _instantanea, Fixture("sections-with-relations.json"));
        _instantanea.GuardarRecurso(new RecursoAtlas(UrlBusquedaPaper, Fixture("process-search-147.json")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    /// <summary>Las afirmaciones de la base de prueba (ver el comentario de la clase).</summary>
    private void CargarAfirmaciones()
    {
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Paper, Clasificacion.Tipico, null);
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Matte, Clasificacion.Tipico, null);
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, Glossy, Clasificacion.Posible, null);
        Afirmaciones.ClasificarConCriterio(_bd, Chromogenic, PigmentParticles, Clasificacion.Excluyente, "Sin pigmento");

        Afirmaciones.ClasificarConCriterio(_bd, ChromogenicFilm, Paper, Clasificacion.Tipico, null);
        Afirmaciones.ClasificarConCriterio(_bd, ChromogenicFilm, Matte, Clasificacion.Posible, null);

        Afirmaciones.ClasificarConAtlas(_bd, Intaglio, Paper, Clasificacion.Excluyente);
        Afirmaciones.ClasificarConCriterio(_bd, DryImbibition, Glossy, Clasificacion.Excluyente, "Nunca brillante");

        foreach (var proceso in TodosLosProcesos)
        {
            Afirmaciones.ClasificarConCriterio(_bd, proceso, Textured, Clasificacion.Excluyente, "Sin textura");
        }
    }

    /// <summary>Las cinco obras de prueba, en el orden del comentario de la clase. Devuelve sus ids.</summary>
    private long[] CargarObras() =>
    [
        ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, Matte, Glossy, ContinuousInTone]),
        ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, Glossy]),
        ConjuntoControl.Agregar(_bd, ChromogenicFilm, [Paper]),
        ConjuntoControl.Agregar(_bd, Chromogenic, [Paper, PigmentParticles]),
        ConjuntoControl.Agregar(_bd, SolidInkjet, [Textured, Paper]),
    ];

    private EjecucionControl EjecutarConjuntoDePrueba()
    {
        CargarAfirmaciones();
        CargarObras();
        return ReglaControl.Ejecutar(_bd);
    }

    // --- AC-37: resultado y orden ---

    [Fact]
    public void Cada_obra_obtiene_el_resultado_calculado_a_mano()
    {
        CargarAfirmaciones();
        var ids = CargarObras();

        var ejecucion = ReglaControl.Ejecutar(_bd);

        Assert.Equal(ids, ejecucion.Obras.Select(o => o.Obra.Id));
        Assert.Equal(
            [
                ResultadoControl.MismoProceso,
                ResultadoControl.MismoProceso,
                ResultadoControl.CandidatosQueLoContienen,
                ResultadoControl.Incompatible,
                ResultadoControl.Incompatible,
            ],
            ejecucion.Obras.Select(o => o.Resultado));
    }

    [Fact]
    public void Varios_valores_en_una_faceta_cuentan_cada_uno_y_un_valor_sin_datos_no_suma_ni_descarta()
    {
        // Obra 1: Matte y Glossy en Brillo de superficie; Continuous in tone sin datos.
        var obra = EjecutarConjuntoDePrueba().Obras[0];

        Assert.Equal(
            [
                (Chromogenic, 1), (ChromogenicFilm, 2),
                (ContinuousInkjet, 3), (Inkjet, 3), (SolidInkjet, 3), (InventadoTest, 3), (InventadoSinEspecimenes, 3),
            ],
            Orden(obra));
        Assert.Equal([Intaglio, DryImbibition], obra.Descartados.Select(d => d.IdProceso));
    }

    [Fact]
    public void A_igualdad_de_tipicos_desempatan_los_posibles()
    {
        // Obra 2: 163 y 167 con un típico; 163 suma un posible (Glossy) y queda primero solo.
        var obra = EjecutarConjuntoDePrueba().Obras[1];

        Assert.Equal(
            [
                (Chromogenic, 1), (ChromogenicFilm, 2),
                (ContinuousInkjet, 3), (Inkjet, 3), (SolidInkjet, 3), (InventadoTest, 3), (InventadoSinEspecimenes, 3),
            ],
            Orden(obra));
        Assert.Equal(ResultadoControl.MismoProceso, obra.Resultado);
    }

    [Fact]
    public void Un_empate_en_el_primer_lugar_da_candidatos_que_lo_contienen()
    {
        // Obra 3: 163 y 167 empatan con un típico y ningún posible.
        var obra = EjecutarConjuntoDePrueba().Obras[2];

        Assert.Equal(
            [
                (Chromogenic, 1), (ChromogenicFilm, 1),
                (ContinuousInkjet, 3), (Inkjet, 3), (SolidInkjet, 3), (DryImbibition, 3),
                (InventadoTest, 3), (InventadoSinEspecimenes, 3),
            ],
            Orden(obra));
        Assert.Equal([Intaglio], obra.Descartados.Select(d => d.IdProceso));
        Assert.Equal(ResultadoControl.CandidatosQueLoContienen, obra.Resultado);
    }

    [Fact]
    public void Un_excluyente_descarta_al_proceso_dictaminado_aunque_tenga_tipicos_y_es_incompatible()
    {
        // Obra 4: 163 tiene Paper típico, pero Pigment particles (magnificación) lo descarta.
        var obra = EjecutarConjuntoDePrueba().Obras[3];

        Assert.Equal([Intaglio, Chromogenic], obra.Descartados.Select(d => d.IdProceso));
        Assert.Equal(
            [
                (ChromogenicFilm, 1),
                (ContinuousInkjet, 2), (Inkjet, 2), (SolidInkjet, 2), (DryImbibition, 2),
                (InventadoTest, 2), (InventadoSinEspecimenes, 2),
            ],
            Orden(obra));
        Assert.Equal(ResultadoControl.Incompatible, obra.Resultado);
    }

    [Fact]
    public void Una_obra_sin_ningun_candidato_es_incompatible()
    {
        // Obra 5: Textured descarta a los nueve procesos.
        var obra = EjecutarConjuntoDePrueba().Obras[4];

        Assert.Empty(obra.Candidatos);
        Assert.Equal(TodosLosProcesos.Order(), obra.Descartados.Select(d => d.IdProceso));
        Assert.Equal(ResultadoControl.Incompatible, obra.Resultado);
    }

    [Fact]
    public void Hay_descarte_por_un_excluyente_en_cada_una_de_las_tres_vistas()
    {
        // Objeto: Paper (4 Intaglio). Superficie: Glossy (147). Magnificación: Pigment particles (163).
        var obras = EjecutarConjuntoDePrueba().Obras;

        Assert.Contains(obras[0].Descartados, d => d.IdProceso == Intaglio && d.Excluyentes.Single().IdValor == Paper);
        Assert.Contains(obras[0].Descartados, d => d.IdProceso == DryImbibition && d.Excluyentes.Single().IdValor == Glossy);
        Assert.Contains(obras[3].Descartados, d => d.IdProceso == Chromogenic && d.Excluyentes.Single().IdValor == PigmentParticles);
    }

    [Fact]
    public void Si_todos_empatan_sin_afirmaciones_el_dictaminado_no_queda_primero_solo()
    {
        // Sin afirmaciones, todos los procesos empatan con 0T/0P: el dictaminado no queda primero solo.
        ConjuntoControl.Agregar(_bd, Chromogenic, [ContinuousInTone]);

        var obra = Assert.Single(ReglaControl.Ejecutar(_bd).Obras);

        Assert.Empty(obra.Descartados);
        Assert.Equal(TodosLosProcesos.Order().Select(p => (p, 1)), Orden(obra));
        Assert.Equal(ResultadoControl.CandidatosQueLoContienen, obra.Resultado);
    }

    [Fact]
    public void Solo_lo_excluyente_descarta()
    {
        // Un típico, un posible o un sin datos nunca descartan, aunque la obra tenga otros valores.
        CargarAfirmaciones();
        ConjuntoControl.Agregar(_bd, ChromogenicFilm, [Matte, Glossy, ContinuousInTone]);

        var obra = Assert.Single(ReglaControl.Ejecutar(_bd).Obras);

        Assert.Equal([DryImbibition], obra.Descartados.Select(d => d.IdProceso));
    }

    // --- AC-38: explicación ---

    [Fact]
    public void Cada_descartado_cita_todas_las_afirmaciones_excluyentes_que_lo_descartaron_con_su_fuente()
    {
        // Obra 5: Intaglio queda descartado por Textured (criterio) y por Paper (Atlas), en orden de id de valor.
        var obra = EjecutarConjuntoDePrueba().Obras[4];

        var intaglio = Assert.Single(obra.Descartados, d => d.IdProceso == Intaglio);
        Assert.Equal(
            [
                new Afirmacion(Textured, Clasificacion.Excluyente, new FuenteCriterio("Sin textura")),
                new Afirmacion(Paper, Clasificacion.Excluyente, new FuenteAtlas(_instantanea.Id, UrlBusquedaPaper)),
            ],
            intaglio.Excluyentes);

        var dryImbibition = Assert.Single(obra.Descartados, d => d.IdProceso == DryImbibition);
        Assert.Equal(
            [new Afirmacion(Textured, Clasificacion.Excluyente, new FuenteCriterio("Sin textura"))],
            dryImbibition.Excluyentes);
    }

    [Fact]
    public void Ningun_proceso_descartado_queda_sin_afirmacion_excluyente_citada()
    {
        foreach (var obra in EjecutarConjuntoDePrueba().Obras)
        {
            foreach (var descartado in obra.Descartados)
            {
                Assert.NotEmpty(descartado.Excluyentes);
                Assert.All(descartado.Excluyentes, a =>
                {
                    Assert.Equal(Clasificacion.Excluyente, a.Clasificacion);
                    Assert.Contains(a.IdValor, obra.Obra.IdsValores);
                });
            }
        }
    }

    [Fact]
    public void Cada_candidato_explica_que_valores_coincidieron_como_tipicos_y_como_posibles()
    {
        // Obra 1: Paper, Matte, Glossy y Continuous in tone (sin datos, no figura en ninguna lista).
        var obra = EjecutarConjuntoDePrueba().Obras[0];

        var chromogenic = Assert.Single(obra.Candidatos, c => c.IdProceso == Chromogenic);
        Assert.Equal([Matte, Paper], chromogenic.Tipicos);
        Assert.Equal([Glossy], chromogenic.Posibles);

        var film = Assert.Single(obra.Candidatos, c => c.IdProceso == ChromogenicFilm);
        Assert.Equal([Paper], film.Tipicos);
        Assert.Equal([Matte], film.Posibles);

        var inkjet = Assert.Single(obra.Candidatos, c => c.IdProceso == Inkjet);
        Assert.Empty(inkjet.Tipicos);
        Assert.Empty(inkjet.Posibles);
    }

    // --- AC-39: resumen ---

    [Fact]
    public void El_resumen_cuenta_cada_resultado_y_su_porcentaje_sobre_el_total()
    {
        var ejecucion = EjecutarConjuntoDePrueba();

        Assert.Equal(5, ejecucion.Resumen.TotalObras);
        Assert.Equal(
            [
                (ResultadoControl.MismoProceso, 2, 40.0),
                (ResultadoControl.CandidatosQueLoContienen, 1, 20.0),
                (ResultadoControl.Incompatible, 2, 40.0),
            ],
            ejecucion.Resumen.PorResultado.Select(c => (c.Resultado, c.Cantidad, c.Porcentaje)));
    }

    [Fact]
    public void El_resumen_coincide_con_contar_el_reporte_obra_por_obra()
    {
        var ejecucion = EjecutarConjuntoDePrueba();

        foreach (var conteo in ejecucion.Resumen.PorResultado)
        {
            Assert.Equal(ejecucion.Obras.Count(o => o.Resultado == conteo.Resultado), conteo.Cantidad);
        }
    }

    [Fact]
    public void Sin_obras_el_resumen_da_cero_en_cada_resultado()
    {
        CargarAfirmaciones();

        var ejecucion = ReglaControl.Ejecutar(_bd);

        Assert.Empty(ejecucion.Obras);
        Assert.Equal(0, ejecucion.Resumen.TotalObras);
        Assert.Equal(
            [
                (ResultadoControl.MismoProceso, 0, 0.0),
                (ResultadoControl.CandidatosQueLoContienen, 0, 0.0),
                (ResultadoControl.Incompatible, 0, 0.0),
            ],
            ejecucion.Resumen.PorResultado.Select(c => (c.Resultado, c.Cantidad, c.Porcentaje)));
    }

    // --- AC-36: una obra borrada no aparece en la siguiente ejecución ---

    [Fact]
    public void Una_obra_borrada_no_aparece_en_la_siguiente_ejecucion()
    {
        CargarAfirmaciones();
        var ids = CargarObras();
        ConjuntoControl.Borrar(_bd, ids[2]);

        var ejecucion = ReglaControl.Ejecutar(_bd);

        Assert.Equal([ids[0], ids[1], ids[3], ids[4]], ejecucion.Obras.Select(o => o.Obra.Id));
        Assert.Equal(4, ejecucion.Resumen.TotalObras);
    }

    /// <summary>Los candidatos de la obra como (proceso, puesto), en el orden del reporte.</summary>
    private static IEnumerable<(int, int)> Orden(ResultadoDeObra obra) =>
        obra.Candidatos.Select(c => (c.IdProceso, c.Puesto));

    private static byte[] Fixture(string nombre) => File.ReadAllBytes(Path.Combine(Fixtures, nombre));
}
