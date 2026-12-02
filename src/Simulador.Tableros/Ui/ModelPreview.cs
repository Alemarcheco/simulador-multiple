using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Simulador.Core.Rendering;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Ui;

/// <summary>
/// Vista previa en 3D de un modelo de la librería (el buscador de «Cambiar por otro» y el panel de la librería):
/// el modelo 3D que trae o, si no trae, una caja con su medida y sus colores.
/// </summary>
internal sealed class ModelPreview
{
    private readonly int _w, _h;
    private readonly ZBufferRasterizer _ras = new() { Ambient = 0.5f, Supersampling = 2 };
    private WriteableBitmap? _bitmap;

    public ModelPreview(int width, int height) => (_w, _h) = (width, height);

    /// <summary>La malla del modelo de fabricante, o una caja con su medida.</summary>
    public static DeviceMesh MeshOf(CatalogItem it)
    {
        var m = DeviceLibrary.Get(it.Kind);
        return it.Mesh ?? BoxMesh(it.Width, it.Height, it.Depth, m.Body, m.Front);
    }

    /// <summary>Lo que se ve de una entrada del panel de la librería.</summary>
    public static DeviceMesh MeshOf(LibraryEntry e) => e.Kind switch
    {
        LibraryEntryKind.Catalog => MeshOf(e.Item!),
        LibraryEntryKind.Generic => BoxMesh(e.Generic!.Width, e.Generic.Height, e.Generic.Depth, e.Generic.Body, e.Generic.Front),
        _ => BoxMesh(e.Enclosure!.Width, e.Enclosure.Height, e.Enclosure.Depth, e.Enclosure.Color, Shade(e.Enclosure.Color)),
    };

    /// <summary>Dibuja la malla con el frente hacia la cámara. Devuelve siempre el mismo mapa de bits.</summary>
    public WriteableBitmap Show(DeviceMesh mesh)
    {
        // Ejes de la malla: X ancho, Y hacia fuera, Z arriba. En la vista, el frente mira a la cámara.
        static Vector3 P(Vector3 v) => new(v.X / 1000, -v.Y / 1000, v.Z / 1000);
        var min = new Vector3(mesh.Min.X, -mesh.Max.Y, mesh.Min.Z) / 1000;
        var max = new Vector3(mesh.Max.X, -mesh.Min.Y, mesh.Max.Z) / 1000;
        var cam = new OrbitCamera { Yaw = -62, Pitch = 18, FieldOfView = 30, MinPitch = -60, Target = (min + max) / 2 };
        cam.Distance = Math.Max(1e-3, (max - min).Length()) / (2 * Math.Tan(cam.FieldOfView * Math.PI / 360)) * 1.2;
        _ras.Resize(_w, _h);
        _ras.Begin(cam, 0xFFF4F6F8, 0xFFDDE3EA);
        foreach (var (a, b, c, col) in mesh.Triangles) _ras.DrawTriangle(new Triangle(P(a), P(b), P(c), col));
        _ras.End();
        _bitmap ??= new WriteableBitmap(new PixelSize(_w, _h), new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = _bitmap.Lock())
        {
            var bytes = MemoryMarshal.AsBytes(_ras.Pixels.AsSpan());
            for (var y = 0; y < _h; y++)
                unsafe
                {
                    bytes.Slice(y * _w * 4, _w * 4).CopyTo(new Span<byte>((byte*)fb.Address + (long)y * fb.RowBytes, _w * 4));
                }
        }
        return _bitmap;
    }

    /// <summary>Caja de ancho × alto × fondo con el frente de otro color.</summary>
    public static DeviceMesh BoxMesh(double w, double h, double d, uint color, uint? front = null)
    {
        var m = new DeviceMesh();
        Vector3 V(int i) => new((i & 1) == 0 ? 0 : (float)w, (i & 2) == 0 ? 0 : (float)d, (i & 4) == 0 ? 0 : (float)h);
        int[][] faces = [[0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6], [0, 2, 6, 4], [1, 5, 7, 3]];
        for (var i = 0; i < faces.Length; i++)
        {
            var f = faces[i];
            var c = i == 3 && front is { } fc ? fc : color;
            m.Add(V(f[0]), V(f[1]), V(f[2]), c);
            m.Add(V(f[0]), V(f[2]), V(f[3]), c);
        }
        return m.Seal();
    }

    private static uint Shade(uint argb)
    {
        static uint C(uint v, int shift) => (uint)(((v >> shift) & 0xFF) * 0.9) << shift;
        return 0xFF000000 | C(argb, 16) | C(argb, 8) | C(argb, 0);
    }
}
