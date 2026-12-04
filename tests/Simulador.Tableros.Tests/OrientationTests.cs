using System.Numerics;
using Simulador.Tableros.Model;
using Simulador.Tableros.Rendering;

namespace Simulador.Tableros.Tests;

/// <summary>Girar el modelo 3D de un aparato para elegir qué cara va contra la placa.</summary>
[Collection("Catalogo")]
public class OrientationTests
{
    /// <summary>Caja de 20 (X) × 40 (Y, fondo) × 100 (Z, alto) mm con la cara de abajo (Z = 0) en rojo.</summary>
    private static DeviceMesh Model()
    {
        var m = new DeviceMesh();
        Vector3 P(float x, float y, float z) => new(x, y, z);
        void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint col) { m.Add(a, b, c, col); m.Add(a, c, d, col); }
        const uint W = 0xFFFFFFFF, R = 0xFFFF0000;
        Q(P(0, 0, 0), P(20, 0, 0), P(20, 40, 0), P(0, 40, 0), R);
        Q(P(0, 0, 100), P(20, 0, 100), P(20, 40, 100), P(0, 40, 100), W);
        Q(P(0, 0, 0), P(20, 0, 0), P(20, 0, 100), P(0, 0, 100), W);
        Q(P(0, 40, 0), P(20, 40, 0), P(20, 40, 100), P(0, 40, 100), W);
        Q(P(0, 0, 0), P(0, 40, 0), P(0, 40, 100), P(0, 0, 100), W);
        Q(P(20, 0, 0), P(20, 40, 0), P(20, 40, 100), P(20, 0, 100), W);
        return m.Seal();
    }

    private static PanelDevice Device(string reference)
    {
        ManufacturerCatalog.Register([new CatalogItem("Pruebas", reference, "aparato", "Modelo de prueba", 20, 100, 40, 1, DeviceLocation.Plate, false, true, "prueba") { Mesh = Model() }]);
        var d = DeviceLibrary.Create("aparato", "A1");
        ManufacturerCatalog.Apply(d, ManufacturerCatalog.Find("Pruebas " + reference)!);
        return d;
    }

    [Fact]
    public void GirarNoventaEnXCambiaAltoPorFondo()
    {
        DeviceOrientation.StorePath = Path.Combine(Path.GetTempPath(), $"orient-{Guid.NewGuid():N}.json");
        var d = Device("ROT-1");
        Assert.Equal((20, 100, 40), (d.Width, d.Height, d.Depth));
        DeviceOrientation.Turn(d, 'X', -90);
        Assert.Equal(-90, d.RotX);
        Assert.Equal(20, d.Width, 1);
        Assert.Equal(40, d.Height, 1);
        Assert.Equal(100, d.Depth, 1);

        // Volver a como viene: las medidas de la ficha.
        DeviceOrientation.Set(d, 0, 0, 0);
        Assert.False(d.IsRotated);
        Assert.Equal((20, 100, 40), (d.Width, d.Height, d.Depth));
    }

    [Fact]
    public void LaCaraDeAbajoQuedaContraLaPlaca()
    {
        var mesh = Model();
        var r = DeviceOrientation.Rotate(mesh, -90, 0, 0);
        // Los triángulos rojos (la cara de abajo) quedan en la Y mínima, la de la placa.
        var red = r.Triangles.Where(t => t.Color == 0xFFFF0000).SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
        Assert.All(red, v => Assert.Equal(r.Min.Y, v.Y, 3));
        Assert.Equal(mesh.Min.Y, r.Min.Y, 3);
        Assert.Equal(0, r.Min.X, 3);
        Assert.Equal(0, r.Min.Z, 3);

        // Con +90 va la de arriba contra la placa y la de abajo (roja) queda delante del todo.
        var up = DeviceOrientation.Rotate(mesh, 90, 0, 0);
        Assert.All(up.Triangles.Where(t => t.Color == 0xFFFF0000), t => Assert.Equal(up.Max.Y, t.A.Y, 3));
    }

    [Fact]
    public void ElGiroSeVeEnLaVista3DYSeGuardaEnElArchivo()
    {
        DeviceOrientation.StorePath = Path.Combine(Path.GetTempPath(), $"orient-{Guid.NewGuid():N}.json");
        var d = Device("ROT-2");
        var before = PanelScene.Device(d);
        DeviceOrientation.Set(d, 0, 0, 90);
        var after = PanelScene.Device(d);
        // Girado en Z el fondo pasa a ser el ancho: 40 mm de ancho y 20 mm de fondo.
        Assert.Equal(0.02, before.Max.X - before.Min.X, 3);
        Assert.Equal(0.04, after.Max.X - after.Min.X, 3);
        Assert.Equal(0.02, after.Max.Y - after.Min.Y, 3);

        var doc = new PanelDocument { Devices = { d } };
        var back = PanelDocument.FromJson(doc.ToJson()).Devices[0];
        Assert.Equal(90, back.RotZ);
        Assert.Equal(40, back.Width, 1);
    }

    [Fact]
    public void ElGiroRecordadoSeAplicaALosNuevosDeLaMismaReferencia()
    {
        DeviceOrientation.StorePath = Path.Combine(Path.GetTempPath(), $"orient-{Guid.NewGuid():N}.json");
        var d = Device("ROT-3");
        DeviceOrientation.Set(d, -90, 0, 0);
        DeviceOrientation.Remember(d);
        Assert.True(File.Exists(DeviceOrientation.StorePath));

        var otro = Device("ROT-3");
        Assert.Equal(-90, otro.RotX);
        Assert.Equal(40, otro.Height, 1);
    }
}
