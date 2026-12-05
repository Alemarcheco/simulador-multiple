using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Simulador.Civil.Model;
using Simulador.Core.Building;

namespace Simulador.Civil.Views;

public enum PlanTool { Select, Wall, Room, Door, Window, Stair, Fixture, Route, Rename, CalibrateUnderlay, MoveUnderlay, RotateUnderlay, Column, Beam, Link }

/// <summary>
/// Planta 2D editable de un nivel. Ratón: izquierdo dibuja/selecciona, derecho termina o cancela,
/// rueda acerca/aleja, botón central (o espacio + arrastrar) desplaza la vista.
/// </summary>
public sealed partial class PlanCanvas : Control
{
    private readonly BuildingDocument _doc;
    private double _scale = 40;           // píxeles por metro
    private Point _pan = new(60, 60);     // posición en pantalla del origen
    private Point2? _cursor;              // posición del ratón en metros (ya con imán)
    private Point2? _drawStart;           // inicio del muro/rectángulo en curso
    private Point? _panStart;
    private string? _routeFrom;
    private bool _spaceDown;
    private Point2? _secondPoint;         // giro del calco: pivote → punto de partida → destino
    private readonly Dictionary<string, Bitmap?> _images = [];

    public PlanCanvas(BuildingDocument doc)
    {
        _doc = doc;
        ClipToBounds = true;
        Focusable = true;
        doc.Changed += (_, _) => InvalidateVisual();
    }

    public string LevelId { get; set; } = "N0";
    public PlanTool Tool { get; set; } = PlanTool.Select;
    public double GridStep { get; set; } = 0.05;
    public double WallThickness { get; set; } = 0.15;
    public double WallHeight { get; set; } = 2.8;
    public double DoorWidth { get; set; } = 0.8;
    public double WindowWidth { get; set; } = 1.2;
    public double StairWidth { get; set; } = 1.0;
    public StairShape StairShape { get; set; } = StairShape.Straight;
    public bool StairTurnLeft { get; set; } = true;
    public FixtureType FixtureType { get; set; } = FixtureCatalog.Tomacorriente;
    public string? SelectedId { get; private set; }

    /// <summary>Se dispara al cambiar la selección.</summary>
    public event EventHandler? SelectionChanged;
    /// <summary>Mensajes para la barra de estado (medidas, ayuda de la herramienta).</summary>
    public event EventHandler<string>? Status;
    /// <summary>Calco sobre el que actúan escalar, mover y girar; null = el primero del nivel.</summary>
    public string? ActiveUnderlayId { get; set; }
    /// <summary>Pide la medida real (m) de un tramo que en el calco mide lo indicado.</summary>
    public Func<double, Task<double?>>? AskRealDistance { get; set; }

    private Underlay? ActiveUnderlay =>
        _doc.Underlays.FirstOrDefault(u => u.Id == ActiveUnderlayId && u.LevelId == LevelId)
        ?? _doc.Underlays.FirstOrDefault(u => u.LevelId == LevelId && u.Visible);

    /// <summary>Pide al usuario un nombre y uso para la habitación en un punto.</summary>
    public Func<Point2, Task<(string Name, string Use)?>>? AskSpaceName { get; set; }

    // ---------------------------------------------------------------- copiar, pegar y Ctrl + arrastrar
    private static object? _clip;
    private int _pasteCount;
    private bool _pointerInside;
    // Ctrl + arrastrar: original, punto donde se pulsó y Id de la copia (cuando ya se ha creado).
    private (object Original, Point2 From, Point ScreenFrom, string? CopyId)? _copyDrag;

    public bool CanCopy => Simulation is null && _doc.CanCopy(SelectedId);
    public bool CanPaste => Simulation is null && _clip is not null;

    public void CopySelection()
    {
        if (!CanCopy) return;
        _clip = _doc.Find(SelectedId);
        _pasteCount = 0;
        Status?.Invoke(this, "Copiado. Pegar (Ctrl+V) lo pone donde esté el ratón (o al lado del original). Funciona también en otra planta.");
    }

    /// <summary>Pega donde está el ratón si está sobre el plano; si no, un poco desplazado del original.</summary>
    public void Paste()
    {
        if (!CanPaste || _clip is not { } item) return;
        var anchor = Anchor(item);
        Point2 offset;
        if (_pointerInside && _cursor is { } c) offset = c - anchor;
        else { _pasteCount++; offset = new Point2(0.5 * _pasteCount, -0.5 * _pasteCount); }
        string? id = null;
        _doc.Edit(ed => id = ed.AddCopy(item, offset, LevelId));
        if (id is null)
        {
            _doc.Undo(); // nada que deshacer: quita el punto vacío
            Status?.Invoke(this, "No se puede pegar aquí: los elementos de pared necesitan un muro cerca.");
            return;
        }
        Select(id);
    }

    public bool CanDelete => Simulation is null && SelectedId is { } id && !id.Contains("-R");

    public void DeleteSelection()
    {
        if (!CanDelete) return;
        var id = SelectedId!;
        _doc.Edit(ed => ed.Delete(id));
        Select(null);
    }

    public void CutSelection()
    {
        if (!CanCopy) return;
        CopySelection();
        DeleteSelection();
    }

    /// <summary>Punto de referencia de un elemento (centro o arranque), el que se lleva al ratón al pegar.</summary>
    private static Point2 Anchor(object item) => item switch
    {
        PlacedFixture f => f.Position.Xy,
        Column c => c.Center,
        Beam b => (b.Start + b.End) * 0.5,
        Wall w => (w.Start + w.End) * 0.5,
        Stair st => st.Start,
        _ => new Point2(0, 0),
    };

    public void Select(string? id)
    {
        SelectedId = id;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public void CancelCurrent()
    {
        _drawStart = null;
        _secondPoint = null;
        _routeFrom = null;
        _linkSwitch = null;
        InvalidateVisual();
    }

    /// <summary>Encuadra todo el nivel en la vista.</summary>
    public void ZoomToFit()
    {
        var pts = _doc.Walls.Where(w => w.LevelId == LevelId).SelectMany(w => new[] { w.Start, w.End }).ToList();
        pts.AddRange(_doc.Underlays.Where(u => u.LevelId == LevelId && u.Visible).SelectMany(u => u.Corners));
        if (pts.Count == 0 || Bounds.Width < 10) { _scale = 40; _pan = new(60, Bounds.Height - 60); InvalidateVisual(); return; }
        double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X), minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
        double w = Math.Max(maxX - minX, 1), h = Math.Max(maxY - minY, 1);
        _scale = Math.Min((Bounds.Width - 80) / w, (Bounds.Height - 80) / h);
        _pan = new Point(40 - minX * _scale + (Bounds.Width - 80 - w * _scale) / 2, Bounds.Height - 40 + minY * _scale - (Bounds.Height - 80 - h * _scale) / 2);
        InvalidateVisual();
    }

    // ------------------------------------------------------------ coordenadas (Y hacia arriba en el mundo)

    private Point ToScreen(Point2 p) => new(_pan.X + p.X * _scale, _pan.Y - p.Y * _scale);
    private Point2 ToWorld(Point s) => new((s.X - _pan.X) / _scale, (_pan.Y - s.Y) / _scale);

    private Point2 Snap(Point2 p, Point2? orthoFrom = null)
    {
        // Imán a extremos de muros existentes.
        double tol = 8 / _scale;
        foreach (var w in _doc.Walls.Where(w => w.LevelId == LevelId))
        {
            if (w.Start.DistanceTo(p) < tol) return w.Start;
            if (w.End.DistanceTo(p) < tol) return w.End;
        }
        // Imán a los extremos de las líneas del calco: así se calca el plano con precisión.
        if (SnapToUnderlay(p, tol) is { } u) return u;
        if (orthoFrom is { } o)
        {
            // Ortogonal si el ángulo está a menos de ~7° de un eje.
            var d = p - o;
            if (Math.Abs(d.Y) < Math.Abs(d.X) * 0.12) p = new(p.X, o.Y);
            else if (Math.Abs(d.X) < Math.Abs(d.Y) * 0.12) p = new(o.X, p.Y);
        }
        return new(Math.Round(p.X / GridStep) * GridStep, Math.Round(p.Y / GridStep) * GridStep);
    }

    /// <summary>Extremo de línea de un calco visible del nivel a menos de <paramref name="tol"/> metros.</summary>
    private Point2? SnapToUnderlay(Point2 p, double tol)
    {
        Point2? best = null;
        double bestD = tol;
        foreach (var u in _doc.Underlays.Where(u => u.LevelId == LevelId && u.Visible && u.Kind == UnderlayKind.Dxf))
        {
            // Se busca en coordenadas locales para no transformar todo el dibujo en cada movimiento del ratón.
            var local = u.ToLocal(p);
            double lt = bestD / u.Scale;
            foreach (var s in u.Segments)
            {
                if (u.HiddenLayers.Count > 0 && u.HiddenLayers.Contains(s.Layer)) continue;
                double da = s.A.DistanceTo(local), db = s.B.DistanceTo(local);
                if (da < lt) { lt = da; best = u.ToPlan(s.A); bestD = da * u.Scale; }
                if (db < lt) { lt = db; best = u.ToPlan(s.B); bestD = db * u.Scale; }
            }
        }
        return best;
    }

    // ------------------------------------------------------------ dibujo

    private static readonly IBrush Bg = new SolidColorBrush(Color.FromRgb(250, 250, 247));
    private static readonly IPen GridMinor = new Pen(new SolidColorBrush(Color.FromArgb(25, 0, 0, 0)), 1);
    private static readonly IPen GridMajor = new Pen(new SolidColorBrush(Color.FromArgb(55, 0, 0, 0)), 1);
    private static readonly IBrush WallFill = new SolidColorBrush(Color.FromRgb(70, 70, 75));
    private static readonly IBrush WallFillOther = new SolidColorBrush(Color.FromArgb(40, 70, 70, 75));
    private static readonly IBrush RoomFill = new SolidColorBrush(Color.FromArgb(28, 60, 130, 200));
    private static readonly IBrush SelBrush = new SolidColorBrush(Color.FromArgb(120, 255, 140, 0));
    private static readonly IPen SelPen = new Pen(Brushes.DarkOrange, 2);
    private static readonly IPen OpeningPen = new Pen(Brushes.SteelBlue, 1.5);
    private static readonly IPen DimPen = new Pen(Brushes.DimGray, 1, new DashStyle([4, 3], 0));
    private static readonly IPen StairPen = new Pen(new SolidColorBrush(Color.FromRgb(120, 80, 40)), 1.2);
    private static readonly IPen RoutePenE = new Pen(Brushes.OrangeRed, 2, new DashStyle([6, 3], 0));
    private static readonly IPen RoutePenH = new Pen(Brushes.DodgerBlue, 2, new DashStyle([6, 3], 0));
    private static readonly Typeface Face = new(FontFamily.Default);

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Bg, new Rect(Bounds.Size));
        DrawGrid(ctx);

        var level = _doc.Levels.FirstOrDefault(l => l.Id == LevelId);
        if (level is null) return;

        foreach (var u in _doc.Underlays.Where(u => u.LevelId == LevelId && u.Visible)) DrawUnderlay(ctx, u);

        // Nivel inferior como calco tenue.
        var below = _doc.Levels.Where(l => l.Elevation < level.Elevation - 1e-6).MaxBy(l => l.Elevation);
        if (below is not null)
            foreach (var w in _doc.Walls.Where(w => w.LevelId == below.Id)) DrawWallBody(ctx, w, WallFillOther, null);

        foreach (var s in _doc.Spaces.Where(s => s.LevelId == LevelId))
        {
            ctx.DrawGeometry(s.Id == SelectedId ? SelBrush : RoomFill, null, Poly(s.Outline));
        }

        foreach (var st in _doc.Stairs.Where(s => s.LevelId == LevelId)) DrawStair(ctx, st);
        foreach (var w in _doc.Walls.Where(w => w.LevelId == LevelId)) DrawWall(ctx, w);
        DrawStructure(ctx);
        if (Simulation is not null) DrawLightPools(ctx);
        foreach (var r in _doc.Routes) DrawRoute(ctx, r);
        DrawSwitchLinks(ctx);
        foreach (var f in _doc.Fixtures.Where(f => f.LevelId == LevelId)) DrawFixture(ctx, f);

        foreach (var s in _doc.Spaces.Where(s => s.LevelId == LevelId))
        {
            var cw = Geo.Centroid(s.Outline);
            var c = ToScreen(cw);
            // Si hay una luminaria en el centro, el nombre se sube para que no la tape.
            if (_doc.Fixtures.Any(f => f.LevelId == LevelId && f.ModuleId == "electrico" && f.Position.Xy.DistanceTo(cw) < 0.6))
                c = new Point(c.X, c.Y - Math.Clamp(0.12 * _scale, 6, 14) - 30);
            DrawLabel(ctx, $"{s.Name}\n{s.Area.ToString("0.0", CultureInfo.CurrentCulture)} m²", c, 12, Brushes.Black, center: true);
        }

        DrawPreview(ctx);
    }

    private static readonly IPen UnderlayPen = new Pen(new SolidColorBrush(Color.FromRgb(40, 90, 160)), 1);
    private static readonly IPen ToolPen = new Pen(Brushes.MediumVioletRed, 1.5, new DashStyle([5, 3], 0));

    private void DrawUnderlay(DrawingContext ctx, Underlay u)
    {
        using var _ = ctx.PushOpacity(Math.Clamp(u.Opacity, 0.05, 1));
        if (u.Kind == UnderlayKind.Dxf)
        {
            // Solo lo que cae en pantalla, para que un plano grande no frene el dibujo.
            var view = new Rect(Bounds.Size).Inflate(4);
            foreach (var s in u.PlanSegments())
            {
                var a = ToScreen(s.A);
                var b = ToScreen(s.B);
                if (!view.Intersects(new Rect(a, b).Inflate(1))) continue;
                ctx.DrawLine(UnderlayPen, a, b);
            }
            return;
        }

        var bmp = Image(u.ImagePath);
        if (bmp is null)
        {
            var c = u.Corners.Select(ToScreen).ToList();
            ctx.DrawGeometry(null, UnderlayPen, Poly(u.Corners));
            DrawLabel(ctx, $"No se encuentra la imagen\n{u.ImagePath}", c[0] + new Point(8, 8), 12, Brushes.Firebrick, center: false);
            return;
        }
        double a0 = u.Rotation * Math.PI / 180, cs = Math.Cos(a0), sn = Math.Sin(a0), k = _scale * u.Scale;
        var m = new Matrix(k * cs, -k * sn, k * sn, k * cs, _pan.X + _scale * u.Origin.X, _pan.Y - _scale * u.Origin.Y);
        using (ctx.PushTransform(m))
            ctx.DrawImage(bmp, new Rect(0, 0, bmp.PixelSize.Width, bmp.PixelSize.Height));
    }

    private Bitmap? Image(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_images.TryGetValue(path, out var cached)) return cached;
        Bitmap? bmp = null;
        try { if (File.Exists(path)) bmp = new Bitmap(path); }
        catch (Exception) { bmp = null; }
        _images[path] = bmp;
        return bmp;
    }

    private void DrawGrid(DrawingContext ctx)
    {
        double step = _scale >= 30 ? 0.5 : _scale >= 8 ? 1 : 5;
        var a = ToWorld(new Point(0, Bounds.Height));
        var b = ToWorld(new Point(Bounds.Width, 0));
        for (double x = Math.Floor(a.X / step) * step; x <= b.X; x += step)
        {
            var pen = Math.Abs(x / (step * 10) - Math.Round(x / (step * 10))) < 1e-6 || Math.Abs(x - Math.Round(x)) < 1e-6 && step < 1 ? GridMajor : GridMinor;
            ctx.DrawLine(pen, ToScreen(new(x, a.Y)), ToScreen(new(x, b.Y)));
        }
        for (double y = Math.Floor(a.Y / step) * step; y <= b.Y; y += step)
        {
            var pen = Math.Abs(y / (step * 10) - Math.Round(y / (step * 10))) < 1e-6 || Math.Abs(y - Math.Round(y)) < 1e-6 && step < 1 ? GridMajor : GridMinor;
            ctx.DrawLine(pen, ToScreen(new(a.X, y)), ToScreen(new(b.X, y)));
        }
    }

    private StreamGeometry Poly(IReadOnlyList<Point2> pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(ToScreen(pts[0]), true);
        foreach (var p in pts.Skip(1)) c.LineTo(ToScreen(p));
        c.EndFigure(true);
        return g;
    }

    /// <summary>Rectángulo del muro entre dos distancias a lo largo del eje.</summary>
    private static Point2[] WallQuad(Wall w, double from, double to)
    {
        var d = w.Direction;
        var n = d.Perp() * (w.Thickness / 2);
        var a = w.Start + d * from;
        var b = w.Start + d * to;
        return [a - n, b - n, b + n, a + n];
    }

    private void DrawWallBody(DrawingContext ctx, Wall w, IBrush fill, IPen? pen)
    {
        // El muro se dibuja en tramos, dejando los huecos de puertas y ventanas.
        var gaps = _doc.Openings.Where(o => o.HostWallId == w.Id)
            .Select(o => (Lo: Math.Max(0, o.Offset - o.Width / 2), Hi: Math.Min(w.Length, o.Offset + o.Width / 2)))
            .OrderBy(g => g.Lo).ToList();
        // Prolongar medio espesor en los extremos para que las esquinas queden cerradas.
        double pos = -w.Thickness / 2;
        foreach (var (lo, hi) in gaps)
        {
            if (lo > pos) ctx.DrawGeometry(fill, pen, Poly(WallQuad(w, pos, lo)));
            pos = Math.Max(pos, hi);
        }
        if (w.Length + w.Thickness / 2 > pos) ctx.DrawGeometry(fill, pen, Poly(WallQuad(w, pos, w.Length + w.Thickness / 2)));
    }

    private void DrawWall(DrawingContext ctx, Wall w)
    {
        bool sel = w.Id == SelectedId;
        DrawWallBody(ctx, w, sel ? Brushes.DarkOrange : WallFill, null);
        foreach (var o in _doc.Openings.Where(o => o.HostWallId == w.Id)) DrawOpening(ctx, w, o);
    }

    private void DrawOpening(DrawingContext ctx, Wall w, Opening o)
    {
        bool sel = o.Id == SelectedId;
        var pen = sel ? SelPen : OpeningPen;
        var d = w.Direction;
        var n = d.Perp();
        if (o.Kind == OpeningKind.Window)
        {
            // Tres líneas paralelas (marco y vidrio).
            foreach (var k in new[] { -0.5, 0, 0.5 })
            {
                var off = n * (w.Thickness * k);
                ctx.DrawLine(pen, ToScreen(w.Start + d * (o.Offset - o.Width / 2) + off), ToScreen(w.Start + d * (o.Offset + o.Width / 2) + off));
            }
            return;
        }
        var hinge = w.Start + d * (o.HingeAtStart ? o.Offset - o.Width / 2 : o.Offset + o.Width / 2);
        var closed = w.Start + d * (o.HingeAtStart ? o.Offset + o.Width / 2 : o.Offset - o.Width / 2);
        var side = n * (o.SwingLeft ? 1 : -1);
        var face = side * (w.Thickness / 2);
        var open = hinge + face + side * o.Width;
        ctx.DrawLine(pen, ToScreen(hinge + face), ToScreen(open));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(ToScreen(open), false);
            bool cw = o.HingeAtStart == o.SwingLeft; // sentido del arco en pantalla (Y invertida)
            c.ArcTo(ToScreen(closed + face), new Size(o.Width * _scale, o.Width * _scale), 0, false, cw ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
            c.EndFigure(false);
        }
        ctx.DrawGeometry(null, new Pen(pen.Brush, 1, new DashStyle([3, 2], 0)), g);
    }

    private void DrawStair(DrawingContext ctx, Stair s)
    {
        bool sel = s.Id == SelectedId;
        IBrush fill = sel ? SelBrush : new SolidColorBrush(Color.FromArgb(40, 160, 110, 60));
        foreach (var part in s.Parts) ctx.DrawGeometry(fill, StairPen, Poly(part));
        // Líneas de peldaño (borde delantero de cada huella menos la primera) y descanso.
        var steps = s.Steps;
        for (int i = 0; i < steps.Count; i++)
        {
            var o = steps[i].Outline;
            if (steps[i].IsLanding) continue;
            bool firstOfFlight = i == 0 || steps[i - 1].IsLanding;
            if (!firstOfFlight) ctx.DrawLine(StairPen, ToScreen(o[0]), ToScreen(o[3]));
        }
        // Línea de huella con flecha de subida: pasa por el centro de cada tramo y del descanso.
        var path = new List<Point2> { s.Start };
        foreach (var st in steps)
        {
            var o = st.Outline;
            path.Add(new Point2(o.Average(p => p.X), o.Average(p => p.Y)));
        }
        path.Add(s.Arrival);
        path = SimplifyPath(path);
        for (int i = 0; i + 1 < path.Count; i++) ctx.DrawLine(StairPen, ToScreen(path[i]), ToScreen(path[i + 1]));
        if (path.Count >= 2)
        {
            var end = path[^1];
            var d = path[^1] - path[^2];
            if (d.Length > 1e-9)
            {
                d = d * (1 / d.Length);
                ctx.DrawLine(StairPen, ToScreen(end), ToScreen(end - d * 0.25 + d.Perp() * 0.12));
                ctx.DrawLine(StairPen, ToScreen(end), ToScreen(end - d * 0.25 - d.Perp() * 0.12));
            }
        }
        DrawLabel(ctx, "sube", ToScreen(s.Start - s.Direction * 0.2), 10, StairPen.Brush!, center: true);
    }

    /// <summary>Quita los puntos intermedios alineados para dibujar la línea de huella con pocos tramos.</summary>
    private static List<Point2> SimplifyPath(List<Point2> pts)
    {
        var r = new List<Point2>();
        foreach (var p in pts)
        {
            if (r.Count > 0 && r[^1].DistanceTo(p) < 1e-6) continue;
            if (r.Count >= 2)
            {
                var a = r[^2];
                var b = r[^1];
                double cross = (b.X - a.X) * (p.Y - b.Y) - (b.Y - a.Y) * (p.X - b.X);
                if (Math.Abs(cross) < 1e-6) r[^1] = p;
                else r.Add(p);
            }
            else r.Add(p);
        }
        return r;
    }

    private void DrawRoute(DrawingContext ctx, Route r)
    {
        var pen = r.ModuleId == "hidraulica" ? RoutePenH : ConduitPen(r);
        if (r.Id == SelectedId) pen = SelPen;
        var level = _doc.Levels.First(l => l.Id == LevelId);
        foreach (var s in r.Segments)
        {
            // Solo los tramos de este nivel.
            double z = Math.Min(s.Start.Z, s.End.Z);
            if (z < level.Elevation - 1e-6 || z > level.Elevation + level.Height + 1e-6) continue;
            if (s.Start.Xy.DistanceTo(s.End.Xy) < 1e-6) continue;
            ctx.DrawLine(pen, ToScreen(s.Start.Xy), ToScreen(s.End.Xy));
        }
    }

    private void DrawPreview(DrawingContext ctx)
    {
        if (_cursor is not { } c) return;
        var cs = ToScreen(c);
        ctx.DrawLine(GridMajor, new Point(cs.X - 8, cs.Y), new Point(cs.X + 8, cs.Y));
        ctx.DrawLine(GridMajor, new Point(cs.X, cs.Y - 8), new Point(cs.X, cs.Y + 8));

        if (_drawStart is { } s && Tool == PlanTool.Wall)
        {
            var w = new Wall("_", LevelId, s, c, WallThickness, WallHeight);
            if (w.Length > 1e-6) ctx.DrawGeometry(SelBrush, SelPen, Poly(WallQuad(w, 0, w.Length)));
            DrawLabel(ctx, $"{w.Length:0.00} m", ToScreen((s + c) * 0.5), 12, Brushes.DarkOrange, center: true);
        }
        else if (_drawStart is { } r && Tool == PlanTool.Room)
        {
            ctx.DrawGeometry(SelBrush, SelPen, Poly([r, new(c.X, r.Y), c, new(r.X, c.Y)]));
            DrawLabel(ctx, $"{Math.Abs(c.X - r.X):0.00} × {Math.Abs(c.Y - r.Y):0.00} m", ToScreen((r + c) * 0.5), 12, Brushes.DarkOrange, center: true);
        }
        else if (_drawStart is { } st && Tool == PlanTool.Stair)
        {
            var dir = c - st;
            if (dir.Length > 1e-6)
            {
                var stair = new Stair("_", LevelId, st, Math.Atan2(dir.Y, dir.X), StairWidth, CurrentRise(), StairShape, StairTurnLeft);
                foreach (var part in stair.Parts) ctx.DrawGeometry(SelBrush, SelPen, Poly(part));
                var d = stair.Design;
                var (len, breadth) = stair.Footprint;
                DrawLabel(ctx, $"{d.Risers} escalones de {d.Riser * 100:0.0} cm, huella {d.Tread * 100:0.0} cm, caja {len:0.00} × {breadth:0.00} m",
                    ToScreen(st) + new Point(10, 10), 12, Brushes.DarkOrange, center: false);
            }
        }
        else if (_drawStart is { } u0 && Tool is PlanTool.CalibrateUnderlay or PlanTool.MoveUnderlay)
        {
            ctx.DrawLine(ToolPen, ToScreen(u0), cs);
            DrawLabel(ctx, Tool == PlanTool.CalibrateUnderlay ? $"{u0.DistanceTo(c):0.000} m en el calco" : $"Δ {c.X - u0.X:0.00}, {c.Y - u0.Y:0.00} m",
                ToScreen((u0 + c) * 0.5) + new Point(8, -16), 12, Brushes.MediumVioletRed, center: false);
        }
        else if (_drawStart is { } pivot && Tool == PlanTool.RotateUnderlay)
        {
            ctx.DrawEllipse(null, ToolPen, ToScreen(pivot), 5, 5);
            if (_secondPoint is { } from)
            {
                ctx.DrawLine(ToolPen, ToScreen(pivot), ToScreen(from));
                ctx.DrawLine(ToolPen, ToScreen(pivot), cs);
                double deg = (Math.Atan2(c.Y - pivot.Y, c.X - pivot.X) - Math.Atan2(from.Y - pivot.Y, from.X - pivot.X)) * 180 / Math.PI;
                deg = (deg + 540) % 360 - 180;
                DrawLabel(ctx, $"{deg:0.0}°", cs + new Point(10, -16), 12, Brushes.MediumVioletRed, center: false);
            }
            else ctx.DrawLine(ToolPen, ToScreen(pivot), cs);
        }
        else if (Tool == PlanTool.Route && _routeFrom is not null)
        {
            var f = _doc.Fixtures.FirstOrDefault(x => x.Id == _routeFrom);
            if (f is not null) ctx.DrawLine(DimPen, ToScreen(f.Position.Xy), cs);
        }
        else DrawElectricalPreview(ctx, c, cs);
    }

    private void DrawLabel(DrawingContext ctx, string text, Point at, double size, IBrush brush, bool center)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, brush);
        if (!center) { ctx.DrawText(ft, at); return; }
        double w = ft.Width;
        ft.MaxTextWidth = w + 1;
        ft.TextAlignment = TextAlignment.Center;
        ctx.DrawText(ft, new Point(at.X - (w + 1) / 2, at.Y - ft.Height / 2));
    }

    // ------------------------------------------------------------ ratón y teclado

    private double CurrentRise()
    {
        var lvl = _doc.GetLevel(LevelId);
        var above = _doc.Levels.Where(l => l.Elevation > lvl.Elevation + 1e-6).MinBy(l => l.Elevation);
        return above is null ? lvl.Height : above.Elevation - lvl.Elevation;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var m = e.GetPosition(this);
        var before = ToWorld(m);
        _scale = Math.Clamp(_scale * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15), 2, 400);
        var after = ToScreen(before);
        _pan = new Point(_pan.X + m.X - after.X, _pan.Y + m.Y - after.Y);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Space) _spaceDown = true;
        else if (e.Key == Key.Escape) CancelCurrent();
        else if (e.Key is Key.Delete or Key.Back && SelectedId is { } id && !id.Contains("-R"))
        {
            _doc.Edit(ed => ed.Delete(id));
            Select(null);
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key == Key.Space) _spaceDown = false;
        base.OnKeyUp(e);
    }

    protected override async void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var pt = e.GetCurrentPoint(this);
        var pos = e.GetPosition(this);
        if (pt.Properties.IsMiddleButtonPressed || (_spaceDown && pt.Properties.IsLeftButtonPressed))
        {
            StartPan(e, pos);
            return;
        }
        if (pt.Properties.IsRightButtonPressed)
        {
            CancelCurrent();
            return;
        }
        if (!pt.Properties.IsLeftButtonPressed) return;

        var raw = ToWorld(pos);
        if (Simulation is not null)
        {
            if (HitFixture(raw) is { } simHit) SimClick?.Invoke(this, (simHit, e.KeyModifiers));
            else StartPan(e, pos); // zona vacía: arrastrando se mueve la vista
            return;
        }
        var p = Snap(raw, _drawStart);
        switch (Tool)
        {
            case PlanTool.Select:
            {
                var hit = HitTest(raw);
                Select(hit);
                if (hit is null) StartPan(e, pos); // zona vacía: arrastrando se mueve la vista
                else if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && _doc.Find(SelectedId) is { } original)
                {
                    _copyDrag = (original, raw, pos, null);
                    e.Pointer.Capture(this);
                }
                break;
            }

            case PlanTool.Wall:
                if (_drawStart is { } s)
                {
                    if (s.DistanceTo(p) > 0.05)
                        _doc.Edit(ed => ed.AddWall(LevelId, s, p, WallThickness, WallHeight));
                    // Encadenar: el siguiente muro empieza donde acabó este, salvo que se cierre sobre un extremo existente.
                    bool closed = _doc.Walls.Count(w => w.LevelId == LevelId && (w.Start.DistanceTo(p) < 1e-6 || w.End.DistanceTo(p) < 1e-6)) > 1;
                    _drawStart = closed ? null : p;
                }
                else _drawStart = p;
                break;

            case PlanTool.Room:
                if (_drawStart is { } r)
                {
                    if (Math.Abs(p.X - r.X) > 0.3 && Math.Abs(p.Y - r.Y) > 0.3)
                        _doc.Edit(ed => ed.AddWallLoop(LevelId, [r, new(p.X, r.Y), p, new(r.X, p.Y)], WallThickness, WallHeight));
                    _drawStart = null;
                }
                else _drawStart = p;
                break;

            case PlanTool.Door:
            case PlanTool.Window:
                PlaceOpening(raw);
                break;

            case PlanTool.Stair:
                if (_drawStart is { } st)
                {
                    var dir = p - st;
                    if (dir.Length > 0.1)
                        _doc.Edit(ed => ed.AddStair(LevelId, st, Math.Atan2(dir.Y, dir.X), StairWidth, CurrentRise(), StairShape, StairTurnLeft));
                    _drawStart = null;
                }
                else _drawStart = p;
                break;

            case PlanTool.Fixture:
                PlaceFixture(raw);
                break;

            case PlanTool.Column:
                PlaceColumn(p);
                break;

            case PlanTool.Beam:
                BeamClick(SnapToColumn(raw) ?? p);
                break;

            case PlanTool.Link:
                LinkClick(raw, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                break;

            case PlanTool.Route:
                RouteClick(raw);
                break;

            case PlanTool.CalibrateUnderlay:
            case PlanTool.MoveUnderlay:
            case PlanTool.RotateUnderlay:
                await UnderlayClick(SnapToUnderlay(raw, 8 / _scale) ?? raw);
                break;

            case PlanTool.Rename:
                var space = _doc.SpaceAt(LevelId, raw);
                if (space is null) { Status?.Invoke(this, "Haz clic dentro de una habitación cerrada."); break; }
                if (AskSpaceName is not null && await AskSpaceName(raw) is { } named)
                    _doc.Edit(ed => ed.RenameSpaceAt(LevelId, raw, named.Name, named.Use));
                break;
        }
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        if (_panStart is { } ps)
        {
            _pan = new Point(_pan.X + pos.X - ps.X, _pan.Y + pos.Y - ps.Y);
            _panStart = pos;
        }
        var world = ToWorld(pos);
        if (_copyDrag is { } cd)
        {
            if (cd.CopyId is null && Math.Abs(pos.X - cd.ScreenFrom.X) + Math.Abs(pos.Y - cd.ScreenFrom.Y) < Simulador.Core.Editing.Duplicar.UmbralArrastre) return;
            var delta = Snap(world, null) - Snap(cd.From, null);
            if (cd.CopyId is null)
            {
                string? id = null;
                _doc.Edit(ed => id = ed.AddCopy(cd.Original, delta, LevelId));
                if (id is null) { _doc.Undo(); _copyDrag = null; return; }
                _copyDrag = cd with { CopyId = id };
                SelectedId = id;
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
            else _doc.EditLive(ed => ed.MoveCopy(cd.CopyId, cd.Original, delta));
            Status?.Invoke(this, "Copia: suelta donde quieras dejarla. El original se queda en su sitio.");
            InvalidateVisual();
            return;
        }
        _cursor = Tool is PlanTool.CalibrateUnderlay or PlanTool.MoveUnderlay or PlanTool.RotateUnderlay
            ? SnapToUnderlay(world, 8 / _scale) ?? world
            : Snap(world, _drawStart);
        Status?.Invoke(this, $"x = {_cursor.Value.X:0.00} m   y = {_cursor.Value.Y:0.00} m   ·   {ToolHelp()}");
        InvalidateVisual();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _pointerInside = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerInside = false;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_copyDrag is not null)
        {
            _copyDrag = null;
            e.Pointer.Capture(null);
        }
        if (_panStart is not null)
        {
            _panStart = null;
            Cursor = null;
            e.Pointer.Capture(null);
        }
    }

    private void StartPan(PointerPressedEventArgs e, Point at)
    {
        _panStart = at;
        Cursor = new Cursor(StandardCursorType.SizeAll);
        e.Pointer.Capture(this);
    }

    private string ToolHelp() => Tool switch
    {
        PlanTool.Select => "Clic para seleccionar; Supr para borrar; rueda para zoom; arrastrar en una zona vacía, con el botón central o con espacio para mover la vista.",
        PlanTool.Wall => "Clic en el inicio y en cada esquina; clic derecho para terminar.",
        PlanTool.Room => "Clic en dos esquinas opuestas para crear una habitación rectangular.",
        PlanTool.Door => "Clic sobre un muro para poner la puerta (el lado del clic decide hacia dónde abre).",
        PlanTool.Window => "Clic sobre un muro para poner la ventana.",
        PlanTool.Stair => "Clic en el arranque y otro clic hacia donde sube; los peldaños y el descanso (en L o U) se calculan solos.",
        PlanTool.Fixture => $"Clic para colocar: {FixtureType.Name}. {MountHelp(FixtureType)}",
        PlanTool.Route => _routeFrom is null ? "Clic en el elemento de origen (tablero, caja, contacto…)." : $"Clic en el elemento de destino. Tubería: {RouteBuilder.StyleName(RouteStyle).ToLowerInvariant()}.",
        PlanTool.Column => "Clic para poner una columna (se pega a las esquinas de los muros).",
        PlanTool.Beam => _drawStart is null ? "Clic en el inicio de la viga (se pega al centro de las columnas)." : "Clic en el final de la viga.",
        PlanTool.Link => _linkSwitch is null ? "Clic en un apagador." : "Clic en las luminarias que manda (otra vez para quitarla; Mayús = segunda tecla del doble). Clic derecho para terminar.",
        PlanTool.Rename => "Clic dentro de una habitación para ponerle nombre y uso.",
        PlanTool.CalibrateUnderlay => _drawStart is null ? "Escalar calco: clic en un extremo de una medida conocida (una cota, una puerta…)." : "Clic en el otro extremo; luego escribe cuánto mide en realidad.",
        PlanTool.MoveUnderlay => _drawStart is null ? "Mover calco: clic en un punto del calco." : "Clic donde debe quedar ese punto (por ejemplo, la esquina de un muro).",
        PlanTool.RotateUnderlay => _drawStart is null ? "Girar calco: clic en el punto fijo." : _secondPoint is null ? "Clic en un punto del calco que marque la dirección actual." : "Clic hacia donde debe apuntar.",
        _ => "",
    };

    private async Task UnderlayClick(Point2 p)
    {
        var u = ActiveUnderlay;
        if (u is null) { Status?.Invoke(this, "Este nivel no tiene calco. Importa un DXF o un plano escaneado."); return; }
        if (_drawStart is not { } first) { _drawStart = p; return; }
        switch (Tool)
        {
            case PlanTool.CalibrateUnderlay:
                _drawStart = null;
                double measured = first.DistanceTo(p);
                if (measured < 1e-6 || AskRealDistance is null) return;
                if (await AskRealDistance(measured) is { } real && real > 0)
                {
                    _doc.ReplaceUnderlay(u.Calibrate(first, p, real));
                    Status?.Invoke(this, $"Calco escalado ×{real / measured:0.####}.");
                }
                break;
            case PlanTool.MoveUnderlay:
                _drawStart = null;
                _doc.ReplaceUnderlay(u.MoveBy(first, p));
                break;
            case PlanTool.RotateUnderlay:
                if (_secondPoint is not { } from) { _secondPoint = p; return; }
                _doc.ReplaceUnderlay(u.RotateTo(first, from, p));
                _drawStart = null;
                _secondPoint = null;
                break;
        }
    }

    private void PlaceOpening(Point2 raw)
    {
        var near = _doc.NearestWall(LevelId, raw, 0.5);
        if (near is not { } n) { Status?.Invoke(this, "Haz clic más cerca de un muro."); return; }
        bool door = Tool == PlanTool.Door;
        double width = door ? DoorWidth : WindowWidth;
        if (n.Wall.Length < width + 0.1) { Status?.Invoke(this, "El muro es demasiado corto para ese hueco."); return; }
        double offset = Math.Clamp(Math.Round(n.Along / 0.05) * 0.05, width / 2 + 0.05, n.Wall.Length - width / 2 - 0.05);
        _doc.Edit(ed =>
        {
            var o = door ? ed.AddDoor(n.Wall, offset, width) : ed.AddWindow(n.Wall, offset, width);
            if (door) ed.Replace(o, o with { SwingLeft = n.Face == WallFace.A });
            SelectedId = o.Id;
        });
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PlaceFixture(Point2 raw)
    {
        var t = FixtureType;
        var (ghost, error) = FixturePlacer.Locate(_doc, t, LevelId, raw, grid: GridStep);
        if (ghost is null) { Status?.Invoke(this, error ?? "No se puede colocar aquí."); return; }
        _doc.Edit(ed =>
        {
            var f = ed.AddFixture(ghost with { Id = ed.NewId("F"), ComponentId = ed.NewComponentId(t.ComponentPrefix) });
            SelectedId = f.Id;
        });
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RouteClick(Point2 raw)
    {
        var hit = _doc.Fixtures.Where(f => f.LevelId == LevelId).MinBy(f => f.Position.Xy.DistanceTo(raw));
        if (hit is null || hit.Position.Xy.DistanceTo(raw) > Math.Max(0.4, hit.Width / 2 + 0.1))
        {
            Status?.Invoke(this, "Haz clic sobre un elemento (tomacorriente, punto de agua…).");
            return;
        }
        if (_routeFrom is null) { _routeFrom = hit.Id; return; }
        var from = _doc.Fixtures.First(f => f.Id == _routeFrom);
        _routeFrom = null;
        if (from.Id == hit.Id) return;
        bool elec = from.ModuleId == "electrico";
        string kind = elec ? Model.Electrical.ElectricalTables.RouteKind(ConduitType) : "tuberia";
        _doc.Edit(ed =>
        {
            var r = ed.AddRoute(new Route(ed.NewId("R"), from.ModuleId, kind, from.Id, hit.Id, RouteBuilder.Build(_doc, from, hit, RouteStyle)));
            if (elec) ed.Electrical.Set(new Model.Electrical.ConduitSpec(r.Id, ConduitType, ConduitDiameter));
            SelectedId = r.Id;
        });
        _routeFrom = hit.Id; // encadenar: el siguiente tramo sale de aquí
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private string? HitTest(Point2 p)
    {
        double tol = 6 / _scale;
        if (HitFixture(p) is { } fx) return fx;
        var col = _doc.Columns.FirstOrDefault(c => c.LevelId == LevelId && FixturePlacer.DistanceToColumn(c, p) < tol);
        if (col is not null) return col.Id;
        foreach (var w in _doc.Walls.Where(w => w.LevelId == LevelId))
        {
            if (Geo.DistanceToSegment(w.Start, w.End, p) > w.Thickness / 2 + tol) continue;
            double along = Geo.ProjectT(w.Start, w.End, p) * w.Length;
            var o = _doc.Openings.FirstOrDefault(o => o.HostWallId == w.Id && Math.Abs(along - o.Offset) <= o.Width / 2);
            return o?.Id ?? w.Id;
        }
        var level = _doc.GetLevel(LevelId);
        foreach (var r in _doc.Routes)
            foreach (var s in r.Segments)
                if (s.Start.Z >= level.Elevation - 1e-6 && s.Start.Z <= level.Elevation + level.Height + 1e-6
                    && Geo.DistanceToSegment(s.Start.Xy, s.End.Xy, p) < tol)
                    return r.Id;
        var beam = _doc.Beams.FirstOrDefault(b => b.LevelId == LevelId && Geo.DistanceToSegment(b.Start, b.End, p) < b.Width / 2 + tol);
        if (beam is not null) return beam.Id;
        var st = _doc.Stairs.FirstOrDefault(s => s.LevelId == LevelId && s.Parts.Any(part => Geo.Contains(part, p)));
        if (st is not null) return st.Id;
        return _doc.SpaceAt(LevelId, p)?.Id;
    }
}
