using Simulador.Electrico.Engine.Catalog;
using Simulador.Electrico.Engine.Model;
using Simulador.Electrico.Engine.Sim;
using Xunit;

namespace Simulador.Electrico.Tests;

public sealed class MacroTests
{
    [Fact]
    public void Una_macro_guarda_los_simbolos_y_solo_los_conductores_de_dentro()
    {
        var s = Examples.DirectOnLine().EnsurePages();
        var pick = s.Elements.Where(e => e.Tag is "S1" or "S2" || e.Type == "bobina_contactor").ToList();
        var m = SchematicMacro.Create(s, pick, "Mando");
        Assert.Equal(3, m.Elements.Count);
        Assert.Equal(0, m.Elements.Min(e => e.X));
        Assert.Equal(0, m.Elements.Min(e => e.Y));
        Assert.All(m.Wires, w => Assert.Contains(m.Elements, e => e.Id == w.A.Element));
        Assert.Equal(2, m.Wires.Count); // S1→S2 y S2→KM1; los que van a S0, KM1 13-14 o H1 se quedan fuera
        Assert.True(m.Width > 0 && m.Height > 0);

        var back = SchematicMacro.FromJson(m.ToJson());
        Assert.Equal(m.Elements.Count, back.Elements.Count);
        Assert.Equal(m.Wires.Count, back.Wires.Count);
    }

    [Fact]
    public void Al_ponerla_otra_vez_toma_nombres_libres_y_la_bobina_sigue_con_su_contacto()
    {
        var s = new Schematic().EnsurePages();
        var page = s.Pages[0].Id;
        var m = BuiltInMacros.All.Single(x => x.Name.StartsWith("Marcha-paro"));
        var first = m.Insert(s, page, 0, 0);
        var second = m.Insert(s, page, 20, 0);
        Assert.Equal(["S1", "S2", "KM1", "KM1"], first.Select(e => e.Tag));
        Assert.Equal(["S3", "S4", "KM2", "KM2"], second.Select(e => e.Tag));
        Assert.All(second, e => { Assert.Equal(page, e.PageId); Assert.True(e.X >= 20); });
        Assert.Equal(2 * m.Wires.Count, s.Wires.Count);
        Assert.DoesNotContain(s.Wires, w => first.Any(e => e.Id == w.A.Element) && second.Any(e => e.Id == w.B.Element));
    }

    [Fact]
    public void Las_flechas_y_bornes_conservan_su_nombre()
    {
        var s = new Schematic().EnsurePages();
        var page = s.Pages[0].Id;
        var supply = BuiltInMacros.All.Single(x => x.Name.StartsWith("Alimentación"));
        supply.Insert(s, page, 0, 0);
        var again = supply.Insert(s, page, 0, 20);
        Assert.Contains(again, e => e.Tag == "L1" && e.Type == "flecha_potencial");
        Assert.Contains(again, e => e.Tag == "XN");
        Assert.Contains(again, e => e.Tag == "F4");
    }

    [Fact]
    public void La_salida_a_motor_funciona_con_la_red_en_otra_hoja()
    {
        var s = new Schematic().EnsurePages();
        var power = s.Pages[0];
        var feeder = new SchematicPage { Name = "Salida M1" };
        s.Pages.Add(feeder);
        var red = new PlacedElement { Type = "red_3f", Tag = "XS1", X = 0, Y = 0, PageId = power.Id };
        s.Elements.Add(red);
        foreach (var (name, i) in new[] { "L1", "L2", "L3" }.Select((n, i) => (n, i)))
        {
            var link = new PlacedElement { Type = "flecha_potencial", Tag = name, X = 10, Y = 2 * i, PageId = power.Id };
            s.Elements.Add(link);
            s.Wires.Add(new Wire { A = new TerminalRef(red.Id, name), B = new TerminalRef(link.Id, "1") });
        }
        var added = BuiltInMacros.All.Single(x => x.Name.StartsWith("Salida a motor")).Insert(s, feeder.Id, 0, 0);
        var km = added.Single(e => e.Type == "contactos_principales");
        // Sin bobina el contactor no cierra, pero el guardamotor ya tiene tensión por las flechas.
        var sim = new Simulator(s);
        sim.Run(0.1);
        var q1 = added.Single(e => e.Type == "guardamotor");
        Assert.True(sim.TerminalVoltage(q1.Id, "2") > 100);
        Assert.True(sim.TerminalVoltage(km.Id, "2") < 1);
    }

    [Fact]
    public void Siguiente_nombre_libre()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "KM1", "KM2", "X" };
        Assert.Equal("KM3", SchematicMacro.NextFree("KM1", used));
        Assert.Equal("X1", SchematicMacro.NextFree("X", used));
        Assert.Equal("F3.2", SchematicMacro.NextFree("F3.1", used));
    }
}
