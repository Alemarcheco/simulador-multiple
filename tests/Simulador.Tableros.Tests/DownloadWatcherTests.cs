using System.IO.Compression;
using Simulador.Tableros.Import;

namespace Simulador.Tableros.Tests;

/// <summary>Descargas de las páginas de fabricantes: qué se detecta, cuándo se da por terminado y las direcciones.</summary>
public class DownloadWatcherTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("descargas-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Theory]
    [InlineData("LC1D09.stp", true)]
    [InlineData("3RT2015.STEP", true)]
    [InlineData("Phoenix_3044076.edz", true)]
    [InlineData("1492-J4.zip", true)]
    [InlineData("LC1D09.stp.crdownload", false)]
    [InlineData("LC1D09.stp.part", false)]
    [InlineData("ficha.pdf", false)]
    [InlineData("~$plano.stp", false)]
    public void Detecta_modelos_3D_por_nombre(string name, bool expected) =>
        Assert.Equal(expected, DownloadWatcher.IsCandidate(Path.Combine(_dir, name)));

    [Fact]
    public void Avisa_una_vez_cuando_la_descarga_deja_de_crecer()
    {
        using var w = new DownloadWatcher();
        var ready = new List<string>();
        w.FileReady += ready.Add;
        var path = Path.Combine(_dir, "LC1D09.stp");
        File.WriteAllText(path, "ISO-10303-21;");
        w.Notify(path);
        w.CheckPending(); // primera medida
        Assert.Empty(ready);
        File.AppendAllText(path, " más datos"); // sigue bajando
        w.CheckPending();
        w.CheckPending();
        Assert.Empty(ready);
        w.CheckPending(); // tamaño igual dos veces seguidas
        Assert.Single(ready);
        w.Notify(path); // el navegador toca el archivo otra vez
        for (var i = 0; i < 4; i++) w.CheckPending();
        Assert.Single(ready);
    }

    [Fact]
    public void Los_temporales_del_navegador_no_se_importan_hasta_renombrarse()
    {
        using var w = new DownloadWatcher();
        var ready = new List<string>();
        w.FileReady += ready.Add;
        var partial = Path.Combine(_dir, "pieza.step.crdownload");
        File.WriteAllText(partial, "ISO");
        w.Notify(partial);
        for (var i = 0; i < 4; i++) w.CheckPending();
        Assert.Empty(ready);
        var final = Path.Combine(_dir, "pieza.step");
        File.Move(partial, final);
        w.Notify(final);
        for (var i = 0; i < 4; i++) w.CheckPending();
        Assert.Equal([final], ready);
    }

    [Fact]
    public void Un_zip_sin_modelos_se_ignora()
    {
        var pdfZip = Path.Combine(_dir, "manual.zip");
        using (var z = ZipFile.Open(pdfZip, ZipArchiveMode.Create)) z.CreateEntry("manual.pdf");
        var stepZip = Path.Combine(_dir, "modelo.zip");
        using (var z = ZipFile.Open(stepZip, ZipArchiveMode.Create)) z.CreateEntry("carpeta/modelo.STP");
        Assert.NotNull(DownloadWatcher.WhyNotImport(pdfZip));
        Assert.Null(DownloadWatcher.WhyNotImport(stepZip));

        using var w = new DownloadWatcher();
        var ready = new List<string>();
        var ignored = new List<string>();
        w.FileReady += ready.Add;
        w.FileIgnored += (p, _) => ignored.Add(p);
        w.Notify(pdfZip);
        w.Notify(stepZip);
        for (var i = 0; i < 3; i++) w.CheckPending();
        Assert.Equal([stepZip], ready);
        Assert.Equal([pdfZip], ignored);
    }

    [Fact]
    public void Lo_que_ya_estaba_en_la_carpeta_no_se_importa_al_empezar()
    {
        var old = Path.Combine(_dir, "viejo.stp");
        File.WriteAllText(old, "ISO");
        using var w = new DownloadWatcher();
        var ready = new List<string>();
        w.FileReady += ready.Add;
        w.Start(_dir, pollMs: 60_000);
        w.Notify(old);
        for (var i = 0; i < 3; i++) w.CheckPending();
        Assert.Empty(ready);
        Assert.Contains(old, DownloadWatcher.Recent(_dir, TimeSpan.FromHours(1)));
    }

    [Fact]
    public void Portales_con_direcciones_web_validas()
    {
        var all = ManufacturerPortals.All(new ManufacturerPortals.Settings());
        Assert.True(all.Count >= 12);
        foreach (var p in all)
        {
            Assert.True(ManufacturerPortals.IsWebAddress(p.Url), p.Name);
            Assert.True(ManufacturerPortals.IsWebAddress(p.UrlFor("LC1D09")), p.Name);
        }
        Assert.Equal("https://www.se.com/ww/en/product/LC1D09/", all.First(p => p.Name == "Schneider Electric").UrlFor(" LC1D09 "));
        Assert.Contains("site%3Awww.rittal.com", all.First(p => p.Name == "Rittal").UrlFor("8806.000"));
    }

    [Fact]
    public void Paginas_del_usuario_se_guardan()
    {
        var path = Path.Combine(_dir, "fabricantes.json");
        var s = new ManufacturerPortals.Settings { Watch = false };
        s.Custom.Add(new() { Name = "Finder", Url = ManufacturerPortals.NormalizeUrl("www.findernet.com") });
        s.Custom.Add(new() { Name = "Malo", Url = "javascript:alert(1)" });
        ManufacturerPortals.Save(s, path);
        var back = ManufacturerPortals.Load(path);
        Assert.False(back.Watch);
        var custom = ManufacturerPortals.All(back).Where(p => p.Custom).ToList();
        Assert.Single(custom);
        Assert.Equal("https://www.findernet.com", custom[0].Url);
    }
}
