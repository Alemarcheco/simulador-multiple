using Simulador.Civil.Model;
using Simulador.Core.Building;

namespace Simulador.Civil.Tests;

public class CopiarElementosTests
{
    [Fact]
    public void CopiarUnMuroNoCambiaElOriginal()
    {
        var doc = BuildingTemplates.Casa();
        var antes = doc.Walls.ToList();
        var muro = doc.Walls.OrderByDescending(w => w.Length).First(w => Math.Abs(w.Start.X - w.End.X) < 1e-6 && w.Start.X > 1 && w.Start.X < 9);
        string? id = null;
        doc.Edit(ed => id = ed.AddCopy(muro, new Point2(-1, 0), muro.LevelId));
        doc.EditLive(ed => ed.MoveCopy(id!, muro, new Point2(-1.5, 0)));
        Assert.Equal(antes.Count + 1, doc.Walls.Count);
        foreach (var w in antes) Assert.Contains(w, doc.Walls);
        var copia = doc.Walls.Single(w => w.Id == id);
        Assert.Equal(muro.Start.X - 1.5, copia.Start.X, 6);
        doc.Undo();
        Assert.Equal(antes, doc.Walls.ToList());
    }

    [Fact]
    public void CopiarUnaColumnaYUnTomacorriente()
    {
        var doc = BuildingTemplates.CasaConInstalaciones();
        var f = doc.Fixtures.First(x => x.HostId is not null);
        string? id = null;
        doc.Edit(ed => id = ed.AddCopy(f, new Point2(0.3, 0), f.LevelId));
        Assert.NotNull(id);
        var copia = doc.Fixtures.Single(x => x.Id == id);
        Assert.NotEqual(f.ComponentId, copia.ComponentId);
        Assert.Equal(f.Kind, copia.Kind);
    }
}
