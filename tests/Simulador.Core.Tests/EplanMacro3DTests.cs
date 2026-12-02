using System.Globalization;
using System.Text;
using Simulador.Core.Model3D;
using Simulador.Tests.Common;

namespace Simulador.Core.Tests;

public class EplanMacro3DTests
{
    [Fact]
    public void LeeLaMallaDeUnaMacroDeEplan()
    {
        var m = EplanMacro3D.Read(Encoding.UTF8.GetBytes(EplanMacroFixture.CubeMacro()));
        Assert.NotNull(m);
        Assert.Equal(12, m!.Triangles.Count);
        Assert.Equal(0xFFFF0000u, m.Triangles[0].Color);
        var (min, max) = m.Bounds();
        Assert.Equal(new System.Numerics.Vector3(30, 20, 10), max - min);
        Assert.Equal("PRUEBA_3D", m.Name);
    }

    [Fact]
    public void UnaMacroSoloConSimboloNoTrae3D()
    {
        var data = Encoding.UTF8.GetBytes(EplanMacroFixture.CubeMacro(with3D: false));
        Assert.False(EplanMacro3D.HasMesh(data));
        Assert.Null(EplanMacro3D.Read(data));
    }

    [Fact]
    public void ColocaElAltoYElFondoSegunLaFicha()
    {
        var m = EplanMacro3D.Read(Encoding.UTF8.GetBytes(EplanMacroFixture.CubeMacro()))!;
        // Ficha: 20 de ancho, 30 de alto, 10 de fondo → arriba es X, el frente +Z.
        Assert.Equal(("+Z", "+X"), EplanMacro3D.Orientation(m, 20, 30, 10));
        // Sin ficha: fondo en Z y arriba el más largo.
        Assert.Equal(("+Z", "+X"), EplanMacro3D.Orientation(m));
    }
}
