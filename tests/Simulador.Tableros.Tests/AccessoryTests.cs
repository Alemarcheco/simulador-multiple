using Simulador.Tableros.Model;
using Simulador.Tableros.Rendering;

namespace Simulador.Tableros.Tests;

public class AccessoryTests
{
    [Fact]
    public void HayVentiladoresPrensaestopasYCanaletasDeVariasMarcasConSu3D()
    {
        var fans = ManufacturerCatalog.All.Where(i => i.Kind == "ventilador").ToList();
        var glands = ManufacturerCatalog.All.Where(i => i.Kind == "prensaestopas").ToList();
        Assert.True(fans.Select(i => i.Brand).Distinct().Count() >= 3);
        Assert.True(glands.Select(i => i.Brand).Distinct().Count() >= 4);
        Assert.Contains(glands, g => g.Description.Contains("metálico"));
        Assert.Contains(glands, g => g.Description.Contains("plástico"));
        Assert.Contains(ManufacturerCatalog.All, i => i.Kind == "filtro_salida");
        Assert.Contains(ManufacturerCatalog.All, i => i.Kind == "rejilla");
        foreach (var i in fans.Concat(glands))
        {
            Assert.NotNull(i.Mesh);
            Assert.NotEmpty(i.Mesh!.Triangles);
            // El modelo ocupa la medida de la ficha y lo de dentro el fondo indicado.
            Assert.InRange(Math.Max(i.Mesh.Size.X, i.Mesh.Size.Z), Math.Max(i.Width, i.Height) * 0.95, Math.Max(i.Width, i.Height) * 1.05);
            Assert.InRange(-i.Mesh.Min.Y, i.Depth * 0.5, i.Depth + 6);
        }
        Assert.All(fans, f => Assert.True(f.AirFlow > 0, f.Reference));

        // Rittal SK 3238.100: 148,5 × 148,5 mm, 58,5 mm por dentro, 55 m³/h (ficha oficial).
        var sk = ManufacturerCatalog.Find("Rittal SK 3238.100")!;
        Assert.Equal((148.5, 148.5, 58.5, 55.0), (sk.Width, sk.Height, sk.Depth, sk.AirFlow));
        Assert.True(sk.Verified);

        Assert.True(DuctCatalog.Brands.Count() >= 4);
        Assert.Contains(DuctCatalog.All, m => m.Style == DuctStyle.BandejaRejilla);
        var cd = DuctCatalog.Find("Phoenix Contact CD 40X60 (3240192)")!;
        Assert.Equal((40.0, 60.0), (cd.Width, cd.Depth));
        Assert.Equal(DuctCatalog.All.Count, DuctCatalog.All.Select(m => m.FullReference).Distinct().Count());
    }

    [Fact]
    public void LosAccesoriosNoSalenEnLaLibreriaDeAparatosNiLlevanBornes()
    {
        var d = DeviceLibrary.Create("prensaestopas", "WG1");
        Assert.Empty(d.Terminals);
        Assert.Equal(DeviceLocation.Floor, d.Location);
        Assert.Equal(55, DeviceLibrary.Create("ventilador", "EV1").AirFlow);
    }

    private static PanelDocument Panel()
    {
        var doc = PanelBuilder.Examples[0].Create();
        doc.Enclosure.Width = 600;
        doc.Enclosure.Height = 800;
        doc.Enclosure.Depth = 250;
        return doc;
    }

    private static PanelDevice Add(PanelDocument doc, string reference, string tag, DeviceLocation? at = null)
    {
        var item = ManufacturerCatalog.Find(reference)!;
        var d = DeviceLibrary.Create(item.Kind, tag);
        ManufacturerCatalog.Apply(d, item);
        if (at is { } l) d.Location = l;
        doc.Devices.Add(d);
        AutoLayout.PlaceInFreeSpot(doc, d);
        return d;
    }

    [Fact]
    public void LosPrensaestopasSeColocanEnFilaEnElSueloSinTocarse()
    {
        var doc = Panel();
        var glands = Enumerable.Range(1, 6).Select(i => Add(doc, "LAPP SKINTOP MS-M 20x1,5 (53112020)", $"WG{i}")).ToList();
        Assert.All(glands, g => Assert.Equal(DeviceLocation.Floor, g.Location));
        Assert.All(glands, g => Assert.True(g.X >= 5 && g.X + g.Width <= 595 && g.Y >= 5 && g.Y + g.Height <= 245, $"{g.Tag} {g.X},{g.Y}"));
        for (var i = 0; i < glands.Count; i++)
            for (var j = i + 1; j < glands.Count; j++)
                Assert.False(glands[i].Overlaps(glands[j]));
        Assert.DoesNotContain(PanelChecks.Run(doc), c => c.Level == CheckLevel.Error && c.Tag is { } t && t.StartsWith("WG"));
    }

    [Fact]
    public void ElVentiladorVaAbajoLaSalidaArribaYBajaLaTemperatura()
    {
        var doc = Panel();
        doc.Enclosure.FanFlow = 0;
        var before = PanelChecks.Thermal(doc).InsideC;
        var fan = Add(doc, "Rittal SK 3238.100", "EV1");
        Assert.Contains(PanelChecks.Run(doc), c => c.Message.Contains("ningún filtro de salida"));
        var outlet = Add(doc, "Rittal SK 3238.200", "EV2");
        Assert.Equal(DeviceLocation.Door, fan.Location);
        Assert.True(fan.Y > outlet.Y, "el ventilador abajo y la salida arriba");
        Assert.False(fan.Overlaps(outlet));
        Assert.Equal(55, doc.FanFlow);
        Assert.True(PanelChecks.Thermal(doc).InsideC < before);
        Assert.DoesNotContain(PanelChecks.Run(doc), c => c.Message.Contains("ningún filtro de salida"));

        // En un lateral, también abajo y la salida arriba (y lo avisa si se ponen al revés).
        fan.Location = outlet.Location = DeviceLocation.RightSide;
        AutoLayout.PlaceAccessory(doc, fan);
        AutoLayout.PlaceAccessory(doc, outlet);
        Assert.True(fan.Y > outlet.Y);
        (fan.Y, outlet.Y) = (outlet.Y, fan.Y);
        Assert.Contains(PanelChecks.Run(doc), c => c.Tag == "EV1" && c.Message.Contains("más alto"));
    }

    [Fact]
    public void FueraDeLaCaraEsUnError()
    {
        var doc = Panel();
        var g = Add(doc, "Hager VZ020M", "WG1", DeviceLocation.Roof);
        g.X = 590;
        Assert.Contains(PanelChecks.Run(doc), c => c.Level == CheckLevel.Error && c.Tag == "WG1");
    }

    [Fact]
    public void En3DCadaAccesorioSaleEnSuCara()
    {
        var doc = Panel();
        var floor = Add(doc, "LAPP SKINTOP MS-M 25x1,5 (53112030)", "WG1", DeviceLocation.Floor);
        var roof = Add(doc, "Phoenix Contact 1411133 G-INS-M20-S68N-PNES-BK", "WG2", DeviceLocation.Roof);
        var left = Add(doc, "Genérico Rejilla 150×100", "EV1", DeviceLocation.LeftSide);
        var right = Add(doc, "Pfannenberg PF 22000", "EV2", DeviceLocation.RightSide);

        (float MinX, float MaxX, float MinZ, float MaxZ) Extent(PanelDevice d, uint color)
        {
            var only = new PanelDocument { Enclosure = doc.Enclosure, Devices = [d] };
            var s = PanelScene.Build(only, null, new PanelSceneOptions(0, ShowEnclosure: false, ShowWires: false, ShowDoor: false));
            var tris = s.Triangles.Where(t => t.Color == color).ToList();
            Assert.NotEmpty(tris);
            var pts = tris.SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
            return (pts.Min(p => p.X), pts.Max(p => p.X), pts.Min(p => p.Z), pts.Max(p => p.Z));
        }
        // Prensaestopas del suelo: por debajo de Z = 0 y por encima por dentro; el del techo, por encima de 0,8 m.
        var f = Extent(floor, AccessoryMeshes.Nickel);
        Assert.True(f.MinZ < -0.02f && f.MaxZ < 0.02f, $"{f.MinZ} {f.MaxZ}");
        var r = Extent(roof, 0xFF26292C);
        Assert.True(r.MaxZ > 0.82f && r.MinZ > 0.78f, $"{r.MinZ} {r.MaxZ}");
        // Rejilla del lateral izquierdo: X < 0; ventilador del derecho: X > 0,6 m.
        var l = Extent(left, AccessoryMeshes.Ral7035);
        Assert.True(l.MaxX <= 0.0001f && l.MinX < -0.003f, $"{l.MinX} {l.MaxX}");
        var rr = Extent(right, AccessoryMeshes.Ral7035);
        Assert.True(rr.MinX >= 0.6f - 0.0001f && rr.MaxX > 0.6f, $"{rr.MinX} {rr.MaxX}");
    }

    [Fact]
    public void LasCanaletasDeMarcaSeDibujanConRanurasYSeGuardan()
    {
        var doc = Panel();
        doc.Ducts.Clear();
        var k = new Duct { X = 40, Y = 100, Length = 500 };
        DuctCatalog.Find("Panduit G1X2LG6")!.ApplyTo(k);
        var t = new Duct { X = 40, Y = 300, Length = 500 };
        DuctCatalog.Find("Legrand Cablofil CF 54/100")!.ApplyTo(t);
        doc.Ducts.AddRange([k, t]);
        var scene = PanelScene.Build(doc, null, new PanelSceneOptions(0, ShowEnclosure: false, ShowWires: false, ShowDoor: false));
        var slot = AccessoryMeshes.Shade(DuctCatalog.PanduitGrey, 0.42);
        // Ranuras a los dos lados cada 20,3 mm: unas 2 × 24 en 500 mm.
        Assert.InRange(scene.Triangles.Count(x => x.Color == slot) / 2, 40, 60);
        Assert.Contains(scene.Triangles, x => x.Color == DuctCatalog.Zinc);

        var back = PanelDocument.FromJson(doc.ToJson());
        Assert.Equal("Panduit G1X2LG6", back.Ducts[0].Reference);
        Assert.Equal(DuctStyle.BandejaRejilla, back.Ducts[1].Style);
        var bom = Reports.BillOfMaterials(back);
        Assert.Contains(bom.Rows, r => r[4].Contains("Bandeja de rejilla") && r[6] == "Legrand Cablofil CF 54/100");
    }

    [Fact]
    public void LaCaraSeGuardaYLaListaDeMaterialesLosAgrupa()
    {
        var doc = Panel();
        Add(doc, "Hager VZ020M", "WG1");
        Add(doc, "Hager VZ020M", "WG2");
        Add(doc, "Schneider Electric NSYCVF38M230PF", "EV1", DeviceLocation.LeftSide);
        var back = PanelDocument.FromJson(doc.ToJson());
        Assert.Equal(DeviceLocation.LeftSide, back.FindTag("EV1")!.Location);
        Assert.Equal(38, back.FindTag("EV1")!.AirFlow);
        var bom = Reports.BillOfMaterials(back);
        Assert.Contains(bom.Rows, r => r[1] == "Entrada de cables" && r[2] == "2" && r[6] == "Hager VZ020M");
        Assert.Contains(bom.Rows, r => r[1] == "Ventilación" && r[6] == "Schneider Electric NSYCVF38M230PF");
    }
}

public class AutoAccessoryTests
{
    [Fact]
    public void UnPrensaestopasPorCableDelTamanoDelCableYElEjemploTieneDeTodo()
    {
        var doc = PanelBuilder.Examples.First(e => e.Name.StartsWith("Variador con ventilación")).Create();
        var glands = doc.Devices.Where(d => d.Kind == "prensaestopas").ToList();
        Assert.Equal(doc.Cables.Count, glands.Count);
        Assert.All(glands, g => Assert.Equal(DeviceLocation.Floor, g.Location));
        Assert.Contains(doc.Devices, d => d.Kind == "ventilador");
        Assert.Contains(doc.Devices, d => d.Kind == "filtro_salida");
        Assert.All(doc.Ducts, k => Assert.StartsWith("Legrand Lina 25", k.Reference));
        Assert.DoesNotContain(PanelChecks.Run(doc), c => c.Level == CheckLevel.Error && c.Tag is { } t && (t.StartsWith("WG") || t.StartsWith("EV")));
        // Volver a ponerlos no los duplica.
        PanelBuilder.AddEnclosureAccessories(doc);
        Assert.Equal(doc.Cables.Count, doc.Devices.Count(d => d.Kind == "prensaestopas"));

        // 4G1,5 (≈ Ø10 mm) → M20 (7–13); 5G16 (≈ Ø22 mm) → M40 (19–28).
        Assert.Contains("MS-M 20", AccessoryCatalog.GlandFor(AccessoryCatalog.CableDiameter(4, 1.5)).Reference);
        Assert.Contains("MS-M 40", AccessoryCatalog.GlandFor(AccessoryCatalog.CableDiameter(5, 16)).Reference);
    }
}
