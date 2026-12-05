using Simulador.Tableros.Import;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Tests;

/// <summary>Las dos maneras de trabajar con un plano: montar desde el plano, o armar el panel y enlazarlo después.</summary>
public class PlanLinkTests
{
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plano-ejemplo.pdf");

    private static PanelDocument FromPlan() => PlanImporter.Import(Fixture).Document;

    /// <summary>Panel armado a mano: los mismos tipos de aparato que el plano, con otras designaciones y sin hilos.</summary>
    private static PanelDocument HandMade(PanelDocument plan)
    {
        var doc = new PanelDocument { Name = "Mi panel" };
        doc.Rails.Add(new DinRail { X = 45, Y = 100, Length = doc.Enclosure.PlateWidth - 90 });
        doc.Rails.Add(new DinRail { X = 45, Y = 300, Length = doc.Enclosure.PlateWidth - 90 });
        var n = 0;
        foreach (var p in plan.OnPlate.Where(d => d.Kind != "barra_pe"))
        {
            var d = DeviceLibrary.Create(p.Kind, $"A{++n}");
            doc.Devices.Add(d);
            AutoLayout.PlaceInFreeSpot(doc, d);
        }
        return doc;
    }

    [Fact]
    public void AlMontarDesdeElPlanoCadaAparatoQuedaEnlazadoYGuardaElPlano()
    {
        var doc = FromPlan();
        Assert.NotNull(doc.Plan);
        Assert.Equal("plano-ejemplo.pdf", doc.Plan!.FileName);
        Assert.All(doc.Devices, d => Assert.Equal(d.Tag, d.PlanTag));
        var wires = doc.Wires.Count;
        Assert.True(wires > 0);
        // Rehacer los hilos desde el plano da los mismos.
        PlanLinker.Rewire(doc);
        Assert.Equal(wires, doc.Wires.Count);
        Assert.DoesNotContain(PanelChecks.Run(doc), c => c.Message.Contains("no están enlazados"));
    }

    [Fact]
    public void MontaElPlanoEnElArmarioQueSeElige()
    {
        var doc = FromPlan();
        var wires = doc.Wires.Count;
        var model = EnclosureCatalog.Candidates("Rittal", doubleFront: false).First(m => m.Width >= 800 && m.Height >= 1000);
        Assert.True(new EnclosureChoice(false, model, 0, 0, 0, false).ArrangeIn(doc));
        Assert.Equal("Rittal", doc.Enclosure.Brand);
        Assert.Equal(model.Reference, doc.Enclosure.Reference);
        Assert.Equal(wires, doc.Wires.Count);
        Assert.DoesNotContain(PanelChecks.Run(doc), c => c.Level == CheckLevel.Error && c.Message.Contains("fuera de la placa"));

        // A medida y con doble frente: hay aparatos en las dos placas.
        new EnclosureChoice(false, null, 600, 1800, 600, true).ArrangeIn(doc);
        Assert.True(doc.Enclosure.DoubleFront);
        Assert.Equal((600.0, 1800.0, 600.0), (doc.Enclosure.Width, doc.Enclosure.Height, doc.Enclosure.Depth));
        Assert.Null(doc.Enclosure.Brand);
        Assert.NotEmpty(doc.PlateOf(true));
    }

    [Fact]
    public void ElPanelArmadoAManoSeEnlazaUnoAUnoYLeLleganSusHilos()
    {
        var plan = FromPlan();
        var doc = HandMade(plan);
        var before = doc.Devices.ToDictionary(d => d.Id, d => (d.X, d.Y));
        PlanLinker.Attach(doc, plan.Plan!, linkAll: false);
        PlanLinker.Rewire(doc);
        Assert.Empty(doc.Wires);
        Assert.Contains(PanelChecks.Run(doc), c => c.Message.Contains("no están enlazados"));

        // «A3 es KM1 en el plano».
        var km1 = plan.FindTag("KM1")!;
        var mine = doc.Devices.First(d => d.Kind == km1.Kind);
        var msg = PlanLinker.Link(doc, mine, "KM1");
        Assert.Contains("KM1", msg);
        Assert.Equal("KM1", mine.Tag);
        Assert.Equal("KM1", mine.PlanTag);
        Assert.All(km1.Terminals, t => Assert.NotNull(mine.Terminal(t.Label)));

        // Enlazo todos los demás por tipo: los hilos del plano aparecen entre ellos.
        foreach (var p in plan.OnPlate.Where(d => d.Kind != "barra_pe" && d.Tag != "KM1"))
            PlanLinker.Link(doc, doc.Devices.First(d => d.PlanTag is null && d.Kind == p.Kind), p.Tag);
        Assert.NotEmpty(doc.Wires);
        Assert.All(doc.Wires, w => Assert.True(doc.FindTag(w.From.Tag)?.PlanTag is not null && doc.FindTag(w.To.Tag)?.PlanTag is not null));
        // Nada se ha movido.
        Assert.All(doc.Devices.Where(d => before.ContainsKey(d.Id)), d => Assert.Equal(before[d.Id], (d.X, d.Y)));

        // Quitar el enlace quita sus hilos.
        PlanLinker.Unlink(doc, mine);
        Assert.DoesNotContain(doc.Wires, w => w.From.Tag == "KM1" || w.To.Tag == "KM1");
    }

    [Fact]
    public void EnlazarDosVecesLaMismaDesignacionDejaSoloElUltimo()
    {
        var plan = FromPlan();
        var doc = HandMade(plan);
        PlanLinker.Attach(doc, plan.Plan!, linkAll: false);
        var a = DeviceLibrary.Create("contactor", "KX1");
        var b = DeviceLibrary.Create("contactor", "KX2");
        doc.Devices.AddRange([a, b]);
        PlanLinker.Link(doc, a, "KM1");
        PlanLinker.Link(doc, b, "KM1");
        Assert.Null(a.PlanTag);
        Assert.NotEqual("KM1", a.Tag);
        Assert.Equal("KM1", b.Tag);
        Assert.Same(b, PlanLinker.LinkedTo(doc, "KM1"));
    }

    [Fact]
    public void EnlazaSolosLosQueCoincidenYPoneLosQueFaltan()
    {
        var plan = FromPlan();
        var doc = HandMade(plan);
        var q = doc.Devices.First(d => d.Kind == "magnetotermico");
        q.Tag = "Q1";
        PlanLinker.Attach(doc, plan.Plan!, linkAll: false);
        Assert.Equal(1, PlanLinker.AutoLink(doc));
        Assert.Equal("Q1", q.PlanTag);

        var added = PlanLinker.AddFromPlan(doc, "H1", rear: false);
        Assert.Equal("H1", added.Tag);
        Assert.Equal("H1", added.PlanTag);
        Assert.Equal(DeviceLocation.Door, added.Location);
        Assert.Contains(added, doc.Devices);
    }

    [Fact]
    public void LosEnlacesSeGuardanConElTablero()
    {
        var plan = FromPlan();
        var doc = HandMade(plan);
        PlanLinker.Attach(doc, plan.Plan!, linkAll: false);
        PlanLinker.Link(doc, doc.Devices.First(d => d.Kind == "contactor"), "KM1");
        var back = PanelDocument.FromJson(doc.ToJson());
        Assert.NotNull(back.Plan);
        Assert.Equal(plan.Plan!.Devices.Count, back.Plan!.Devices.Count);
        Assert.Equal("KM1", back.FindTag("KM1")!.PlanTag);
        PlanLinker.Rewire(back);
        Assert.Equal(doc.Wires.Count, back.Wires.Count);
    }
}
