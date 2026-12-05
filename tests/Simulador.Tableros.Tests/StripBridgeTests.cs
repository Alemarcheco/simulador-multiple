using Simulador.Electrico.Engine.Model;
using Simulador.Tableros.Model;
using Xunit;

namespace Simulador.Tableros.Tests;

public sealed class StripBridgeTests
{
    /// <summary>Dos motores en paralelo detrás del mismo contactor: cada fase llega a los dos.</summary>
    private static Schematic TwoMotors()
    {
        var b = new SchematicBuilder("Dos motores");
        var red = b.Add("red_3f", "XS1", 0, 0);
        var q1 = b.Add("guardamotor", "Q1", 0, 5);
        var km = b.Add("contactos_principales", "KM1", 0, 12);
        var m1 = b.Add("motor_3f", "M1", 0, 20);
        var m2 = b.Add("motor_3f", "M2", 10, 20);
        b.Wire(red, "L1", q1, "1").Wire(red, "L2", q1, "3").Wire(red, "L3", q1, "5");
        b.Wire(q1, "2", km, "1").Wire(q1, "4", km, "3").Wire(q1, "6", km, "5");
        b.Wire(km, "2", m1, "U").Wire(km, "4", m1, "V").Wire(km, "6", m1, "W");
        b.Wire(m1, "U", m2, "U").Wire(m1, "V", m2, "V").Wire(m1, "W", m2, "W");
        return b.Schematic.EnsurePages();
    }

    [Fact]
    public void Sin_puentes_los_dos_cables_comparten_borne()
    {
        var a = SchematicImport.Analyze(TwoMotors());
        var m1 = a.Cables.Single(c => c.Target == "M1");
        var m2 = a.Cables.Single(c => c.Target == "M2");
        Assert.Equal(m1.Terminals, m2.Terminals);
        Assert.Empty(a.Bridges);
    }

    [Fact]
    public void Con_puentes_cada_cable_tiene_su_borne_y_se_puentean_los_vecinos()
    {
        var a = SchematicImport.Analyze(TwoMotors(), stripSettings: new StripSettings { Bridges = true });
        var m1 = a.Cables.Single(c => c.Target == "M1");
        var m2 = a.Cables.Single(c => c.Target == "M2");
        Assert.Empty(m1.Terminals.Intersect(m2.Terminals));
        Assert.Equal(3, a.Bridges.Count);
        var x1 = a.Devices.Single(d => d.Tag == "X1");
        var labels = x1.Terminals.Select(t => t.Label).Distinct().ToList();
        Assert.Equal(6, labels.Count);
        foreach (var bridge in a.Bridges)
        {
            Assert.Equal("X1", bridge.Strip);
            Assert.Equal(labels.IndexOf(bridge.A) + 1, labels.IndexOf(bridge.B)); // vecinos
        }
    }

    [Fact]
    public void Los_bornes_puenteados_no_llevan_hilo_por_dentro()
    {
        var doc = PanelBuilder.FromSchematic(TwoMotors());
        Assert.True(doc.Strips.Bridges);
        Assert.Equal(3, doc.Bridges.Count);
        foreach (var b in doc.Bridges)
        {
            Assert.Contains(doc.Wires, w => w.From == new WireEnd("X1", b.A) || w.To == new WireEnd("X1", b.A));
            Assert.DoesNotContain(doc.Wires, w => w.From == new WireEnd("X1", b.B) || w.To == new WireEnd("X1", b.B));
        }
        var plan = Reports.TerminalPlan(doc);
        Assert.Contains(plan.Rows, r => r[1] == doc.Bridges[0].B && r[6].Contains(doc.Bridges[0].A));
    }

    [Fact]
    public void Bornes_de_reserva_al_final_de_X1()
    {
        var a = SchematicImport.Analyze(TwoMotors(), stripSettings: new StripSettings { Spares = 2 });
        var x1 = a.Devices.Single(d => d.Tag == "X1");
        Assert.Equal(5, x1.Terminals.Select(t => t.Label).Distinct().Count());
        Assert.Contains("2 de reserva", x1.Description);
    }

    [Fact]
    public void Los_tableros_guardados_antes_siguen_sin_puentes()
    {
        // Un archivo de antes no trae «strips» ni «bridges».
        var node = System.Text.Json.Nodes.JsonNode.Parse(PanelBuilder.FromSchematic(TwoMotors()).ToJson())!.AsObject();
        node.Remove("strips");
        node.Remove("bridges");
        var doc = PanelDocument.FromJson(node.ToJsonString());
        Assert.False(doc.Strips.Bridges);
        DuctRouter.Rebuild(doc);
        Assert.Empty(doc.Bridges);
    }
}
