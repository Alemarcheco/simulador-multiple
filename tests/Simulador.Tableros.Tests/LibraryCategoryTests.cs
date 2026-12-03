using Simulador.Tableros.Model;
using Xunit;

namespace Simulador.Tableros.Tests;

public class LibraryCategoryTests
{
    [Fact]
    public void CadaPestanaTraeLoSuyo()
    {
        Assert.All(LibraryIndex.Browse(null, LibraryCategory.Devices), e => Assert.False(DeviceLibrary.IsEnclosureAccessory(e.Generic?.Kind ?? e.Item!.Kind)));
        var glands = LibraryIndex.Browse(null, LibraryCategory.Glands);
        Assert.NotEmpty(glands);
        Assert.All(glands, e => Assert.Equal("prensaestopas", e.Generic?.Kind ?? e.Item!.Kind));
        Assert.Contains(glands, e => e.Item?.Brand == "LAPP");
        var vents = LibraryIndex.Browse(null, LibraryCategory.Vents);
        Assert.Contains(vents, e => e.Item?.Brand == "Rittal");
        Assert.All(LibraryIndex.Browse(null, LibraryCategory.Ducts), e => Assert.Equal(LibraryEntryKind.Duct, e.Kind));
        Assert.All(LibraryIndex.Browse(null, LibraryCategory.Enclosures), e => Assert.Equal(LibraryEntryKind.Enclosure, e.Kind));
    }

    [Fact]
    public void CanaletasPhoenixDeAlto80()
    {
        var hits = LibraryIndex.Browse("CD 80", LibraryCategory.Ducts, "Phoenix Contact");
        foreach (var (w, art) in new[] { (40.0, "3240198"), (60.0, "3240199"), (80.0, "3240200") })
        {
            var e = Assert.Single(hits, h => h.Duct!.Reference.Contains(art));
            Assert.Equal(w, e.Duct!.Width);
            Assert.Equal(80, e.Duct.Depth);
            Assert.True(e.Duct.Verified);
        }
        Assert.Contains("Phoenix Contact", LibraryIndex.Brands(LibraryCategory.Ducts));
        Assert.Contains(LibraryCategory.GenericBrand, LibraryIndex.Brands(LibraryCategory.Ducts));
    }

    [Fact]
    public void FiltroDeMarcaYGenericos()
    {
        Assert.All(LibraryIndex.Browse(null, LibraryCategory.Glands, "Hager"), e => Assert.Equal("Hager", e.Item?.Brand));
        Assert.All(LibraryIndex.Browse(null, LibraryCategory.Ducts, LibraryCategory.GenericBrand), e => Assert.Equal("Genérico", e.Duct!.Brand));
        Assert.All(LibraryIndex.Browse(null, LibraryCategory.Devices, LibraryCategory.GenericBrand), e => Assert.Equal(LibraryEntryKind.Generic, e.Kind));
    }

    [Fact]
    public void PonerCanaletaDeLaLibreria()
    {
        var doc = new PanelDocument();
        var model = DuctCatalog.All.First(m => m.Reference.Contains("3240199"));
        var k = LibraryIndex.AddDuct(doc, model, rear: false, at: (100, 200));
        Assert.Contains(k, doc.Ducts);
        Assert.Equal((100.0, 200.0), (k.X, k.Y));
        Assert.Equal(60, k.Width);
        Assert.Equal(80, k.Depth);
        Assert.Equal(model.FullReference, k.Reference);
        Assert.Equal(doc.Enclosure.PlateWidth - 40 - 100, k.Length, 1);
        var v = LibraryIndex.AddDuct(doc, model, rear: false, vertical: true);
        Assert.True(v.Vertical);
        Assert.True(v.Length > 0 && v.Y + v.Length <= doc.Enclosure.PlateHeight);
    }

    [Fact]
    public void PrensaestopasSueltoEnUnaCara()
    {
        var doc = new PanelDocument();
        var e = LibraryIndex.Browse("M20", LibraryCategory.Glands, "LAPP").First();
        var d = LibraryIndex.AddDevice(doc, e, rear: false, DeviceLocation.Floor, (60, 40));
        Assert.Equal(DeviceLocation.Floor, d.Location);
        Assert.Equal((60.0, 40.0), (d.X, d.Y));
    }
}
