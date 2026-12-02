using Simulador.Electrico.Engine.Model;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Tests;

public class LibraryPanelTests
{
    [Fact]
    public void SinBuscarSaleTodaLaLibreria()
    {
        var all = LibraryIndex.Search(null);
        Assert.Equal(DeviceLibrary.Placeable.Count(), all.Count(e => e.Kind == LibraryEntryKind.Generic));
        Assert.Equal(ManufacturerCatalog.All.Count, all.Count(e => e.Kind == LibraryEntryKind.Catalog));
        Assert.Equal(EnclosureCatalog.All.Count, all.Count(e => e.Kind == LibraryEntryKind.Enclosure));
        // Por grupos: genéricos, aparatos de fabricante y armarios, sin mezclar.
        var order = all.Select(e => (int)e.Kind).ToList();
        Assert.Equal(order.OrderBy(k => k), order);
        // Cada grupo aparece seguido una sola vez.
        var groups = all.Select(e => e.Group).Where((g, i) => i == 0 || all[i - 1].Group != g).ToList();
        Assert.Equal(groups.Distinct().Count(), groups.Count);
    }

    [Fact]
    public void BuscaEnAparatosYArmariosYFiltraPorMarca()
    {
        var hits = LibraryIndex.Search("contactor");
        Assert.Contains(hits, e => e.Generic?.Kind == "contactor");
        Assert.Contains(hits, e => e.Item?.Reference == "LC1D09BD");
        Assert.DoesNotContain(hits, e => e.Kind == LibraryEntryKind.Enclosure);

        Assert.All(LibraryIndex.Search(null, LibraryFilter.Enclosures), e => Assert.Equal(LibraryEntryKind.Enclosure, e.Kind));
        Assert.Contains(LibraryIndex.Search("rittal", LibraryFilter.All), e => e.Enclosure?.Brand == "Rittal");
        Assert.All(LibraryIndex.Search(null, LibraryFilter.BrandPrefix + "ABB"), e => Assert.Equal("ABB", e.Item?.Brand));
        Assert.Empty(LibraryIndex.Search("no-existe-xyz"));
        Assert.Contains(LibraryFilter.BrandPrefix + "Woodward", LibraryIndex.Filters());
    }

    [Fact]
    public void SoltarEnLaPlacaYEnLaPuerta()
    {
        var doc = PanelBuilder.FromSchematic(Examples.DirectOnLine());
        var item = LibraryIndex.Search("LC1D09BD").First(e => e.Kind == LibraryEntryKind.Catalog);
        var d = LibraryIndex.AddDevice(doc, item, rear: false, DeviceLocation.Plate, (120, 300));
        Assert.Contains(d, doc.Devices);
        Assert.Equal((120.0, 300.0), (d.X, d.Y));
        Assert.Equal("Schneider Electric LC1D09BD", d.Reference);
        Assert.StartsWith("KM", d.Tag);
        Assert.Single(doc.Devices, o => o.Tag == d.Tag);

        // Un piloto genérico al primer hueco de la puerta.
        var piloto = LibraryIndex.Search("piloto").First(e => e.Generic?.Kind == "piloto");
        var h = LibraryIndex.AddDevice(doc, piloto, rear: false);
        Assert.Equal(DeviceLocation.Door, h.Location);

        Assert.Throws<ArgumentException>(() => LibraryIndex.AddDevice(doc, LibraryIndex.Search(null, LibraryFilter.Enclosures)[0], false));
    }
}

public class LibraryPreviewTests
{
    [Fact]
    public void LaVistaPreviaDibujaElAparatoIgualQueElTablero()
    {
        // Un piloto: en el tablero es redondo (collarín y cabeza), no una caja de 12 triángulos.
        var piloto = DeviceLibrary.Create("piloto", "H1");
        var solo = Simulador.Tableros.Rendering.PanelScene.Device(piloto);
        Assert.True(solo.Triangles.Count > 12);
        Assert.Contains(solo.Triangles, t => t.Color == Simulador.Tableros.Rendering.PanelScene.PilotColor(piloto.Description));
        Assert.True(solo.Max.X > solo.Min.X && solo.Max.Z > solo.Min.Z);

        // Los mismos triángulos que ese aparato aporta a la escena completa del tablero.
        var doc = new PanelDocument();
        var vacio = Simulador.Tableros.Rendering.PanelScene.Build(doc, null, new(ShowWires: false)).Triangles.Count;
        doc.Devices.Add(piloto);
        var lleno = Simulador.Tableros.Rendering.PanelScene.Build(doc, null, new(ShowWires: false)).Triangles.Count;
        Assert.Equal(lleno - vacio, solo.Triangles.Count);
        // No toca el aparato original.
        piloto.X = 123;
        Simulador.Tableros.Rendering.PanelScene.Device(piloto);
        Assert.Equal(123, piloto.X);

        // Todos los genéricos tienen algo que ver.
        foreach (var m in DeviceLibrary.Placeable)
            Assert.NotEmpty(Simulador.Tableros.Rendering.PanelScene.Device(DeviceLibrary.Create(m.Kind, m.TagPrefix + "1")).Triangles);
    }
}
