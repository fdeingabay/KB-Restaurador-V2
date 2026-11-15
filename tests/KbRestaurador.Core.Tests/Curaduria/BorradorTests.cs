using System.Text.Json.Nodes;
using KbRestaurador.Core.Curaduria;
using KbRestaurador.Core.Datos;
using KbRestaurador.Core.Ingesta;
using KbRestaurador.Core.Vocabulario;

namespace KbRestaurador.Core.Tests.Curaduria;

/// <summary>
/// El borrador de cada proceso: para cada valor del vocabulario, en cuántos de sus M especímenes
/// aparece (N de M) (RF-14, RF-15). Con <c>filters.json</c> y <c>sections-with-relations.json</c>
/// sintéticos y una matriz armada a mano. El proceso principal es 163 Chromogenic, con los especímenes
/// 655, 659 y 663 (M = 3):
/// <list type="bullet">
/// <item>147 Paper: 655 y 663 (del fixture <c>process-search-147.json</c>) → 2 de 3.</item>
/// <item>143 Unknown (Soporte): 659 → no aparece.</item>
/// <item>171 Purple/red: 655 → 1 de 3. 167 Unknown (Color/tono): los tres → no aparece.</item>
/// <item>75 Matte: 659, y 151 de otro proceso → 1 de 3.</item>
/// <item>9002 "glossy  ": 663 → 1 de 3; 83 Glossy no lo tiene nadie → 0 de 3.</item>
/// <item>195 Highlight yellowing: solo 4, de 4 Intaglio → 0 de 3.</item>
/// </list>
/// </summary>
public sealed class BorradorTests : IDisposable
{
    private const int Chromogenic = 163;
    private const int Intaglio = 4;
    private const int SinEspecimenes = 9003;

    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sinteticos");

    private readonly CarpetaDatos _carpeta =
        new(Path.Combine(Path.GetTempPath(), "kb-restaurador-tests", Guid.NewGuid().ToString("N")));

    private readonly BaseDeDatos _bd;

    public BorradorTests()
    {
        _bd = BaseDeDatos.Abrir(_carpeta);
        var instantanea = Instantanea.Iniciar(_bd, _carpeta, TimeProvider.System);
        CargaFiltros.Cargar(_bd, instantanea, Fixture("filters.json"));
        CargaCatalogo.Cargar(_bd, instantanea, Fixture("sections-with-relations.json"));

        CargaMatriz.Cargar(_bd, instantanea, 147, Fixture("process-search-147.json"));
        CargaMatriz.Cargar(_bd, instantanea, 143, Busqueda((Chromogenic, [659])));
        CargaMatriz.Cargar(_bd, instantanea, 171, Busqueda((Chromogenic, [655])));
        CargaMatriz.Cargar(_bd, instantanea, 167, Busqueda((Chromogenic, [655, 659, 663])));
        CargaMatriz.Cargar(_bd, instantanea, 75, Busqueda((Chromogenic, [659]), (43, [151])));
        CargaMatriz.Cargar(_bd, instantanea, 9002, Busqueda((Chromogenic, [663])));
        CargaMatriz.Cargar(_bd, instantanea, 195, Busqueda((Intaglio, [4])));
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta.Ruta))
        {
            Directory.Delete(_carpeta.Ruta, recursive: true);
        }
    }

    [Fact]
    public void M_es_la_cantidad_de_especimenes_del_proceso()
    {
        Assert.Equal(3, Borrador.Leer(_bd, Chromogenic).Especimenes);
        Assert.Equal(3, Borrador.Leer(_bd, Intaglio).Especimenes);
    }

    [Fact]
    public void Cada_valor_del_vocabulario_muestra_en_cuantos_especimenes_del_proceso_aparece()
    {
        // AC-18: N de M por valor; los que no tiene ningún espécimen quedan en 0 (AC-22).
        var borrador = Borrador.Leer(_bd, Chromogenic);

        Assert.Equal(
            [
                (31, 147, 2),
                (35, 171, 1), (35, 9001, 0),
                (39, 195, 0), (39, 199, 0),
                (7, 75, 1), (7, 83, 0), (7, 9002, 1),
                (11, 91, 0), (11, 95, 0),
                (15, 107, 0),
                (19, 115, 0), (19, 119, 0),
                (23, 127, 0),
                (27, 139, 0),
            ],
            Pares(borrador));
    }

    [Fact]
    public void Cada_faceta_muestra_todo_su_vocabulario_en_el_orden_de_RF_13()
    {
        // AC-17 y AC-18: las facetas y los valores son los del vocabulario, estén o no en el borrador.
        var vocabulario = VocabularioFacetas.Leer(_bd);

        var borrador = Borrador.Leer(_bd, Chromogenic);

        Assert.Equal(vocabulario.Select(f => f.Faceta), borrador.Facetas.Select(f => f.Faceta));
        Assert.Equal(
            vocabulario.SelectMany(f => f.Valores.Select(v => (v.Id, v.Nombre))),
            borrador.Facetas.SelectMany(f => f.Valores.Select(v => (v.Id, v.Nombre))));
    }

    [Fact]
    public void Los_valores_con_N_mayor_que_cero_son_la_union_de_los_valores_de_sus_especimenes()
    {
        // AC-18: el borrador es exactamente la unión, sin Unknown (RF-33).
        var borrador = Borrador.Leer(_bd, Chromogenic);

        var enElBorrador = borrador.Facetas.SelectMany(f => f.Valores).Where(v => v.ConValor > 0).Select(v => v.Id);

        Assert.Equal([75, 147, 171, 9002], enElBorrador.Order());
    }

    [Fact]
    public void Unknown_no_aparece_aunque_los_especimenes_lo_tengan_y_sigue_registrado()
    {
        // AC-51 (parte del núcleo).
        var borrador = Borrador.Leer(_bd, Chromogenic);

        Assert.DoesNotContain(borrador.Facetas.SelectMany(f => f.Valores), v => v.Nombre == "Unknown");
        Assert.Equal([655, 659, 663], CargaMatriz.EspecimenesConValor(_bd, 167));
        Assert.Equal([659], CargaMatriz.EspecimenesConValor(_bd, 143));
    }

    [Fact]
    public void Los_especimenes_de_otros_procesos_no_cuentan()
    {
        // 75 Matte: 659 (Chromogenic) y 151 (Continuous Inkjet). 147 Paper: 4, 5 y 11 son de Intaglio.
        var chromogenic = Borrador.Leer(_bd, Chromogenic);
        var intaglio = Borrador.Leer(_bd, Intaglio);

        Assert.Equal(1, Valor(chromogenic, 75).ConValor);
        Assert.Equal(2, Valor(chromogenic, 147).ConValor);
        Assert.Equal(3, Valor(intaglio, 147).ConValor);
        Assert.Equal(1, Valor(intaglio, 195).ConValor);
        Assert.Equal(0, Valor(intaglio, 75).ConValor);
    }

    [Fact]
    public void Un_proceso_sin_especimenes_tiene_M_cero_y_todo_el_vocabulario_en_cero()
    {
        var borrador = Borrador.Leer(_bd, SinEspecimenes);

        Assert.Equal(0, borrador.Especimenes);
        Assert.Equal(9, borrador.Facetas.Count);
        Assert.All(borrador.Facetas.SelectMany(f => f.Valores), v => Assert.Equal(0, v.ConValor));
    }

    [Fact]
    public void Un_proceso_que_no_esta_registrado_no_tiene_borrador()
    {
        var error = Assert.Throws<ArgumentException>(() => Borrador.Leer(_bd, 999_999));

        Assert.Contains("999999", error.Message);
    }

    private static IEnumerable<(int Faceta, int Valor, int ConValor)> Pares(BorradorDeProceso borrador) =>
        borrador.Facetas.SelectMany(f => f.Valores.Select(v => (f.Faceta.Id, v.Id, v.ConValor)));

    private static ValorDelBorrador Valor(BorradorDeProceso borrador, int idValor) =>
        borrador.Facetas.SelectMany(f => f.Valores).Single(v => v.Id == idValor);

    private static byte[] Fixture(string nombre) => File.ReadAllBytes(Path.Combine(Fixtures, nombre));

    /// <summary>
    /// Una respuesta de <c>process-search</c> con la forma real (secciones → <c>image_types</c> →
    /// <c>images</c> → <c>subtypes</c>). La carga solo lee los ids de proceso y espécimen, así que la
    /// sección y el tipo son de relleno.
    /// </summary>
    private static byte[] Busqueda(params (int Proceso, int[] Especimenes)[] procesos)
    {
        var imagenes = new JsonArray();
        foreach (var (proceso, especimenes) in procesos)
        {
            var subtipos = new JsonArray();
            foreach (var especimen in especimenes)
            {
                subtipos.Add(new JsonObject { ["id"] = especimen, ["name"] = $"Espécimen {especimen}" });
            }

            imagenes.Add(new JsonObject
            {
                ["id"] = proceso,
                ["name"] = $"Proceso {proceso}",
                ["image_url"] = null,
                ["subtypes"] = subtipos,
            });
        }

        var respuesta = new JsonArray
        {
            new JsonObject
            {
                ["id"] = 1,
                ["name"] = "Sección",
                ["image_types"] = new JsonArray
                {
                    new JsonObject { ["id"] = 1, ["name"] = "Tipo", ["images"] = imagenes },
                },
            },
        };
        return System.Text.Encoding.UTF8.GetBytes(respuesta.ToJsonString());
    }
}
