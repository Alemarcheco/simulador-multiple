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
            case LibraryEntryKind.Duct:
                return PanelScene.DuctPiece(e.Duct!, LibraryEntry.DuctPreviewLength);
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

    private readonly object _gate = new();
    private readonly Dictionary<object, uint[]> _cache = [];
    private readonly Queue<object> _cacheOrder = new();
    private int _version;

    /// <summary>
    /// Pone en <paramref name="target"/> la vista previa de <paramref name="key"/>. La escena se construye y se dibuja en
    /// segundo plano (los modelos de fabricante pueden tener muchos triángulos) y se guarda para la próxima vez; si
    /// mientras tanto se ha pedido otra, esta se descarta. La interfaz nunca espera.
    /// </summary>
    public async Task ShowAsync(Avalonia.Controls.Image target, object key, Func<PanelScene> build)
    {
        var version = ++_version;
        uint[]? pixels;
        lock (_gate) _cache.TryGetValue(key, out pixels);
        if (pixels is null)
        {
            try
            {
                pixels = await Task.Run(() =>
                {
                    if (version != _version) return null;
                    var scene = build();
                    lock (_gate) return Draw(scene);
                });
            }
            catch { pixels = null; }
            if (pixels is null) return;
            lock (_gate)
            {
                _cache[key] = pixels;
                _cacheOrder.Enqueue(key);
                while (_cacheOrder.Count > 120) _cache.Remove(_cacheOrder.Dequeue());
            }
        }
        if (version != _version) return;
        target.Source = null;
        target.Source = Copy(pixels);
    }

    /// <summary>Descarta la vista previa que se esté dibujando (no hay nada que enseñar).</summary>
    public void Cancel() => _version++;

    /// <summary>Dibuja una escena del tablero (metros, frente hacia −Y) encuadrada. Se puede llamar fuera del hilo de la interfaz.</summary>
    private uint[] Draw(PanelScene scene)
    {
        var (min, max) = (scene.Min, scene.Max);
        var cam = new OrbitCamera { Yaw = -62, Pitch = 18, FieldOfView = 30, MinPitch = -60, Target = (min + max) / 2 };
        cam.Distance = Math.Max(1e-3, (max - min).Length()) / (2 * Math.Tan(cam.FieldOfView * Math.PI / 360)) * 1.15;
        _ras.Resize(_w, _h);
        _ras.Begin(cam, 0xFFF4F6F8, 0xFFDDE3EA);
        foreach (var t in scene.Triangles) _ras.DrawTriangle(t);
        foreach (var (a, b, c, width) in scene.Lines) _ras.DrawLine(a, b, c, depthTest: true, width: width);
        _ras.End();
        return (uint[])_ras.Pixels.Clone();
    }

    private WriteableBitmap Copy(uint[] pixels)
    {
        _bitmap ??= new WriteableBitmap(new PixelSize(_w, _h), new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = _bitmap.Lock())
        {
            var bytes = MemoryMarshal.AsBytes(pixels.AsSpan());
            for (var y = 0; y < _h; y++)
                unsafe
                {
                    bytes.Slice(y * _w * 4, _w * 4).CopyTo(new Span<byte>((byte*)fb.Address + (long)y * fb.RowBytes, _w * 4));
                }
        }
        return _bitmap;
    }
}
