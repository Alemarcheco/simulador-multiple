using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Simulador.Cad3D.Geometry;
using Simulador.Cad3D.Geometry.Model;

namespace Simulador.Cad3D.Rendering;

/// <summary>
/// Contenedor del visor 3D: intenta OpenGL y, si el equipo no lo tiene (o CAD3D_SOFTWARE_VIEW=1), usa el visor por software.
/// Gestiona el ratón y la cámara para los dos, y dibuja encima las cotas del plano de trabajo y la escala.
/// </summary>
public sealed class ViewportHost : Border
{
    private readonly OrbitCamera _camera = new();
    private readonly Viewport3D _software;
    private GlViewport3D? _gl;
    private IReadOnlyList<RenderItem> _items = Array.Empty<RenderItem>();
    private readonly Panel _layers = new();
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };
    private readonly Border _widthLabel = DimLabel();
    private readonly Border _depthLabel = DimLabel();
    private readonly TextBlock _legend = new() { Foreground = Brushes.White, FontSize = 12 };
    private GridSpec _grid = GridSpec.Default;

    /// <summary>Se lanza cuando cambia el motor de dibujo (para mostrarlo en la barra de estado).</summary>
    public event Action<string>? RendererChanged;

    public string RendererName { get; private set; } = "iniciando…";

    public OrbitCamera Camera => _camera;

    public ViewportHost()
    {
        Background = Viewport3D.Background;
        ClipToBounds = true;
        Focusable = true;
        _software = new Viewport3D(_camera);
        _camera.Changed += Redraw;
        _camera.AttachInput(this);

        _overlay.Children.Add(_widthLabel);
        _overlay.Children.Add(_depthLabel);
        var legend = new Border
        {
            Child = _legend,
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x15, 0x18, 0x1D)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 4),
            Margin = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
        };
        Child = _layers;
        SizeChanged += (_, _) => PlaceLabels();

        if (Environment.GetEnvironmentVariable("CAD3D_SOFTWARE_VIEW") == "1")
        {
            _layers.Children.Add(_software);
            _layers.Children.Add(_overlay);
            _layers.Children.Add(legend);
            RendererName = "software";
            return;
        }
        _gl = new GlViewport3D(_camera);
        _gl.Failed += reason => FallBack($"OpenGL no disponible: {reason}");
        _layers.Children.Add(_gl);
        _layers.Children.Add(_overlay);
        _layers.Children.Add(legend);
        // Si OpenGL no arranca en unos segundos desde que el visor se ve (equipo sin aceleración), se pasa al visor por software.
        bool timerStarted = false;
        LayoutUpdated += (_, _) =>
        {
            if (timerStarted || _gl is null || Bounds.Width < 1 || !IsEffectivelyVisible) return;
            timerStarted = true;
            DispatcherTimer.RunOnce(() =>
            {
                if (_gl is { GlReady: true }) { RendererName = _gl.Renderer; RendererChanged?.Invoke(RendererName); }
                else if (_gl is not null) FallBack("OpenGL no arrancó");
            }, TimeSpan.FromSeconds(3));
        };
    }

    private static Border DimLabel() => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xC8, 0xF2, 0xC1, 0x4E)),
        CornerRadius = new CornerRadius(3),
        Padding = new Thickness(5, 1),
        Child = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)), FontSize = 12, FontWeight = FontWeight.SemiBold },
    };

    private void FallBack(string reason)
    {
        if (_gl is null) return;
        _layers.Children.Remove(_gl);
        _gl = null;
        _layers.Children.Insert(0, _software);
        _software.SetItems(_items);
        _software.SetGrid(_grid);
        RendererName = $"software ({reason})";
        RendererChanged?.Invoke(RendererName);
    }

    private void Redraw()
    {
        if (_gl is not null) _gl.RequestNextFrameRendering();
        else _software.InvalidateVisual();
        PlaceLabels();
    }

    public void SetItems(IReadOnlyList<RenderItem> items)
    {
        _items = items;
        if (_gl is not null) _gl.SetItems(items);
        else _software.SetItems(items);
    }

    /// <summary>Plano de trabajo a dibujar: medida (mm) y paso de la rejilla.</summary>
    public void SetWorkplane(double width, double depth, double step)
    {
        double draw = Workplane.DrawStep(width, depth, step);
        var grid = new GridSpec(width / 2, depth / 2, draw, Workplane.MajorEvery(draw));
        _grid = grid;
        _software.SetGrid(grid);
        _gl?.SetGrid(grid);
        ((TextBlock)_widthLabel.Child!).Text = Workplane.Format(width);
        ((TextBlock)_depthLabel.Child!).Text = Workplane.Format(depth);
        _legend.Text = Workplane.Legend(width, depth, draw)
                       + (Math.Abs(draw - step) > 1e-9 ? $"\n(rejilla de {Workplane.Format(step)} demasiado fina para este tamaño: se dibuja cada {Workplane.Format(draw)})" : "")
                       + $"\nLíneas marcadas cada {Workplane.Format(draw * grid.MajorEvery)}";
        Redraw();
    }

    /// <summary>Encuadra el plano de trabajo y las piezas, para verlos en primer plano.</summary>
    public void FitAll()
    {
        var meshes = _items.Where(i => !i.Overlay && i.Mesh.Vertices.Count > 0).Select(i => i.Mesh.Bounds()).ToList();
        var min = new Vec3(-_grid.HalfX, -_grid.HalfY, 0);
        var max = new Vec3(_grid.HalfX, _grid.HalfY, 0);
        foreach (var (a, b) in meshes) { min = Vec3.Min(min, a); max = Vec3.Max(max, b); }
        _camera.FitBox(min, max, 1.15);
    }

    /// <summary>Encuadra solo las piezas (para ver de cerca una pieza pequeña).</summary>
    public void FitModel() => _camera.Fit(_items.Where(i => !i.Overlay).Select(i => i.Mesh));

    public void SetView(double yaw, double pitch) => _camera.SetView(yaw, pitch);

    /// <summary>Coloca las cotas del plano junto a su borde delantero y al derecho.</summary>
    private void PlaceLabels()
    {
        var size = Bounds.Size;
        if (size.Width < 1) return;
        var (eye, right, up, forward) = _camera.Basis();
        double focal = Math.Min(size.Width, size.Height) * OrbitCamera.FocalFactor;
        Point? Project(Vec3 p)
        {
            var d = p - eye;
            double z = d.Dot(forward);
            if (z < 1) return null;
            return new Point(size.Width / 2 + focal * d.Dot(right) / z, size.Height / 2 - focal * d.Dot(up) / z);
        }
        double off = Math.Max(_grid.HalfX, _grid.HalfY) * 0.06;
        Put(_widthLabel, Project(new Vec3(0, -_grid.HalfY - off, 0)));
        Put(_depthLabel, Project(new Vec3(_grid.HalfX + off, 0, 0)));

        void Put(Border label, Point? p)
        {
            label.IsVisible = p is { } q && q.X > -50 && q.Y > -50 && q.X < size.Width + 50 && q.Y < size.Height + 50;
            if (p is not { } pt) return;
            label.Measure(Size.Infinity);
            Canvas.SetLeft(label, pt.X - label.DesiredSize.Width / 2);
            Canvas.SetTop(label, pt.Y - label.DesiredSize.Height / 2);
        }
    }
}
