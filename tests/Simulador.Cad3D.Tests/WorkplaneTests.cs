using Simulador.Cad3D.Geometry;
using Simulador.Cad3D.Geometry.Model;

namespace Simulador.Cad3D.Tests;

/// <summary>Plano de trabajo de fondo: medida, escala y que crezca si la pieza no cabe.</summary>
public class WorkplaneTests
{
    [Fact]
    public void SiLaPiezaCabeElPlanoSeQuedaComoEsta()
    {
        var wp = new Workplane { Width = 220, Depth = 220, GridStep = 10 };
        Assert.Equal((220, 220), wp.Effective(new Vec3(-50, -50, 0), new Vec3(50, 50, 30), hasModel: true));
    }

    [Fact]
    public void SiLaPiezaNoCabeElPlanoCreceEnCuadrosEnteros()
    {
        var wp = new Workplane { Width = 220, Depth = 220, GridStep = 10 };
        var (w, d) = wp.Effective(new Vec3(-200, -30, 0), new Vec3(200, 30, 30), hasModel: true);
        Assert.True(w >= 400);
        Assert.Equal(0, w % 50, 6);
        Assert.Equal(220, d);

        wp.AutoGrow = false;
        Assert.Equal((220, 220), wp.Effective(new Vec3(-200, -30, 0), new Vec3(200, 30, 30), hasModel: true));
    }

    [Fact]
    public void LaRejillaNoDibujaMilesDeLineas()
    {
        Assert.Equal(10, Workplane.DrawStep(220, 220, 10));
        Assert.Equal(1, Workplane.DrawStep(150, 150, 1));
        var s = Workplane.DrawStep(2000, 2000, 1);
        Assert.True(2000 / s <= 200);
        Assert.True(s >= 10);
    }

    [Fact]
    public void LaEscalaSeLeeEnMilimetrosYCentimetros()
    {
        Assert.Equal("1 cm", Workplane.Format(10));
        Assert.Equal("5 mm", Workplane.Format(5));
        Assert.Equal("22 cm", Workplane.Format(220));
        Assert.Equal("1,5 m", Workplane.Format(1500));
        Assert.Contains("cada cuadro 1 cm (10 mm)", Workplane.Legend(220, 220, 10));
    }

    [Fact]
    public void ElPlanoSeGuardaEnElArchivo()
    {
        var doc = new CadDocument();
        doc.Workplane.Width = 297;
        doc.Workplane.Depth = 210;
        doc.Workplane.GridStep = 5;
        var back = CadDocument.FromJson(doc.ToJson());
        Assert.Equal(297, back.Workplane.Width);
        Assert.Equal(5, back.Workplane.GridStep);

        // Un archivo de antes (sin plano) toma el de serie.
        var old = CadDocument.FromJson("{\"formatVersion\":1,\"name\":\"x\",\"parts\":[]}");
        Assert.Equal(220, old.Workplane.Width);
    }
}
