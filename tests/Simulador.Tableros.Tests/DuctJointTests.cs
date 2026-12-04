using Simulador.Tableros.Model;
using Simulador.Tableros.Rendering;

namespace Simulador.Tableros.Tests;

public class DuctJointTests
{
    /// <summary>Esquina arriba a la izquierda como la deja la distribución automática: la de arriba sigue, la lateral se para debajo.</summary>
    private static (PanelDocument Doc, Duct H, Duct V) Corner()
    {
        var doc = new PanelDocument();
        var h = new Duct { X = 0, Y = 0, Length = 600, Width = 60 };
        var v = new Duct { X = 0, Y = 60, Length = 800, Width = 40, Vertical = true };
        doc.Ducts.Add(h);
        doc.Ducts.Add(v);
        return (doc, h, v);
    }

    [Fact]
    public void EncuentraLaEsquinaYCómoEstáCortada()
    {
        var (doc, h, v) = Corner();
        var c = Assert.Single(DuctJoints.Corners(doc, false));
        Assert.Same(h, c.H);
        Assert.False(c.HAtEnd);
        Assert.False(c.VAtEnd);
        Assert.Equal(CornerBody.PasaHorizontal, DuctJoints.BodyOf(c));
        Assert.Equal(c, DuctJoints.CornerAt(doc, v, false));
        Assert.Null(DuctJoints.CornerAt(doc, v, true));
    }

    [Fact]
    public void UnaTNoEsEsquina()
    {
        var doc = new PanelDocument();
        doc.Ducts.Add(new Duct { X = 0, Y = 0, Length = 400, Width = 40, Vertical = true });
        doc.Ducts.Add(new Duct { X = 40, Y = 200, Length = 300, Width = 40 });
        Assert.Empty(DuctJoints.Corners(doc, false));
    }

    [Fact]
    public void EnDiagonalLasDosLleganALaEsquinaDeFuera()
    {
        var (doc, h, v) = Corner();
        var c = DuctJoints.Corners(doc, false).Single();
        DuctJoints.Apply(c, CornerBody.Diagonal, coverDiagonal: true);
        // La lateral sube hasta arriba del todo; la de arriba no cambia (ya llegaba).
        Assert.Equal((0.0, 860.0), (v.Y, v.Length));
        Assert.Equal((0.0, 600.0), (h.X, h.Length));
        Assert.Equal(DuctCut.Diagonal, v.StartCut);
        Assert.Equal(DuctCut.Diagonal, h.CoverStartCut);
        c = DuctJoints.Corners(doc, false).Single();
        Assert.Equal(CornerBody.Diagonal, DuctJoints.BodyOf(c));

        // Inglete: el borde de fuera llega a la esquina (0) y el de dentro se para en el cuadro.
        var hs = DuctJoints.Shape(doc, h, false);
        Assert.Equal((0.0, 40.0), (hs.S0, hs.SW));
        var vs = DuctJoints.Shape(doc, v, false);
        Assert.Equal((0.0, 60.0), (vs.S0, vs.SW));
        // El corte de las dos va por la misma diagonal: de (0,0) a (40,60).
        var ho = DuctJoints.Outline(doc, h);
        Assert.Contains((0.0, 0.0), ho);
        Assert.Contains((40.0, 60.0), ho);
        var vo = DuctJoints.Outline(doc, v);
        Assert.Contains((0.0, 0.0), vo);
        Assert.Contains((40.0, 60.0), vo);
    }

    [Fact]
    public void RectoSigueLaVerticalYTapaEnDiagonal()
    {
        var (doc, h, v) = Corner();
        var c = DuctJoints.Corners(doc, false).Single();
        DuctJoints.Apply(c, CornerBody.PasaVertical, coverDiagonal: true);
        Assert.Equal((40.0, 560.0), (h.X, h.Length));
        Assert.Equal((0.0, 860.0), (v.Y, v.Length));
        c = DuctJoints.Corners(doc, false).Single();
        Assert.Equal(CornerBody.PasaVertical, DuctJoints.BodyOf(c));
        Assert.True(DuctJoints.CoverDiagonal(c));
        // La canaleta horizontal empieza recta en x = 40, pero su tapa se corta en diagonal sobre la vertical.
        var body = DuctJoints.Shape(doc, h, false);
        Assert.Equal((0.0, 0.0), (body.S0, body.SW));
        var cover = DuctJoints.Shape(doc, h, true);
        Assert.Equal((-40.0, 0.0), (cover.S0, cover.SW));

        // Y de vuelta a recto siguiendo la horizontal.
        DuctJoints.Apply(c, CornerBody.PasaHorizontal, coverDiagonal: false);
        Assert.Equal((0.0, 600.0), (h.X, h.Length));
        Assert.Equal((60.0, 800.0), (v.Y, v.Length));
    }

    [Fact]
    public void CambiarElLargoPorUnaPunta()
    {
        var k = new Duct { X = 100, Y = 50, Length = 300 };
        DuctJoints.SetEnd(k, atEnd: true, 450);
        Assert.Equal((100.0, 450.0), (k.X, k.Length));
        // Por el principio: se mueve X y el final se queda donde estaba (550).
        DuctJoints.SetEnd(k, atEnd: false, -50);
        Assert.Equal((50.0, 500.0), (k.X, k.Length));
        // Nunca más corta que el mínimo.
        DuctJoints.SetEnd(k, atEnd: false, 1000);
        Assert.Equal(DuctJoints.MinLength, k.Length);
        Assert.Equal(550.0, k.X + k.Length);
    }

    [Fact]
    public void ElCorteSeGuardaYSeDibujaEn3D()
    {
        var (doc, h, v) = Corner();
        var plain = PanelScene.Build(doc, null, new PanelSceneOptions(0, ShowEnclosure: false, ShowWires: false, ShowDoor: false)).Triangles.Count;
        DuctJoints.Apply(DuctJoints.Corners(doc, false).Single(), CornerBody.Diagonal, true);
        var back = PanelDocument.FromJson(doc.ToJson());
        Assert.Equal(DuctCut.Diagonal, back.Ducts[1].StartCut);
        Assert.Equal(DuctCut.Diagonal, back.Ducts[0].CoverStartCut);
        var scene = PanelScene.Build(back, null, new PanelSceneOptions(0, ShowEnclosure: false, ShowWires: false, ShowDoor: false));
        Assert.True(scene.Triangles.Count > plain / 2);
    }
}
