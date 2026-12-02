using System.IO.Compression;
using System.Text;
using Simulador.Tableros.Import;
using Simulador.Tests.Common;

namespace Simulador.Tableros.Tests;

public class EplanMacroImportTests
{
    private static string Temp(string ext) => Path.Combine(Path.GetTempPath(), $"prueba-{Guid.NewGuid():N}{ext}");

    /// <summary>Paquete como los de EPLAN Data Portal: la pieza cita su macro 3D con la ruta «$(MD_MACROS)\…».</summary>
    private static string Package(bool with3D = true)
    {
        var path = Temp(".edz");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Put(string name, string text)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            w.Write(text);
        }
        Put("items/partxml/ACM.RL-30.part.xml", """
            <?xml version="1.0" encoding="utf-8" ?>
            <partsmanagement><part P_ARTICLE_PARTNR="ACM.RL-30" P_ARTICLE_MANUFACTURER="ACM" P_ARTICLE_TYPENR="RL-30"
              P_ARTICLE_DESCR1="en_US@Relay;es_ES@Relé;" P_ARTICLE_WIDTH="20" P_ARTICLE_HEIGHT="30" P_ARTICLE_DEPTH="10"
              P_ARTICLE_MACRO="$(MD_MACROS)\Acme\Reles\RL-30_3D.ema" /></partsmanagement>
            """);
        Put("items/macro/Acme/Reles/RL-30_3D.ema", EplanMacroFixture.CubeMacro("RL-30_3D", with3D));
        return path;
    }

    [Fact]
    public void UsaElModelo3DDeLaMacroDeEplan()
    {
        var r = EdzImporter.Read(Package());
        var it = Assert.Single(r.Items);
        Assert.Equal(("ACM", "RL-30", "rele"), (it.Brand, it.Reference, it.Kind));
        Assert.NotNull(it.Mesh);
        // Girada a los ejes del aparato: X ancho, Y fondo, Z alto.
        var size = it.Mesh!.Size;
        Assert.Equal(20, size.X, 1);
        Assert.Equal(10, size.Y, 1);
        Assert.Equal(30, size.Z, 1);
        Assert.Contains(it.Mesh.Triangles, t => t.Color == 0xFFFF0000u);
    }

    [Fact]
    public void SinModelo3DAvisaYUsaLasMedidas()
    {
        var r = EdzImporter.Read(Package(with3D: false));
        var it = Assert.Single(r.Items);
        Assert.Null(it.Mesh);
        Assert.Equal((20.0, 30.0, 10.0), (it.Width, it.Height, it.Depth));
        Assert.Contains(r.Notes, n => n.Contains("sin modelo 3D"));
    }

    [Fact]
    public void ImportarGuardaUnPaqueteCompactoQueSeVuelveALeer()
    {
        var folder = Temp("");
        var ema = Temp(".ema");
        File.WriteAllText(ema, EplanMacroFixture.CubeMacro("RL-30_3D"));
        var r = LibraryStore.Import([Package(), ema], folder);
        Assert.Equal(2, r.Items.Count(i => i.Mesh is not null));
        var saved = Directory.GetFiles(folder, "*.edz");
        Assert.Equal(2, saved.Length);
        foreach (var f in saved)
            Assert.NotNull(Assert.Single(EdzImporter.Read(f).Items).Mesh);
    }
}
