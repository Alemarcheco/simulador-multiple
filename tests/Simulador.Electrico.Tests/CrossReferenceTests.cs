using Simulador.Electrico.Engine.Catalog;
using Simulador.Electrico.Engine.Model;
using Simulador.Electrico.Engine.Sim;
using Xunit;

namespace Simulador.Electrico.Tests;

public sealed class CrossReferenceTests
{
    private static PlacedElement El(Schematic s, string tag, string type) => s.Elements.Single(e => e.Tag == tag && e.Type == type);

    [Fact]
    public void Las_flechas_de_potencial_llevan_la_alimentacion_a_la_hoja_de_mando()
    {
        var s = Examples.StarDeltaProject();
        Assert.Equal(3, s.Pages.Count);
        Assert.DoesNotContain(s.Wires, w => s.Find(w.A.Element)!.PageId != s.Find(w.B.Element)!.PageId);

        var sim = new Simulator(s);
        var s2 = El(s, "S2", "pulsador_na");
        sim.PointerDown(s2.Id);
        sim.Run(0.2);
        sim.PointerUp(s2.Id);
        sim.Run(0.1);
        Assert.True(sim.Status(El(s, "KM1", "bobina_contactor").Id).Actuated, "el mando recibe L1 y N por las flechas");
        sim.Run(5);
        Assert.True(sim.Status(El(s, "KM3", "bobina_contactor").Id).Actuated);
    }

    [Fact]
    public void Sin_flecha_de_vuelta_el_mando_queda_sin_tension()
    {
        var s = Examples.StarDeltaProject();
        s.Elements.RemoveAll(e => e.Type == "flecha_potencial" && e.Tag == "N" && e.PageId == s.Pages.Single(p => p.Name == "Mando").Id);
        var sim = new Simulator(s);
        var s2 = El(s, "S2", "pulsador_na");
        sim.PointerDown(s2.Id);
        sim.Run(0.2);
        Assert.False(sim.Status(El(s, "KM1", "bobina_contactor").Id).Actuated);
    }

    [Fact]
    public void La_bobina_sabe_en_que_hoja_y_columna_estan_sus_contactos()
    {
        var s = Examples.StarDeltaProject();
        var catalog = ElementCatalog.Default;
        var coil = El(s, "KM1", "bobina_contactor");
        var contacts = CrossReferences.ContactsOf(s, catalog, coil);

        Assert.Contains(contacts, c => c.Kind == "Principal" && c.Where == "/2.1");
        Assert.Contains(contacts, c => c.Kind == "NA" && c.Where.StartsWith("/3."));
        var main = El(s, "KM1", "contactos_principales");
        Assert.Equal(coil, CrossReferences.CoilOf(s, catalog, main));
        Assert.Equal(CrossReferences.Location(s, coil), $"/3.{coil.X / 10 + 1}");

        var l1 = s.Elements.Single(e => e.Type == "flecha_potencial" && e.Tag == "L1" && e.PageId == s.Pages[1].Id);
        var target = Assert.Single(CrossReferences.LinkTargets(s, catalog, l1));
        Assert.Equal(s.Pages[2].Id, target.PageId);
    }
}
