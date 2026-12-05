using Simulador.Tableros.Model;
using UglyToad.PdfPig;

namespace Simulador.Tableros.Tests;

public class WorkshopDrawingTests
{
    private static PanelDocument Ventilated() => PanelBuilder.Examples.Single(e => e.Name.StartsWith("Variador con ventilación")).Create();

    [Fact]
    public void LosMandosDeLaPuertaLlevanTaladroDe22coma5EnSuCentro()
    {
        var doc = PanelBuilder.Examples[0].Create();
        var door = doc.DoorOf(false).Where(d => d.Kind is "pulsador" or "piloto" or "seta" or "selector").ToList();
        Assert.NotEmpty(door);

        var sheet = WorkshopDrawing.Build(doc).Single(s => s.Title.StartsWith("Puerta"));

        foreach (var d in door)
        {
            var c = sheet.Cutouts.Single(x => x.Tag == d.Tag && Math.Abs(x.Cx - (d.X + d.Width / 2)) < 0.01);
            Assert.Equal(22.5, c.Diameter);
            Assert.Equal(d.Y + d.Height / 2, c.Cy, 3);
            Assert.False(c.Approximate);
        }
    }

    [Fact]
    public void LasCarasLlevanLosTaladrosDeLosPrensaestopasSegunSuRosca()
    {
        var doc = Ventilated();
        var glands = doc.Devices.Where(d => d.Kind == "prensaestopas" && d.Location.IsWall()).ToList();
        Assert.NotEmpty(glands);

        var faces = WorkshopDrawing.Build(doc).Single(s => s.Title.StartsWith("Techo"));

        Assert.Equal(doc.Devices.Count(d => d.Location.IsWall()), faces.Cutouts.Count);
        Assert.Contains(faces.Cutouts, c => c.Diameter is 16.5 or 20.5 or 25.5 or 32.5 or 40.5 or 50.5);
    }

    [Fact]
    public void ElPdfTieneUnaPaginaA3PorHojaYElDxfEsValido()
    {
        var sheets = WorkshopDrawing.Build(Ventilated());
        Assert.True(sheets.Count >= 4);

        using var pdf = PdfDocument.Open(WorkshopExport.ToPdf(sheets));
        Assert.Equal(sheets.Count, pdf.NumberOfPages);
        var page = pdf.GetPage(1);
        Assert.Equal(420 * 72 / 25.4, page.Width, 0);
        Assert.Contains("Envolvente", page.Text);

        var dxf = WorkshopExport.ToDxf(sheets);
        Assert.StartsWith("0\nSECTION", dxf);
        Assert.EndsWith("0\nEOF\n", dxf);
        Assert.Equal(sheets.Sum(s => s.Items.OfType<DrawCircle>().Count()), dxf.Split("\nCIRCLE\n").Length - 1);
        Assert.Contains("TALADROS", dxf);
    }

    [Fact]
    public void LaPlacaListaElCorteDeCadaCarrilYCanaleta()
    {
        var doc = PanelBuilder.Examples[0].Create();
        var plate = WorkshopDrawing.Build(doc).Single(s => s.Title.StartsWith("Placa"));
        var texts = plate.Items.OfType<DrawText>().Select(t => t.Text).ToList();
        Assert.Equal(doc.RailsOf(false).Count(), texts.Count(t => t == "Carril DIN 35"));
        Assert.Equal(doc.DuctsOf(false).Count(), texts.Count(t => t.StartsWith("Canaleta ")));
    }
}

public class PageLinkImportTests
{
    [Fact]
    public void LasFlechasDePotencialNoSonAparatosYUnenLosHilos()
    {
        var multi = SchematicImport.Analyze(Simulador.Electrico.Engine.Model.Examples.StarDeltaProject());
        var single = SchematicImport.Analyze(Simulador.Electrico.Engine.Model.Examples.StarDelta());
        Assert.DoesNotContain(multi.Devices, d => d.Tag is "L1" or "N");
        Assert.Equal(single.Devices.Count, multi.Devices.Count);
        Assert.Equal(single.Nets.Count, multi.Nets.Count);
    }
}

public class SchematicWireNumberTests
{
    [Fact]
    public void ElTableroUsaLosNumerosDeHiloDelEsquema()
    {
        var s = Simulador.Electrico.Engine.Model.Examples.StarDelta();
        Simulador.Electrico.Engine.Model.WireNumbering.Apply(s, Simulador.Electrico.Engine.Catalog.ElementCatalog.Default,
            Simulador.Electrico.Engine.Model.WireNumberingMode.PageColumn);
        var a = SchematicImport.Analyze(s);
        var expected = s.Wires.Select(w => w.Number).ToHashSet();
        Assert.All(a.Nets, n => Assert.Contains(n.Number, expected));
    }
}
