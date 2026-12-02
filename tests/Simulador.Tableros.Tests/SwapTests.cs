using Simulador.Electrico.Engine.Model;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Tests;

public class SwapTests
{
    [Fact]
    public void ElBuscadorEncuentraPorTrozosDeReferenciaDescripcionYTipo()
    {
        Assert.Contains(DeviceSwap.Search("lc1d"), i => i.Reference == "LC1D09BD");
        Assert.Contains(DeviceSwap.Search("schneider contactor"), i => i.Reference == "LC1D09BD");
        // Sin acentos ni mayúsculas, y con guiones o espacios de más.
        Assert.Contains(DeviceSwap.Search("PROTECCION sobrevelocidad"), i => i.Reference == "ProTech-TPS");
        Assert.Contains(DeviceSwap.Search("1606 xls 240"), i => i.Reference == "1606-XLS240E");
        Assert.All(DeviceSwap.Search(null, "contactor"), i => Assert.Equal("contactor", i.Kind));
        Assert.Equal(ManufacturerCatalog.All.Count, DeviceSwap.Search("").Count);
        Assert.Empty(DeviceSwap.Search("no-existe-xyz"));
        // Lo que coincide en la referencia va delante.
        Assert.Equal("1606-XLS480E", DeviceSwap.Search("XLS480")[0].Reference);
    }

    [Fact]
    public void AlCambiarloConservaDesignacionBornesCablesYSitio()
    {
        var doc = PanelBuilder.FromSchematic(Examples.DirectOnLine());
        var km = doc.FindTag("KM1")!;
        var (id, x, cy, rear) = (km.Id, km.X, km.CenterY(), km.Rear);
        var terminals = km.Terminals.Select(t => t.Label).ToList();
        var wires = doc.Wires.Where(w => w.From.Tag == "KM1" || w.To.Tag == "KM1").Select(w => $"{w.From}-{w.To}").ToList();
        Assert.NotEmpty(wires);

        var item = ManufacturerCatalog.Find("Schneider Electric LC1D09BD")!;
        var r = DeviceSwap.Replace(doc, km, item);

        Assert.Same(km, doc.FindTag("KM1"));
        Assert.Equal(id, km.Id);
        Assert.Equal("Schneider Electric LC1D09BD", km.Reference);
        Assert.Equal((item.Width, item.Height, item.Depth), (km.Width, km.Height, km.Depth));
        Assert.Equal(x, km.X);
        Assert.Equal(cy, km.CenterY(), 1);
        Assert.Equal(rear, km.Rear);
        Assert.Equal(terminals, km.Terminals.Select(t => t.Label).ToList());
        Assert.Equal(wires, doc.Wires.Where(w => w.From.Tag == "KM1" || w.To.Tag == "KM1").Select(w => $"{w.From}-{w.To}").ToList());
        Assert.Contains("KM1", r.Message);
        Assert.Contains("LC1D09BD", r.Message);
    }

    [Fact]
    public void SiEsMasAnchoCorreALosDeSuDerechaOAvisa()
    {
        var doc = PanelBuilder.FromSchematic(Examples.DirectOnLine());
        var q1 = doc.FindTag("Q1")!;
        var wide = ManufacturerCatalog.Find("Allen-Bradley 1606-XLS480E")!;
        var r = DeviceSwap.Replace(doc, q1, wide);

        Assert.Equal(82, q1.Width);
        Assert.Equal("fuente", q1.Kind);
        Assert.Contains(r.Warnings, w => w.Contains("Ahora es"));
        var clash = doc.PlateOf(q1.Rear).Where(o => o != q1 && o.Overlaps(q1)).ToList();
        Assert.True(clash.Count == 0 || r.Warnings.Any(w => w.Contains("encima")), string.Join(", ", clash.Select(c => c.Tag)));
        Assert.DoesNotContain(doc.PlateOf(false), a => doc.PlateOf(false).Any(b => a != b && a != q1 && b != q1 && a.Overlaps(b)));
    }

    [Fact]
    public void ActualizarDesdeElEsquemaNoDeshaceElCambio()
    {
        var schematic = Examples.DirectOnLine();
        var doc = PanelBuilder.FromSchematic(schematic);
        var q1 = doc.FindTag("Q1")!;
        DeviceSwap.Replace(doc, q1, ManufacturerCatalog.Find("Allen-Bradley 1606-XLS240E")!);
        var (x, y) = (q1.X, q1.Y);

        PanelBuilder.UpdateFromSchematic(doc, schematic.Clone());

        var again = doc.FindTag("Q1")!;
        Assert.Equal("Allen-Bradley 1606-XLS240E", again.Reference);
        Assert.Equal("fuente", again.Kind);
        Assert.Equal((x, y), (again.X, again.Y));
        Assert.Equal((60.0, 124.0), (again.Width, again.Height));
    }
}

internal static class SwapTestExtensions
{
    public static double CenterY(this PanelDevice d) => d.Y + d.Height / 2;
}
