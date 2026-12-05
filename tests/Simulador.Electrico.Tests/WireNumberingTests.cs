using Simulador.Electrico.Engine.Catalog;
using Simulador.Electrico.Engine.Model;
using Xunit;

namespace Simulador.Electrico.Tests;

public sealed class WireNumberingTests
{
    [Fact]
    public void Cada_potencial_lleva_un_numero_y_la_acometida_su_nombre()
    {
        var s = Examples.StarDeltaProject();
        var n = WireNumbering.Apply(s, ElementCatalog.Default, WireNumberingMode.Sequential);

        Assert.True(n > 5);
        Assert.All(s.Wires, w => Assert.False(string.IsNullOrEmpty(w.Number)));
        // Los conductores unidos llevan el mismo número; la acometida y lo que pasa por las flechas, su nombre.
        var red = s.Elements.Single(e => e.Tag == "XS1");
        Assert.Contains(s.Wires, w => w.A.Element == red.Id && w.A.Terminal == "L1" && w.Number == "L1");
        var fuse = s.Elements.Single(e => e.Tag == "F3");
        Assert.Equal("L1", s.Wires.Single(w => w.B.Element == fuse.Id && w.B.Terminal == "1").Number);
        var numbers = s.Wires.Select(w => w.Number).Distinct().ToList();
        Assert.Equal(n, numbers.Count);
        Assert.Contains("1", numbers);

        var back = Schematic.FromJson(s.ToJson());
        Assert.Equal(s.Wires.Select(w => w.Number), back.Wires.Select(w => w.Number));
    }

    [Fact]
    public void Por_hoja_y_columna_el_numero_dice_donde_empieza()
    {
        var s = Examples.StarDeltaProject();
        WireNumbering.Apply(s, ElementCatalog.Default, WireNumberingMode.PageColumn);
        var others = s.Wires.Select(w => w.Number!).Where(x => x is not ("L1" or "L2" or "L3" or "N" or "PE")).Distinct().ToList();
        Assert.NotEmpty(others);
        Assert.All(others, x => Assert.Matches(@"^[23]\d\d(\.\d+)?$", x));
        WireNumbering.Clear(s);
        Assert.All(s.Wires, w => Assert.Null(w.Number));
    }
}
