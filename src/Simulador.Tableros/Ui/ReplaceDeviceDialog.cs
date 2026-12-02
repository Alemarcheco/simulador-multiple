using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Simulador.Core.Rendering;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Ui;

/// <summary>Respuesta del buscador: el modelo elegido o que el usuario quiere importar uno que no está.</summary>
internal sealed record ReplaceChoice(CatalogItem? Item, bool ImportFirst);

/// <summary>
/// Buscador de las librerías (las de serie, los .edz, los STEP y las piezas escaneadas) para cambiar un aparato ya
/// montado por el modelo real que se usó. El aparato conserva la designación, los bornes, los cables y el sitio.
/// </summary>
internal sealed class ReplaceDeviceDialog : Window
{
    private const int PreviewW = 280, PreviewH = 220;
    private readonly PanelDevice _device;
    private readonly TextBox _search = new() { Watermark = "Marca, referencia o lo que es: «LC1D», «fuente 24», «Woodward»…" };
    private readonly CheckBox _sameKind = new();
    private readonly ListBox _list = new() { Height = 330 };
    private readonly Image _preview = new() { Width = PreviewW, Height = PreviewH };
    private readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Width = PreviewW };
    private readonly TextBlock _count = new() { FontSize = 12, Opacity = 0.7 };
    private readonly Button _ok = new() { Content = "Cambiar", IsDefault = true, IsEnabled = false };
    private readonly ZBufferRasterizer _ras = new() { Ambient = 0.5f, Supersampling = 2 };
    private WriteableBitmap? _bitmap;

    public ReplaceDeviceDialog(PanelDevice device)
    {
        _device = device;
        var kindName = DeviceLibrary.Get(device.Kind).Name;
        Title = $"Cambiar {device.Tag} por otro de la librería";
        Width = 820;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var now = device.Reference is { Length: > 0 } r ? r : $"{kindName} genérico";
        var header = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = $"{device.Tag} ahora es: {now} ({device.Width:0.#} × {device.Height:0.#} × {device.Depth:0.#} mm).\n"
                   + "Elige el aparato que se usó de verdad. Se queda en el mismo sitio, con la misma designación, los mismos bornes y los mismos cables.",
        };

        // Un aparato genérico («aparato») puede ser cualquier cosa: entonces se busca en todo.
        _sameKind.Content = $"Solo «{kindName}»";
        _sameKind.IsChecked = device.Kind != "aparato" && DeviceSwap.Search(null, device.Kind).Count > 0;
        _sameKind.IsVisible = device.Kind != "aparato";

        _list.ItemTemplate = new FuncDataTemplate<CatalogItem>((it, _) =>
        {
            if (it is null) return new TextBlock();
            var sub = $"{it.Description}\n{DeviceLibrary.Get(it.Kind).Name} · {it.Width:0.#} × {it.Height:0.#} × {it.Depth:0.#} mm"
                      + (it.Mesh is not null ? " · modelo 3D" : "") + (it.Verified ? " · medidas de la ficha" : " · medidas típicas");
            return new StackPanel
            {
                Margin = new Thickness(2),
                Children =
                {
                    new TextBlock { Text = it.FullReference, FontWeight = FontWeight.Bold },
                    new TextBlock { Text = sub, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap },
                },
            };
        });

        _search.TextChanged += (_, _) => Fill();
        _sameKind.IsCheckedChanged += (_, _) => Fill();
        _list.SelectionChanged += (_, _) => ShowSelected();
        _list.DoubleTapped += (_, _) => { if (_list.SelectedItem is CatalogItem it) Close(new ReplaceChoice(it, false)); };

        var import = new Button { Content = "¿No está? Importar librería o modelo 3D…" };
        ToolTip.SetTip(import, "Paquetes .edz o modelos STEP (.stp, .step, .zip) de la web del fabricante. Al terminar vuelve a este buscador.");
        import.Click += (_, _) => Close(new ReplaceChoice(null, true));
        var cancel = new Button { Content = "Cancelar", IsCancel = true };
        cancel.Click += (_, _) => Close(null);
        _ok.Click += (_, _) => { if (_list.SelectedItem is CatalogItem it) Close(new ReplaceChoice(it, false)); };

        var left = new StackPanel
        {
            Spacing = 6, Width = 480,
            Children = { _search, new DockPanel { Children = { _sameKind, _count } }, _list },
        };
        DockPanel.SetDock(_sameKind, Dock.Left);
        _count.HorizontalAlignment = HorizontalAlignment.Right;
        _count.VerticalAlignment = VerticalAlignment.Center;

        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12,
            Children =
            {
                header,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 16,
                    Children = { left, new StackPanel { Spacing = 8, Children = { _preview, _info } } },
                },
                new DockPanel
                {
                    Children =
                    {
                        import,
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, _ok } },
                    },
                },
            },
        };
        DockPanel.SetDock(import, Dock.Left);
        Fill();
        Opened += (_, _) => _search.Focus();
    }

    private void Fill()
    {
        var items = DeviceSwap.Search(_search.Text, _sameKind.IsChecked == true ? _device.Kind : null);
        _list.ItemsSource = items;
        _count.Text = items.Count == 1 ? "1 modelo" : $"{items.Count} modelos";
        var current = ManufacturerCatalog.Find(_device.Reference);
        _list.SelectedItem = current is not null && items.Contains(current) ? current : items.FirstOrDefault();
        ShowSelected();
    }

    private void ShowSelected()
    {
        var it = _list.SelectedItem as CatalogItem;
        _ok.IsEnabled = it is not null;
        if (it is null)
        {
            _info.Text = "Nada coincide. Prueba con menos palabras, quita «Solo …» o importa la librería del fabricante.";
            _preview.Source = null;
            return;
        }
        var dw = it.Width - _device.Width;
        var size = Math.Abs(dw) < 0.05 ? "Mismo ancho que el actual."
            : dw > 0 ? $"{dw:0.#} mm más ancho que el actual: si pisa a los de al lado, se corren a la derecha."
            : $"{-dw:0.#} mm más estrecho que el actual.";
        _info.Text = $"{it.FullReference}\n{it.Description}\n{it.Width:0.#} × {it.Height:0.#} × {it.Depth:0.#} mm (ancho × alto × fondo). {size}\n"
                     + (it.Verified ? $"Fuente: {it.Source}." : "Medidas típicas: compruébalas en el catálogo del fabricante.");
        Render(it);
    }

    /// <summary>Vista previa: el modelo 3D de la librería o, si no trae, una caja con su medida.</summary>
    private void Render(CatalogItem it)
    {
        var mesh = it.Mesh ?? BoxMesh(it.Width, it.Height, it.Depth, DeviceLibrary.Get(it.Kind).Body);
        // Ejes de la malla: X ancho, Y hacia fuera, Z arriba. En la vista, el frente mira a la cámara.
        static Vector3 P(Vector3 v) => new(v.X / 1000, -v.Y / 1000, v.Z / 1000);
        var min = new Vector3(mesh.Min.X, -mesh.Max.Y, mesh.Min.Z) / 1000;
        var max = new Vector3(mesh.Max.X, -mesh.Min.Y, mesh.Max.Z) / 1000;
        var cam = new OrbitCamera { Yaw = -62, Pitch = 18, FieldOfView = 30, MinPitch = -60, Target = (min + max) / 2 };
        cam.Distance = Math.Max(1e-3, (max - min).Length()) / (2 * Math.Tan(cam.FieldOfView * Math.PI / 360)) * 1.2;
        _ras.Resize(PreviewW, PreviewH);
        _ras.Begin(cam, 0xFFF4F6F8, 0xFFDDE3EA);
        foreach (var (a, b, c, col) in mesh.Triangles) _ras.DrawTriangle(new Triangle(P(a), P(b), P(c), col));
        _ras.End();
        _bitmap ??= new WriteableBitmap(new PixelSize(PreviewW, PreviewH), new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = _bitmap.Lock())
        {
            var bytes = MemoryMarshal.AsBytes(_ras.Pixels.AsSpan());
            for (var y = 0; y < PreviewH; y++)
                unsafe
                {
                    bytes.Slice(y * PreviewW * 4, PreviewW * 4).CopyTo(new Span<byte>((byte*)fb.Address + (long)y * fb.RowBytes, PreviewW * 4));
                }
        }
        _preview.Source = null;
        _preview.Source = _bitmap;
    }

    private static DeviceMesh BoxMesh(double w, double h, double d, uint color)
    {
        var m = new DeviceMesh();
        Vector3 V(int i) => new((i & 1) == 0 ? 0 : (float)w, (i & 2) == 0 ? 0 : (float)d, (i & 4) == 0 ? 0 : (float)h);
        int[][] faces = [[0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6], [0, 2, 6, 4], [1, 5, 7, 3]];
        foreach (var f in faces)
        {
            m.Add(V(f[0]), V(f[1]), V(f[2]), color);
            m.Add(V(f[0]), V(f[2]), V(f[3]), color);
        }
        return m.Seal();
    }
}
