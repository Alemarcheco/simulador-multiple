using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Simulador.Core.Rendering;
using Simulador.Tableros.Model;
using Simulador.Tableros.Rendering;

namespace Simulador.Tableros.Ui;

/// <summary>
/// Vista previa en 3D de un modelo de la librería (el buscador de «Cambiar por otro» y el panel de la librería):
/// el aparato dibujado con el mismo código que la Vista 3D del tablero, para que se vea igual.
/// </summary>
internal sealed class ModelPreview
{
    private readonly int _w, _h;
    private readonly ZBufferRasterizer _ras = new() { Ambient = 0.5f, Supersampling = 2 };
    private WriteableBitmap? _bitmap;

    public ModelPreview(int width, int height) => (_w, _h) = (width, height);

    /// <summary>Un aparato del modelo de fabricante, como quedaría puesto en el tablero.</summary>
    public static PanelDevice DeviceOf(CatalogItem it)
    {
        var d = DeviceLibrary.Create(it.Kind, DeviceLibrary.Get(it.Kind).TagPrefix + "1");
        ManufacturerCatalog.Apply(d, it);
        return d;
    }

    /// <summary>
    /// Lo que se ve de una entrada del panel de la librería: el aparato dibujado igual que en la Vista 3D del tablero
    /// (con su modelo 3D o con las mismas piezas) y, en los armarios, el armario vacío con la puerta abierta.
    /// </summary>
    public static PanelScene SceneOf(LibraryEntry e)
    {
        switch (e.Kind)
        {
            case LibraryEntryKind.Catalog:
                return PanelScene.Device(DeviceOf(e.Item!));
            case LibraryEntryKind.Generic:
                return PanelScene.Device(DeviceLibrary.Create(e.Generic!.Kind, e.Generic.TagPrefix + "1"));
            default:
            {
                var doc = new PanelDocument();
                e.Enclosure!.ApplyTo(doc.Enclosure);
                return PanelScene.Build(doc, null, new PanelSceneOptions(DoorAngleDeg: 110, ShowWires: false));
            }
        }
    }

    /// <summary>Dibuja una escena del tablero (metros, frente hacia −Y) encuadrada. Devuelve siempre el mismo mapa de bits.</summary>
    public WriteableBitmap Show(PanelScene scene)
    {
        var (min, max) = (scene.Min, scene.Max);
        var cam = new OrbitCamera { Yaw = -62, Pitch = 18, FieldOfView = 30, MinPitch = -60, Target = (min + max) / 2 };
        cam.Distance = Math.Max(1e-3, (max - min).Length()) / (2 * Math.Tan(cam.FieldOfView * Math.PI / 360)) * 1.15;
        _ras.Resize(_w, _h);
        _ras.Begin(cam, 0xFFF4F6F8, 0xFFDDE3EA);
        foreach (var t in scene.Triangles) _ras.DrawTriangle(t);
        foreach (var (a, b, c, width) in scene.Lines) _ras.DrawLine(a, b, c, depthTest: true, width: width);
        _ras.End();
        return Copy();
    }

    private WriteableBitmap Copy()
    {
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
}
