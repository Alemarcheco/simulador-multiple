using System.IO.Compression;
using System.Text;
using Simulador.Cad3D.Geometry.Model;
using Simulador.Cad3D.Geometry.Scan;
using Simulador.Tests.Common;

namespace Simulador.Cad3D.Tests;

public class EplanMacroTests
{
    private static string Temp(string ext) => Path.Combine(Path.GetTempPath(), $"prueba-{Guid.NewGuid():N}{ext}");

    [Fact]
    public void AbreElModelo3DDeUnaMacroSuelta()
    {
        var path = Temp(".ema");
        File.WriteAllText(path, EplanMacroFixture.CubeMacro());
        var m = ScanReader.Read(path);
        Assert.Equal(12, m.TriangleCount);
        // Z arriba (el alto de 30 mm), frente hacia −Y.
        Assert.Equal(30, m.Size.Z, 3);
        Assert.Equal(10, m.Size.Y, 3);
        Assert.Equal(20, m.Size.X, 3);
        Assert.True(m.Volume() > 0);
    }

    [Fact]
    public void AbreUnPaqueteEdzQueSoloTraeMacros()
    {
        var path = Temp(".edz");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("items/macro/Acme/RL-30_3D.ema").Open(), new UTF8Encoding(false)))
                w.Write(EplanMacroFixture.CubeMacro("RL-30_3D"));
            using (var w = new StreamWriter(zip.CreateEntry("items/macro/Acme/RL-30.ema").Open(), new UTF8Encoding(false)))
                w.Write(EplanMacroFixture.CubeMacro("RL-30", with3D: false));
        }
        var c = EdzReader.Inspect(path);
        Assert.Equal(["items/macro/Acme/RL-30_3D.ema"], c.Macros3D);
        var feature = new ScanFeature { FilePath = path, PackageEntry = c.Macros3D[0], Units = ScanUnits.Milimetros, Holes = ScanHoles.Ninguno, RemovePiecesPercent = 0 };
        var mesh = feature.Process();
        Assert.True(mesh.TriangleCount >= 12);
        Assert.Equal(30, mesh.Size.Z, 1);
    }

    [Fact]
    public void ExplicaQueUnPaqueteSinMallaSoloTraeSimbolos()
    {
        var path = Temp(".edz");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var w = new StreamWriter(zip.CreateEntry("items/macro/Acme/RL-30.ema").Open(), new UTF8Encoding(false)))
            w.Write(EplanMacroFixture.CubeMacro("RL-30", with3D: false));
        var c = EdzReader.Inspect(path);
        Assert.Empty(c.Macros3D);
        Assert.Contains("símbolo", EdzReader.NoMeshMessage(c, "RL-30.edz"));
    }
}
