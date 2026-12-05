using Simulador.Tableros.Model;
using Xunit;

namespace Simulador.Tableros.Tests;

public sealed class PlacementTests
{
    private static PanelDevice Dev(string tag, double x, double y, double w = 18, double h = 85) =>
        new() { Tag = tag, X = x, Y = y, Width = w, Height = h };

    [Fact]
    public void El_punto_de_agarre_lleva_esa_parte_a_la_cota()
    {
        var d = Dev("KM1", 0, 0, 45, 85);
        Assert.True(Placement.Set(d, Grip.Center, 100, 200));
        Assert.Equal((77.5, 157.5), (d.X, d.Y));
        Assert.Equal((100, 200), Placement.Get(d, Grip.Center));
        Placement.Set(d, Grip.BottomRight, 300, 300);
        Assert.Equal((255, 215), (d.X, d.Y));
        Assert.Equal((255, 215), Placement.Get(d, Grip.TopLeft));
    }

    [Fact]
    public void Lo_bloqueado_no_se_mueve()
    {
        var d = Dev("Q1", 10, 10);
        d.LockPosition = true;
        Assert.False(Placement.Set(d, Grip.TopLeft, 50, 50));
        Assert.Equal((10, 10), (d.X, d.Y));
    }

    [Fact]
    public void Repetir_hace_copias_en_fila_con_nombres_nuevos()
    {
        var doc = new PanelDocument();
        var d = Dev("KM1", 20, 100);
        d.PlanTag = "K1";
        doc.Devices.Add(d);
        var copies = Placement.Repeat(doc, d, 3, 45, 0);
        Assert.Equal(3, copies.Count);
        Assert.Equal(["KM1", "KM2", "KM3", "KM4"], doc.Devices.Select(x => x.Tag));
        Assert.Equal([65.0, 110, 155], copies.Cast<PanelDevice>().Select(x => x.X));
        Assert.All(copies.Cast<PanelDevice>(), c => { Assert.Equal(100, c.Y); Assert.Null(c.PlanTag); Assert.NotEqual(d.Id, c.Id); });
        Assert.Equal(4, doc.Devices.Select(x => x.Id).Distinct().Count());
    }

    [Fact]
    public void Repetir_carriles_y_canaletas()
    {
        var doc = new PanelDocument();
        var r = new DinRail { X = 10, Y = 50, Length = 400 };
        doc.Rails.Add(r);
        Placement.Repeat(doc, r, 2, 0, 150);
        Assert.Equal([50.0, 200, 350], doc.Rails.Select(x => x.Y));
        var k = new Duct { X = 0, Y = 0, Length = 300, Vertical = true };
        doc.Ducts.Add(k);
        Placement.Repeat(doc, k, 1, 260, 0);
        Assert.Equal(260, doc.Ducts[1].X);
    }

    [Fact]
    public void Alinear_con_el_primero_seleccionado()
    {
        var a = Dev("A", 10, 100, 20, 80);
        var b = Dev("B", 50, 130, 20, 40);
        var c = Dev("C", 90, 90, 20, 100);
        Assert.Equal(1, Placement.Align([a, b, c], AlignKind.CenterY)); // C ya estaba centrado
        Assert.Equal(120, b.Y);
        Assert.Equal(90, c.Y);
        Placement.Align([a, b, c], AlignKind.Bottom);
        Assert.Equal(140, b.Y);
        Assert.Equal(80, c.Y);
        Placement.Align([b, a], AlignKind.Left);
        Assert.Equal(50, a.X);
    }

    [Fact]
    public void Repartir_deja_el_mismo_hueco_y_quietos_los_extremos()
    {
        var a = Dev("A", 0, 0, 20);
        var b = Dev("B", 25, 0, 20);
        var c = Dev("C", 100, 0, 40);
        var d = Dev("D", 200, 0, 20);
        Assert.Equal(2, Placement.Distribute([d, b, a, c], horizontal: true));
        // Hueco = (220 - 0 - 100) / 3 = 40
        Assert.Equal(0, a.X);
        Assert.Equal(60, b.X);
        Assert.Equal(120, c.X);
        Assert.Equal(200, d.X);
    }

    [Fact]
    public void El_arbol_pone_cada_aparato_en_su_carril()
    {
        var doc = PanelBuilder.Examples[0].Create();
        var root = CabinetTree.Build(doc);
        var plate = root.Children.First(n => n.Text.StartsWith("Placa de montaje"));
        var rails = plate.Children.Where(n => n.Item is DinRail).ToList();
        Assert.Equal(doc.Rails.Count, rails.Count);
        var leaves = Leaves(root).Select(n => n.Item).OfType<PanelDevice>().ToList();
        Assert.Equal(doc.Devices.Count, leaves.Count);          // ninguno falta
        Assert.Equal(doc.Devices.Count, leaves.Distinct().Count()); // ninguno repetido
        Assert.Contains(root.Children, n => n.Text.StartsWith("Puerta"));
        foreach (var rail in rails)
            foreach (var leaf in rail.Children)
                Assert.True(((PanelDevice)leaf.Item!).OnRail);
    }

    private static IEnumerable<CabinetNode> Leaves(CabinetNode n) =>
        n.Children.Count == 0 ? [n] : n.Children.SelectMany(Leaves);
}
