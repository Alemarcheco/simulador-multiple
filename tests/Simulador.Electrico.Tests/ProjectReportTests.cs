using Simulador.Electrico.Engine.Catalog;
using Simulador.Electrico.Engine.Model;
using Xunit;

namespace Simulador.Electrico.Tests;

public sealed class ProjectReportTests
{
    private static Schematic Project()
    {
        var s = Examples.StarDeltaProject();
        WireNumbering.Apply(s, ElementCatalog.Default, WireNumberingMode.PageColumn);
        return s;
    }

    private static string[] Row(ProjectReport t, string first) => t.Rows.Single(r => r[0] == first);

    [Fact]
    public void El_indice_lista_todas_las_hojas_en_orden()
    {
        var t = ProjectReports.PageIndex(Project());
        Assert.Equal(["1", "2", "3"], t.Rows.Select(r => r[0]));
        Assert.Equal("Portada", t.Rows[0][1]);
        Assert.Equal("Mando", t.Rows[2][2]);
    }

    [Fact]
    public void Cada_aparato_sale_una_vez_con_todas_sus_partes_y_sitios()
    {
        var s = Project();
        var t = ProjectReports.Devices(s, ElementCatalog.Default);
        Assert.Single(t.Rows, r => r[0] == "KM1");
        var km1 = Row(t, "KM1");
        Assert.Equal("Contactor", km1[1]);
        Assert.Contains("bobina", km1[3]);
        Assert.Contains("polos principales", km1[3]);
        Assert.Contains("/2.", km1[4]);
        Assert.Contains("/3.", km1[4]);
        Assert.DoesNotContain(t.Rows, r => r[0] == "XN" || r[0] == "L1" || r[0] == "N"); // bornes y flechas no son aparatos
    }

    [Fact]
    public void Los_materiales_se_agrupan_por_referencia_o_por_tipo()
    {
        var s = Project();
        var t = ProjectReports.Materials(s, ElementCatalog.Default);
        var contactors = t.Rows.Single(r => r[2] == "Contactor");
        Assert.Equal("3", contactors[1]);
        Assert.Equal("KM1, KM2, KM3", contactors[4]);

        // Con referencia distinta, KM3 pasa a su propia línea.
        s.Elements.First(e => e.Tag == "KM3").Texts["Referencia"] = "LC1D09";
        t = ProjectReports.Materials(s, ElementCatalog.Default);
        Assert.Equal("2", t.Rows.Single(r => r[2] == "Contactor" && r[3] == "").ElementAt(1));
        Assert.Equal("KM3", t.Rows.Single(r => r[3] == "LC1D09")[4]);
    }

    [Fact]
    public void El_plano_de_bornes_dice_a_que_va_cada_borne()
    {
        var t = ProjectReports.Terminals(Project(), ElementCatalog.Default);
        var xn = Row(t, "XN");
        Assert.Equal("N", xn[2]);
        Assert.Contains("KM1:A2", xn[3]);
        Assert.Contains("XS1:N", xn[3]); // por la flecha de potencial, desde la hoja de potencia
    }

    [Fact]
    public void La_lista_de_conductores_lleva_numero_y_extremos()
    {
        var s = Project();
        var t = ProjectReports.WireList(s, ElementCatalog.Default);
        Assert.Equal(s.Wires.Count, t.Rows.Count);
        Assert.All(t.Rows, r => Assert.False(string.IsNullOrEmpty(r[0])));
        Assert.Contains(t.Rows, r => r[1] == "XS1:L1" && r[2] == "Q1:1" && r[0] == "L1");
        Assert.Contains(t.Rows, r => r[1] == "S1:12" || r[2] == "S1:12");
    }

    [Fact]
    public void El_csv_usa_punto_y_coma_y_comillas_cuando_hace_falta()
    {
        var t = new ProjectReport("T", "", ["A", "B"], [1, 1], [["x;y", "z\"w"]]);
        Assert.Equal("A;B\r\n\"x;y\";\"z\"\"w\"\r\n".Replace("\r\n", Environment.NewLine), t.ToCsv());
    }

    [Fact]
    public void El_orden_natural_pone_X2_antes_que_X10()
    {
        var list = new[] { "X10", "X2", "KM10", "KM2", "X1" }.OrderBy(x => x, NaturalComparer.Instance).ToArray();
        Assert.Equal(["KM2", "KM10", "X1", "X2", "X10"], list);
    }
}
