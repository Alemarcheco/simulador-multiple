using Simulador.Tableros.Model;

namespace Simulador.Tableros.Tests;

public class WireGaugeTests
{
    [Theory]
    [InlineData("2,5", GaugeUnit.Mm2, 2.5)]
    [InlineData("2.5 mm²", GaugeUnit.Awg, 2.5)]
    [InlineData("14 AWG", GaugeUnit.Mm2, 2.08)]
    [InlineData("#12", GaugeUnit.Mm2, 3.31)]
    [InlineData("14", GaugeUnit.Awg, 2.08)]
    [InlineData("1/0", GaugeUnit.Awg, 53.5)]
    [InlineData("250 kcmil", GaugeUnit.Mm2, 126.675)]
    public void LeeElCalibreComoLoEscribeElUsuario(string text, GaugeUnit unit, double mm2) =>
        Assert.Equal(mm2, WireGauge.Parse(text, unit)!.Value, 2);

    [Fact]
    public void NoAceptaCalibresInventados()
    {
        Assert.Null(WireGauge.Parse("hola", GaugeUnit.Mm2));
        Assert.Null(WireGauge.Parse("15 AWG", GaugeUnit.Mm2));
    }

    [Fact]
    public void LaPunteraEsLaQueAdmiteElCalibre()
    {
        Assert.Equal(2.5, WireGauge.FerruleFor(2.08)); // 14 AWG
        Assert.Equal(4, WireGauge.FerruleFor(3.31));   // 12 AWG
        Assert.Equal(1.5, WireGauge.FerruleFor(1.5));
        Assert.Equal("azul", WireGauge.FerruleColor(2.5));
        Assert.Equal("negra", WireGauge.FerruleColor(1.5));
    }

    [Fact]
    public void ElCalibrePorTipoYPorPotencialMandaSobreElCalculado()
    {
        var doc = PanelBuilder.Examples[0].Create();
        DuctRouter.Rebuild(doc);
        var mando = doc.Wires.First(w => w.Kind == WireKind.Mando);
        var auto = mando.Section;
        doc.SectionByKind[WireKind.Mando] = 0.75;
        DuctRouter.Rebuild(doc);
        Assert.All(doc.Wires.Where(w => w.Kind == WireKind.Mando), w => Assert.Equal(0.75, w.Section));

        doc.SectionByWire[mando.Number] = 1.5;
        DuctRouter.Rebuild(doc);
        Assert.All(doc.Wires.Where(w => w.Number == mando.Number), w => Assert.Equal(1.5, w.Section));

        doc.SectionByKind.Clear();
        doc.SectionByWire.Clear();
        DuctRouter.Rebuild(doc);
        Assert.Equal(auto, doc.Wires.First(w => w.Number == mando.Number).Section);

        // Se guarda en el archivo.
        doc.SectionByKind[WireKind.Potencia] = 6;
        doc.SectionByWire["1"] = 2.5;
        var back = PanelDocument.FromJson(doc.ToJson());
        Assert.Equal(6, back.SectionByKind[WireKind.Potencia]);
        Assert.Equal(2.5, back.SectionByWire["1"]);
    }

    [Fact]
    public void LosMaterialesSacanMetrosYTerminalesPorCalibre()
    {
        var doc = PanelBuilder.Examples[0].Create();
        doc.SectionByKind[WireKind.Potencia] = 4;
        doc.SectionByKind[WireKind.Mando] = 1;
        DuctRouter.Rebuild(doc);
        var bom = Reports.BillOfMaterials(doc).Rows.Select(r => r[4]).ToList();
        Assert.Contains(bom, d => d.Contains("H07V-K 4 mm²"));
        Assert.Contains(bom, d => d.Contains("H07V-K 1 mm²"));
        Assert.Contains(bom, d => d.StartsWith("Puntera aislada 4 mm², gris"));
        Assert.Contains(bom, d => d.Contains("Puntera aislada 1 mm², roja") || d.Contains("Puntera doble aislada 2 × 1 mm², roja"));

        // Cada punta lleva su terminal: las punteras dobles cuentan por dos.
        var terms = WireGauge.Terminals(doc);
        Assert.Equal(2 * doc.Wires.Count, terms.Sum(t => t.Terminal.Twin ? 2 * t.Count : t.Count));

        var byGauge = Reports.WireByGauge(doc);
        Assert.Contains(byGauge.Rows, r => r[0] == "4 mm²");
        Assert.Contains(byGauge.Rows, r => r[5].Contains("usted"));
    }

    [Fact]
    public void ConAwgLosCalibresYTerminalesSeDicenEnAwg()
    {
        var doc = PanelBuilder.Examples[0].Create();
        doc.GaugeUnit = GaugeUnit.Awg;
        doc.TerminalStyle = TerminalStyle.Horquilla;
        doc.SectionByKind[WireKind.Mando] = WireGauge.Parse("16 AWG", GaugeUnit.Awg)!.Value;
        DuctRouter.Rebuild(doc);
        // Lo calculado en mm² pasa al AWG que lo cubre.
        Assert.All(doc.Wires, w => Assert.Contains(WireGauge.American, g => Math.Abs(g.Mm2 - w.Section) < 0.001));
        var bom = Reports.BillOfMaterials(doc).Rows.Select(r => r[4]).ToList();
        Assert.Contains(bom, d => d.Contains("16 AWG (1,31 mm²)"));
        Assert.Contains(bom, d => d.StartsWith("Terminal de horquilla preaislado rojo"));
        Assert.Contains(Reports.WireList(doc).Rows, r => r[4].Contains("AWG"));
    }

    [Fact]
    public void LaBarraDeTierraLlevaOjalYLoGruesoTubular()
    {
        Assert.StartsWith("Terminal de ojal preaislado amarillo", WireGauge.Single(6, stud: true, TerminalStyle.Puntera, GaugeUnit.Mm2).Description);
        Assert.StartsWith("Terminal tubular", WireGauge.Single(35, stud: false, TerminalStyle.Puntera, GaugeUnit.Mm2).Description);
    }
}
