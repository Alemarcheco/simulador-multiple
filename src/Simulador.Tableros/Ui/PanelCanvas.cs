using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Simulador.Core.Editing;
using Simulador.Shared;
using Simulador.Tableros.Model;
using Simulador.Tableros.Rendering;

namespace Simulador.Tableros.Ui;

/// <summary>
/// Vista frontal editable del tablero: la placa de montaje (carriles, canaletas, aparatos y recorrido de los hilos)
/// o la puerta (mandos y pilotos, con la silueta de la placa detrás). Arrastrar mueve, con imán al carril y a los
/// aparatos vecinos; rueda = zoom; arrastrar con el botón izquierdo en una zona vacía, o con el central o
/// el derecho = desplazar la vista; flechas = mover 1 mm (Mayús, 10 mm); Ctrl + arrastrar = sacar una copia.
/// Varios a la vez: Ctrl o Mayús + clic añade o quita, Ctrl o Mayús + arrastrar en vacío (o el modo «selección por
/// área») dibuja un rectángulo, Ctrl+A selecciona todo; arrastrar uno del grupo mueve el grupo. Reglas en mm o cm y
/// rejilla con imán opcional.
/// </summary>
internal sealed class PanelCanvas : Control
{
    public enum Mode { Plate, Door, Faces }

    private readonly Mode _mode;
    private PanelDocument _doc = new();
    private IReadOnlyList<WireRoute> _routes = [];
    private HashSet<string> _problemTags = [];
    private double _scale = 1, _ox, _oy;
    private bool _userZoom;
    private Point? _panFrom;
    private Point? _rightPress;
    private (object Item, double Dx, double Dy, double X0, double Y0)? _drag;
    /// <summary>Posición inicial (mm) de cada elemento del grupo que se arrastra junto con el principal.</summary>
    private List<(object Item, double X, double Y)> _groupStart = [];
    private bool _moved;
    // Ctrl + arrastrar: al empezar a mover se deja el original en su sitio y se arrastra una copia.
    private Point? _copyFrom;
    // Ctrl + clic sin arrastrar: al soltar se añade o se quita de la selección.
    private object? _toggleOnRelease;
    /// <summary>Rectángulo de selección en curso (píxeles): desde dónde y hasta dónde, y si suma a lo ya elegido.</summary>
    private (Point From, Point To, bool Add)? _band;
    /// <summary>Elementos seleccionados (el último pulsado es <see cref="Selected"/>).</summary>
    private readonly List<object> _selection = [];
    private Point? _mouse;
    /// <summary>Punta de canaleta que se está arrastrando para cambiar su largo.</summary>
    private (Duct Duct, bool AtEnd)? _endDrag;

    /// <summary>Elemento principal de la selección (el que se ve en Propiedades).</summary>
    public object? Selected { get; private set; }
    /// <summary>Todo lo seleccionado, incluido <see cref="Selected"/>.</summary>
    public IReadOnlyList<object> SelectedItems => _selection;
    public bool IsSelected(object o) => _selection.Contains(o);

    // Reglas y rejilla (las comparten la placa y la puerta; las pone la vista).
    /// <summary>Dibuja reglas arriba y a la izquierda.</summary>
    public bool ShowRulers { get; set; } = true;
    /// <summary>Las reglas y las medidas se escriben en centímetros (si no, en milímetros).</summary>
    public bool UnitsCm { get; set; }
    /// <summary>Dibuja la rejilla.</summary>
    public bool ShowGrid { get; set; }
    /// <summary>Al mover, lo que se arrastra se ajusta a la rejilla.</summary>
    public bool SnapToGrid { get; set; } = true;
    /// <summary>Paso de la rejilla en mm.</summary>
    public double GridStep { get; set; } = 10;
    /// <summary>Con el botón izquierdo en vacío se dibuja un rectángulo de selección (sin Ctrl ni Mayús).</summary>
    public bool AreaSelectMode { get; set; }
    private bool GridActive => ShowGrid && SnapToGrid && GridStep > 0 && _mode != Mode.Faces;
    public bool ShowWires { get; set; } = true;
    /// <summary>Cara que se dibuja y edita: false = delantera, true = trasera (armario de doble frente).</summary>
    public bool Rear { get; set; }
    public event Action? SelectionChanged;
    /// <summary>El usuario ha movido algo (hay que rehacer el cableado).</summary>
    public event Action<string>? Modified;
    public event Action<string>? Hint;
    /// <summary>Clic derecho sobre un aparato, carril o canaleta (sin arrastrar): su menú.</summary>
    public event Action<object>? ItemMenuRequested;
    /// <summary>
    /// Se ha soltado algo del panel de la librería: dónde va (null = su sitio habitual) y la posición (mm, esquina
    /// superior izquierda; ya ajustada al carril en un aparato) o null para ponerlo al primer hueco o en un armario.
    /// </summary>
    public event Action<LibraryEntry, DeviceLocation?, (double X, double Y)?>? LibraryDropped;
    /// <summary>Se han soltado archivos del Explorador (rutas y posición en mm, esquina superior izquierda).</summary>
    public event Action<IReadOnlyList<string>, (double X, double Y)>? FilesDropped;
    /// <summary>Silueta del aparato que se está arrastrando desde la librería.</summary>
    private PanelDevice? _dropGhost;

    public PanelCanvas(Mode mode)
    {
        _mode = mode;
        Focusable = true;
        ClipToBounds = true;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnLibraryDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => { _dropGhost = null; InvalidateVisual(); });
        AddHandler(DragDrop.DropEvent, OnLibraryDrop);
    }

    // ------------------------------------------------------------------ soltar desde la librería

    private static LibraryEntry? DraggedEntry(DragEventArgs e) => e.Data.Get(LibraryPanel.DragFormat) as LibraryEntry;

    /// <summary>Dónde quedaría el aparato: centrado en el ratón y con el mismo imán que al moverlo.</summary>
    private PanelDevice? DropGhostAt(LibraryEntry entry, Point p)
    {
        if (!entry.IsDevice || _mode == Mode.Faces) return null;
        // Un prensaestopas o un ventilador no va en la placa: se pone en su cara habitual.
        if (_mode == Mode.Plate && IsAccessory(entry)) return null;
        var (w, h, depth) = entry.Size;
        var g = new PanelDevice
        {
            Width = w, Height = h, Depth = depth, Rear = Rear,
            OnRail = entry.Generic?.OnRail ?? entry.Item!.OnRail,
            Location = _mode == Mode.Door ? DeviceLocation.Door : DeviceLocation.Plate,
        };
        var (x, y) = ToMm(p);
        (g.X, g.Y) = Snap(g, x - w / 2, y - h / 2);
        return g;
    }

    private static bool IsAccessory(LibraryEntry e) => (e.Generic?.Kind ?? e.Item?.Kind) is { } k && DeviceLibrary.IsEnclosureAccessory(k);

    /// <summary>Dónde va lo soltado en <paramref name="p"/>: la cara y la posición, o null si va a su sitio habitual.</summary>
    private (DeviceLocation? Location, (double X, double Y)? At) DropTarget(LibraryEntry entry, Point p)
    {
        var (x, y) = ToMm(p);
        if (entry.Duct is { } m)
            return _mode == Mode.Plate ? (DeviceLocation.Plate, (x - 20, y - m.Width / 2)) : (DeviceLocation.Plate, null);
        if (!entry.IsDevice) return (null, null);
        if (_mode == Mode.Faces)
        {
            if (!IsAccessory(entry) || FaceAt(x, y) is not { } face) return (null, null);
            var (ox, oy) = FaceOrigin(face);
            var (w, h, _) = entry.Size;
            var (fw, fh) = face.FaceSize(_doc.Enclosure);
            return (face, (Math.Round(Math.Clamp(x - ox - w / 2, 0, Math.Max(0, fw - w)), 1), Math.Round(Math.Clamp(y - oy - h / 2, 0, Math.Max(0, fh - h)), 1)));
        }
        if (_mode == Mode.Plate && IsAccessory(entry)) return (null, null);
        var g = DropGhostAt(entry, p);
        return (_mode == Mode.Door ? DeviceLocation.Door : DeviceLocation.Plate, g is null ? null : (g.X, g.Y));
    }

    private void OnLibraryDragOver(object? sender, DragEventArgs e)
    {
        if (e.Data.Contains(DataFormats.Files))
        {
            e.DragEffects = DragDropEffects.Copy;
            Hint?.Invoke($"Suelta para importar el modelo y ponerlo {(_mode == Mode.Door ? "en la puerta" : "en la placa")}.");
            return;
        }
        if (DraggedEntry(e) is not { } entry) { e.DragEffects = DragDropEffects.None; return; }
        e.DragEffects = DragDropEffects.Copy;
        _dropGhost = DropGhostAt(entry, e.GetPosition(this));
        var (loc, at) = DropTarget(entry, e.GetPosition(this));
        Hint?.Invoke(entry.Duct is not null
            ? _mode == Mode.Plate ? $"Suelta para poner la canaleta {entry.Title} aquí; llega hasta el borde de la placa y luego la recortas." : $"Suelta para poner la canaleta {entry.Title} en la placa."
            : !entry.IsDevice ? $"Suelta para usar el armario {entry.Title}."
            : loc is { } l && at is not null ? $"Suelta para poner «{entry.Title}» en {(l == DeviceLocation.Plate ? "la placa" : l.Name().ToLowerInvariant())}."
            : $"Suelta para poner «{entry.Title}» en su sitio habitual.");
        InvalidateVisual();
    }

    private void OnLibraryDrop(object? sender, DragEventArgs e)
    {
        _dropGhost = null;
        InvalidateVisual();
        if (e.Data.GetFiles() is { } files && files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() is { Count: > 0 } paths)
        {
            e.Handled = true;
            FilesDropped?.Invoke(paths, ToMm(e.GetPosition(this)));
            return;
        }
        if (DraggedEntry(e) is not { } entry) return;
        var (location, at) = DropTarget(entry, e.GetPosition(this));
        LibraryDropped?.Invoke(entry, location, at);
        e.Handled = true;
    }

    public void Load(PanelDocument doc, IReadOnlyList<WireRoute> routes, IEnumerable<string> problemTags)
    {
        if (!ReferenceEquals(doc, _doc)) { _userZoom = false; Selected = null; _selection.Clear(); }
        _doc = doc;
        _routes = routes;
        _problemTags = problemTags.ToHashSet(StringComparer.OrdinalIgnoreCase);
        _selection.RemoveAll(o => !Exists(o));
        if (Selected is not null && !Exists(Selected)) Selected = _selection.LastOrDefault();
        InvalidateVisual();
    }

    private bool Exists(object o) => o switch
    {
        PanelDevice d => _doc.Devices.Contains(d),
        DinRail r => _doc.Rails.Contains(r),
        Duct k => _doc.Ducts.Contains(k),
        _ => false,
    };

    /// <summary>Selecciona solo <paramref name="item"/> (o nada).</summary>
    public void Select(object? item, bool notify = true)
    {
        Selected = item;
        _selection.Clear();
        if (item is not null) _selection.Add(item);
        if (notify) SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Selecciona varios a la vez; el último queda como principal.</summary>
    public void SelectMany(IEnumerable<object> items, bool notify = true)
    {
        _selection.Clear();
        foreach (var o in items) if (!_selection.Contains(o)) _selection.Add(o);
        Selected = _selection.LastOrDefault();
        if (notify) SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Añade o quita un elemento de la selección (Ctrl o Mayús + clic).</summary>
    private void Toggle(object item)
    {
        if (!_selection.Remove(item)) _selection.Add(item);
        Selected = _selection.Contains(item) ? item : _selection.LastOrDefault();
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Todo lo que se ve en esta vista y cara (Ctrl+A).</summary>
    public void SelectAll() => SelectMany(AllItems());

    private IEnumerable<object> AllItems()
    {
        if (_mode == Mode.Faces) return _doc.OnWalls;
        if (_mode == Mode.Door) return _doc.DoorOf(Rear);
        return _doc.RailsOf(Rear).Cast<object>().Concat(_doc.DuctsOf(Rear)).Concat(_doc.PlateOf(Rear));
    }

    public void Fit() { _userZoom = false; InvalidateVisual(); }

    // ------------------------------------------------------------------ coordenadas

    /// <summary>Origen de la placa dentro de la envolvente (la puerta usa el de la envolvente).</summary>
    private double OffX => _mode == Mode.Plate ? _doc.Enclosure.PlateLeft : 0;
    // Desarrollo de la caja (modo Faces): separación entre caras y origen de cada una, en mm.
    private const double FaceGap = 40;

    /// <summary>Esquina superior izquierda de cada cara en el desarrollo: lateral izq. | frente | lateral der., techo arriba y suelo abajo.</summary>
    private (double X, double Y) FaceOrigin(DeviceLocation face)
    {
        var e = _doc.Enclosure;
        double D = e.Depth, W = e.Width, H = e.Height;
        return face switch
        {
            DeviceLocation.Roof => (D + FaceGap, 0),
            DeviceLocation.Floor => (D + FaceGap, D + FaceGap + H + FaceGap),
            DeviceLocation.LeftSide => (0, D + FaceGap),
            DeviceLocation.RightSide => (D + FaceGap + W + FaceGap, D + FaceGap),
            _ => (D + FaceGap, D + FaceGap),
        };
    }

    private static readonly DeviceLocation[] WallFaces = [DeviceLocation.Roof, DeviceLocation.Floor, DeviceLocation.LeftSide, DeviceLocation.RightSide];

    /// <summary>Cara del desarrollo que contiene el punto (mm del desarrollo), o null.</summary>
    private DeviceLocation? FaceAt(double x, double y)
    {
        foreach (var f in WallFaces)
        {
            var (ox, oy) = FaceOrigin(f);
            var (w, h) = f.FaceSize(_doc.Enclosure);
            if (x >= ox && x <= ox + w && y >= oy && y <= oy + h) return f;
        }
        return null;
    }
    private double OffY => _mode == Mode.Plate ? _doc.Enclosure.PlateTop : 0;

    private Point ToPx(double xmm, double ymm) => new(_ox + (xmm + OffX) * _scale, _oy + (ymm + OffY) * _scale);
    private (double X, double Y) ToMm(Point p) => ((p.X - _ox) / _scale - OffX, (p.Y - _oy) / _scale - OffY);
    private Rect R(double x, double y, double w, double h) => new(ToPx(x, y), new Size(Math.Max(0, w * _scale), Math.Max(0, h * _scale)));

    private void AutoFit()
    {
        if (_userZoom || Bounds.Width < 10) return;
        var e = _doc.Enclosure;
        if (_mode == Mode.Faces)
        {
            double fw = 2 * e.Depth + e.Width + 2 * FaceGap + 40, fh = 2 * e.Depth + e.Height + 2 * FaceGap + 40;
            _scale = Math.Min(Bounds.Width / fw, Bounds.Height / fh);
            _ox = (Bounds.Width - (fw - 40) * _scale) / 2;
            _oy = (Bounds.Height - (fh - 40) * _scale) / 2;
            return;
        }
        // En la placa se deja sitio a la derecha para los aparatos aún sin colocar.
        var extraRight = _mode == Mode.Plate && _doc.PlateOf(Rear).Any(d => d.X > e.PlateWidth) ? _doc.PlateOf(Rear).Max(d => d.X + d.Width) - e.PlateWidth + 20 : 0;
        double w = e.Width + extraRight + 60, h = e.Height + 60;
        _scale = Math.Min(Bounds.Width / w, Bounds.Height / h);
        _ox = (Bounds.Width - (e.Width + extraRight) * _scale) / 2;
        _oy = (Bounds.Height - e.Height * _scale) / 2;
    }

    // ------------------------------------------------------------------ dibujo

    private static readonly IBrush Paper = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xF4));
    private static readonly IBrush EnclosureFill = new SolidColorBrush(Color.FromRgb(0xD5, 0xD8, 0xD4));
    private static readonly IBrush PlateFill = new SolidColorBrush(Color.FromRgb(0xEA, 0xDF, 0xBA));
    private static readonly IBrush RailFill = new SolidColorBrush(Color.FromRgb(0xC3, 0xC9, 0xCF));
    private static readonly IBrush DuctFill = new SolidColorBrush(Color.FromRgb(0xA9, 0xAF, 0xB5));
    private static readonly IPen Thin = new Pen(new SolidColorBrush(Color.FromRgb(0x5A, 0x60, 0x66)), 1);
    private static readonly IPen DuctSlot = new Pen(new SolidColorBrush(Color.FromRgb(0x8A, 0x90, 0x96)), 1);
    private static readonly IPen SelectPen = new Pen(new SolidColorBrush(Color.FromRgb(0x1F, 0x6F, 0xEB)), 3);
    private static readonly IPen ErrorPen = new Pen(Brushes.Red, 2, new DashStyle([3, 2], 0));
    private static readonly IBrush Ghost = new SolidColorBrush(Color.FromArgb(40, 30, 40, 60));

    /// <summary>Lo dibujado en esta pasada, para poner encima el candado de lo bloqueado.</summary>
    private readonly List<(Rect Rect, ILockable Item)> _badges = [];

    public override void Render(DrawingContext ctx)
    {
        _badges.Clear();
        RenderAll(ctx);
        foreach (var (rect, item) in _badges)
            if (item.IsLocked()) LockUi.DrawBadge(ctx, rect.TopRight, item, Math.Clamp(Math.Min(rect.Width, rect.Height) * 0.45, 9, 14));
    }

    private void RenderAll(DrawingContext ctx)
    {
        AutoFit();
        ctx.FillRectangle(Paper, new Rect(Bounds.Size));
        var e = _doc.Enclosure;
        if (_mode == Mode.Faces)
        {
            RenderFaces(ctx);
            RenderOverlay(ctx);
            return;
        }
        // Envolvente (vista frontal sin puerta, o la puerta).
        var outer = new Rect(new Point(_ox, _oy), new Size(e.Width * _scale, e.Height * _scale));
        ctx.DrawRectangle(EnclosureFill, new Pen(Brushes.DimGray, 2), outer, 4, 4);
        if (_mode == Mode.Plate) RenderPlate(ctx);
        else RenderDoor(ctx);
        if (_dropGhost is { } g)
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(60, 0x1F, 0x6F, 0xEB)), new Pen(new SolidColorBrush(Color.FromRgb(0x1F, 0x6F, 0xEB)), 2, new DashStyle([4, 3], 0)),
                R(g.X, g.Y, g.Width, g.Height));
        DrawText(ctx, (e.Reference is null ? "" : $"{e.Brand} {e.Reference} · ") + $"{e.Width:0} × {e.Height:0} × {e.Depth:0} mm (an × al × f) · placa {e.PlateWidth:0} × {e.PlateHeight:0}", outer.BottomLeft + new Point(0, 4), 11, Brushes.DimGray);
        RenderOverlay(ctx);
    }

    private void RenderPlate(DrawingContext ctx)
    {
        var e = _doc.Enclosure;
        ctx.DrawRectangle(PlateFill, Thin, R(0, 0, e.PlateWidth, e.PlateHeight));
        RenderGrid(ctx);

        foreach (var r in _doc.RailsOf(Rear))
        {
            var rect = R(r.X, r.Y, r.Length, DinRail.RailHeight);
            ctx.DrawRectangle(RailFill, IsSelected(r) ? SelectPen : Thin, rect);
            _badges.Add((rect, r));
            // Agujeros alargados del carril perforado.
            if (_scale > 0.6)
                for (var x = r.X + 10; x < r.X + r.Length - 15; x += 25)
                    ctx.FillRectangle(Brushes.DimGray, R(x, r.Y + 15, 12, 5));
        }
        foreach (var k in _doc.DuctsOf(Rear))
        {
            DrawDuct(ctx, k);
            _badges.Add((R(k.X, k.Y, k.W, k.H), k));
        }

        foreach (var d in _doc.PlateOf(Rear)) DrawDevice(ctx, d);

        if (ShowWires)
            foreach (var r in _routes)
            {
                var pts = DuctRouter.WithReserve(_doc, r.PointsOn(Rear), Rear);
                if (pts.Count < 2) continue;
                var c = PanelScene.WireColor(r.Wire.Color);
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(200, (byte)(c >> 16), (byte)(c >> 8), (byte)c)), Math.Clamp(r.Wire.Section * 0.6 * _scale, 1, 3));
                var sel = _selection.Any(o => o is PanelDevice sd && (r.Wire.From.Tag == sd.Tag || r.Wire.To.Tag == sd.Tag));
                if (sel) pen = new Pen(pen.Brush, pen.Thickness + 1.5);
                for (var i = 0; i + 1 < pts.Count; i++)
                    ctx.DrawLine(pen, ToPx(pts[i].X, pts[i].Y), ToPx(pts[i + 1].X, pts[i + 1].Y));
            }
        // Tiradores de la canaleta elegida, por encima de todo para poder cogerlos.
        if (Selected is Duct selDuct && !selDuct.LockSize && _doc.Ducts.Contains(selDuct) && selDuct.Rear == Rear) DrawDuctHandles(ctx, selDuct);
    }

    private void RenderDoor(DrawingContext ctx)
    {
        var e = _doc.Enclosure;
        RenderGrid(ctx);
        // Silueta de lo que hay detrás en la placa, para no chocar con los mandos.
        foreach (var d in _doc.PlateOf(Rear))
            ctx.FillRectangle(Ghost, R(d.X + e.PlateLeft, d.Y + e.PlateTop, d.Width, d.Height));
        if (e.Doors > 1)
        {
            // Dos hojas: junta en el centro, manetas a los lados de la junta y bisagras a los dos lados.
            ctx.DrawLine(new Pen(Brushes.DimGray, 2), ToPx(e.Width / 2, 0), ToPx(e.Width / 2, e.Height));
            ctx.FillRectangle(Brushes.DimGray, R(e.Width / 2 - 40, e.Height / 2 - 60, 18, 120), 4);
            for (var y = 0.15; y < 1; y += 0.7)
            {
                ctx.FillRectangle(Brushes.Gray, R(-6, e.Height * y, 8, 50));
                ctx.FillRectangle(Brushes.Gray, R(e.Width - 2, e.Height * y, 8, 50));
            }
        }
        else
        {
            // Maneta.
            ctx.FillRectangle(Brushes.DimGray, R(e.Width - 45, e.Height / 2 - 60, 18, 120), 4);
            // Bisagras a la izquierda.
            for (var y = 0.15; y < 1; y += 0.7) ctx.FillRectangle(Brushes.Gray, R(-6, e.Height * y, 8, 50));
        }
        foreach (var d in _doc.DoorOf(Rear)) DrawDevice(ctx, d);
    }

    private static readonly IPen Dashed = new Pen(Brushes.DimGray, 1.5, new DashStyle([4, 3], 0));

    // ------------------------------------------------------------------ rejilla, reglas y rectángulo de selección

    private static readonly IPen GridMinor = new Pen(new SolidColorBrush(Color.FromArgb(75, 0x1F, 0x4F, 0x8F)), 1);
    private static readonly IPen GridMajor = new Pen(new SolidColorBrush(Color.FromArgb(150, 0x1F, 0x4F, 0x8F)), 1);
    private static readonly IBrush RulerFill = new SolidColorBrush(Color.FromRgb(0xF8, 0xF9, 0xFA));
    private static readonly IPen RulerPen = new Pen(new SolidColorBrush(Color.FromRgb(0x6A, 0x70, 0x76)), 1);
    private static readonly IPen CursorPen = new Pen(new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)), 1);
    private static readonly IBrush BandFill = new SolidColorBrush(Color.FromArgb(40, 0x1F, 0x6F, 0xEB));
    private static readonly IBrush BandCrossFill = new SolidColorBrush(Color.FromArgb(40, 0x2E, 0x9E, 0x4D));
    private const double RulerTop = 20, RulerLeft = 34;

    /// <summary>Zona de la rejilla en mm de esta vista: toda la envolvente (en la placa, medida desde la esquina de la placa).</summary>
    private (double X0, double Y0, double X1, double Y1) GridArea()
    {
        var e = _doc.Enclosure;
        return (-OffX, -OffY, e.Width - OffX, e.Height - OffY);
    }

    /// <summary>Rejilla con el paso elegido y una línea más marcada cada 10 pasos (si con el zoom quedan muy juntas, solo esas).</summary>
    private void RenderGrid(DrawingContext ctx)
    {
        if (!ShowGrid || GridStep <= 0) return;
        var (x0, y0, x1, y1) = GridArea();
        var px = GridStep * _scale;
        var major = GridStep * 10;
        var minorOk = px >= 4;
        if (!minorOk && major * _scale < 4) return;
        using var clip = ctx.PushClip(R(x0, y0, x1 - x0, y1 - y0));
        var step = minorOk ? GridStep : major;
        for (var x = Math.Ceiling(x0 / step) * step; x <= x1 + 1e-6; x += step)
            ctx.DrawLine(IsMultiple(x, major) ? GridMajor : GridMinor, ToPx(x, y0), ToPx(x, y1));
        for (var y = Math.Ceiling(y0 / step) * step; y <= y1 + 1e-6; y += step)
            ctx.DrawLine(IsMultiple(y, major) ? GridMajor : GridMinor, ToPx(x0, y), ToPx(x1, y));
    }

    private static bool IsMultiple(double v, double step) => Math.Abs(v / step - Math.Round(v / step)) < 1e-6;

    /// <summary>Lo que va encima de todo: rectángulo de selección, medidas de lo que se arrastra y reglas.</summary>
    private void RenderOverlay(DrawingContext ctx)
    {
        if (_band is { } b)
        {
            var crossing = b.To.X < b.From.X;
            var rect = new Rect(b.From, b.To).Normalize();
            ctx.DrawRectangle(crossing ? BandCrossFill : BandFill,
                new Pen(new SolidColorBrush(crossing ? Color.FromRgb(0x2E, 0x9E, 0x4D) : Color.FromRgb(0x1F, 0x6F, 0xEB)), 1, crossing ? new DashStyle([4, 3], 0) : null), rect);
        }
        // Mientras se arrastra: posición y tamaño de lo que se mueve (o de todo el grupo), en mm y cm.
        if (_drag is { } drag && _moved && _mode != Mode.Faces)
        {
            var items = _selection.Contains(drag.Item) ? _selection : [drag.Item];
            var (bx, by, bw, bh) = BoundsOf(items);
            var label = $"X {Measure(bx)} · Y {Measure(by)} · {Measure(bw)} × {Measure(bh)}" + (items.Count > 1 ? $" · {items.Count} elementos" : "");
            var at = ToPx(bx, by + bh) + new Point(0, 6);
            var ft = Text(label, 11, Brushes.White, true);
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(220, 0x1F, 0x2A, 0x36)), null, new Rect(at, new Size(ft.Width + 10, ft.Height + 4)), 3, 3);
            ctx.DrawText(ft, at + new Point(5, 2));
        }
        if (ShowRulers && _mode != Mode.Faces) RenderRulers(ctx);
    }

    /// <summary>Medida escrita en las dos unidades: «235 mm (23,5 cm)».</summary>
    private static string Measure(double mm)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        return $"{mm.ToString("0.#", es)} mm ({(mm / 10).ToString("0.##", es)} cm)";
    }

    /// <summary>Reglas arriba y a la izquierda, con el cero en la esquina de la placa (o de la puerta).</summary>
    private void RenderRulers(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        ctx.FillRectangle(RulerFill, new Rect(0, 0, w, RulerTop));
        ctx.FillRectangle(RulerFill, new Rect(0, 0, RulerLeft, h));
        ctx.DrawLine(RulerPen, new Point(0, RulerTop), new Point(w, RulerTop));
        ctx.DrawLine(RulerPen, new Point(RulerLeft, 0), new Point(RulerLeft, h));
        // Paso de las rayitas: el menor que quede a 5 px o más; números donde quepan (unos 60 px).
        double[] steps = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000];
        var tick = steps.FirstOrDefault(s => s * _scale >= 5, 2000);
        var labelStep = steps.FirstOrDefault(s => s * _scale >= (UnitsCm ? 46 : 52) && s % tick == 0 && (!UnitsCm || s >= 10), 2000);
        var mid = steps.FirstOrDefault(s => s > tick && labelStep % s == 0 && s < labelStep, labelStep);
        var es = CultureInfo.GetCultureInfo("es-ES");
        string Label(double mm) => UnitsCm ? (mm / 10).ToString("0.#", es) : mm.ToString("0", es);

        var (mx0, _) = ToMm(new Point(RulerLeft, 0));
        var (mx1, _) = ToMm(new Point(w, 0));
        using (ctx.PushClip(new Rect(RulerLeft, 0, Math.Max(0, w - RulerLeft), RulerTop)))
            for (var x = Math.Floor(mx0 / tick) * tick; x <= mx1; x += tick)
            {
                var px = ToPx(x, 0).X;
                var len = IsMultiple(x, labelStep) ? RulerTop : IsMultiple(x, mid) ? 9 : 5;
                ctx.DrawLine(RulerPen, new Point(px, RulerTop - len), new Point(px, RulerTop));
                if (IsMultiple(x, labelStep)) DrawText(ctx, Label(x), new Point(px + 2, 1), 10, Brushes.DimGray);
            }
        var (_, my0) = ToMm(new Point(0, RulerTop));
        var (_, my1) = ToMm(new Point(0, h));
        using (ctx.PushClip(new Rect(0, RulerTop, RulerLeft, Math.Max(0, h - RulerTop))))
            for (var y = Math.Floor(my0 / tick) * tick; y <= my1; y += tick)
            {
                var py = ToPx(0, y).Y;
                var len = IsMultiple(y, labelStep) ? RulerLeft : IsMultiple(y, mid) ? 9 : 5;
                ctx.DrawLine(RulerPen, new Point(RulerLeft - len, py), new Point(RulerLeft, py));
                if (IsMultiple(y, labelStep)) DrawText(ctx, Label(y), new Point(2, py + 1), 10, Brushes.DimGray);
            }
        // Dónde está el ratón, en las dos reglas y escrito abajo a la derecha.
        if (_mouse is { } m && m.X > RulerLeft && m.Y > RulerTop)
        {
            ctx.DrawLine(CursorPen, new Point(m.X, 0), new Point(m.X, RulerTop));
            ctx.DrawLine(CursorPen, new Point(0, m.Y), new Point(RulerLeft, m.Y));
            var (x, y) = ToMm(m);
            var ft = Text($"X {Measure(Math.Round(x))} · Y {Measure(Math.Round(y))}", 11, Brushes.DimGray, false);
            var at = new Point(w - ft.Width - 8, h - ft.Height - 6);
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(220, 0xF8, 0xF9, 0xFA)), null, new Rect(at - new Point(4, 2), new Size(ft.Width + 8, ft.Height + 4)), 3, 3);
            ctx.DrawText(ft, at);
        }
        ctx.FillRectangle(RulerFill, new Rect(0, 0, RulerLeft, RulerTop));
        DrawText(ctx, UnitsCm ? "cm" : "mm", new Point(6, 3), 10, Brushes.Black, bold: true);
    }

    private static FormattedText Text(string text, double size, IBrush brush, bool bold) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), size, brush);

    /// <summary>Rectángulo de un elemento en mm de esta vista (en el desarrollo, sumando el origen de su cara).</summary>
    private (double X, double Y, double W, double H) BoundsOf(object o)
    {
        switch (o)
        {
            case PanelDevice d when _mode == Mode.Faces:
                var (fx, fy) = FaceOrigin(d.Location);
                return (d.X + fx, d.Y + fy, d.Width, d.Height);
            case PanelDevice d: return (d.X, d.Y, d.Width, d.Height);
            case DinRail r: return (r.X, r.Y, r.Length, DinRail.RailHeight);
            case Duct k: return (k.X, k.Y, k.W, k.H);
            default: return (0, 0, 0, 0);
        }
    }

    private (double X, double Y, double W, double H) BoundsOf(IReadOnlyList<object> items)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var o in items)
        {
            var (x, y, w, h) = BoundsOf(o);
            x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x + w); y1 = Math.Max(y1, y + h);
        }
        return items.Count == 0 ? (0, 0, 0, 0) : (x0, y0, x1 - x0, y1 - y0);
    }

    /// <summary>
    /// Lo que cae en el rectángulo (mm): arrastrando hacia la derecha, solo lo que queda dentro entero; hacia la
    /// izquierda, también lo que toca (como en los programas de CAD).
    /// </summary>
    private IEnumerable<object> ItemsIn(double x0, double y0, double x1, double y1, bool crossing)
    {
        foreach (var o in AllItems())
        {
            var (x, y, w, h) = BoundsOf(o);
            var inside = x >= x0 && y >= y0 && x + w <= x1 && y + h <= y1;
            var touches = x <= x1 && x + w >= x0 && y <= y1 && y + h >= y0;
            if (crossing ? touches : inside) yield return o;
        }
    }

    /// <summary>Desarrollo de la caja: techo arriba, suelo abajo, laterales a los lados y el frente (puerta) en medio, de referencia.</summary>
    private void RenderFaces(DrawingContext ctx)
    {
        var e = _doc.Enclosure;
        // Frente de referencia: la puerta con lo que lleva, en tenue.
        var (fx, fy) = FaceOrigin(DeviceLocation.Door);
        ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(70, 0xD5, 0xD8, 0xD4)), Dashed, R(fx, fy, e.Width, e.Height), 4, 4);
        foreach (var d in _doc.DoorOf(false))
            ctx.DrawRectangle(Ghost, null, R(fx + d.X, fy + d.Y, d.Width, d.Height), 2, 2);
        DrawText(ctx, "Frente: lo de la puerta se coloca en la pestaña Puerta", ToPx(fx + 10, fy + e.Height / 2), 11, Brushes.DimGray);
        foreach (var f in WallFaces)
        {
            var (ox, oy) = FaceOrigin(f);
            var (w, h) = f.FaceSize(e);
            ctx.DrawRectangle(EnclosureFill, new Pen(Brushes.DimGray, 2), R(ox, oy, w, h), 3, 3);
            var hint = f switch
            {
                DeviceLocation.Roof => "Techo (visto desde arriba; abajo el frente)",
                DeviceLocation.Floor => "Suelo (visto desde abajo; arriba el frente)",
                DeviceLocation.LeftSide => "Lateral izq. (frente a la derecha)",
                _ => "Lateral der. (frente a la izquierda)",
            };
            // El nombre de la cara va fuera, en el hueco entre caras (el del techo debajo de él).
            var at = f == DeviceLocation.Roof ? ToPx(ox, oy + h) + new Point(2, 2) : ToPx(ox, oy) + new Point(2, -15);
            DrawText(ctx, hint, at, 10, Brushes.DimGray);
            foreach (var d in _doc.OnWall(f)) DrawAccessory(ctx, d, R(ox + d.X, oy + d.Y, d.Width, d.Height));
        }
        DrawText(ctx, $"Desarrollo de la caja {e.Width:0} × {e.Height:0} × {e.Depth:0} mm · arrastra los prensaestopas, ventiladores y rejillas de una cara a otra",
            ToPx(0, 2 * e.Depth + e.Height + 2 * FaceGap) + new Point(0, 6), 11, Brushes.DimGray);
    }

    /// <summary>Accesorio de la envolvente visto de frente: ventilador o filtro (marco y lamas), rejilla o prensaestopas.</summary>
    private void DrawAccessory(DrawingContext ctx, PanelDevice d, Rect rect)
    {
        var model = DeviceLibrary.Get(d.Kind);
        if (d.Kind == "prensaestopas")
        {
            var c = rect.Center;
            var r = Math.Min(rect.Width, rect.Height) / 2;
            var metal = d.Description.Contains("metál", StringComparison.OrdinalIgnoreCase) || d.Description.Contains("latón", StringComparison.OrdinalIgnoreCase);
            var body = Brush(metal ? AccessoryMeshes.Nickel : model.Body);
            var hex = new StreamGeometry();
            using (var g = hex.Open())
            {
                for (var i = 0; i < 6; i++)
                {
                    var a = Math.PI / 6 + i * Math.PI / 3;
                    var p = new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
                    if (i == 0) g.BeginFigure(p, true); else g.LineTo(p);
                }
                g.EndFigure(true);
            }
            ctx.DrawGeometry(body, Thin, hex);
            ctx.DrawEllipse(Brush(AccessoryMeshes.Shade(metal ? AccessoryMeshes.Nickel : model.Body, 0.85)), Thin, c, r * 0.7, r * 0.7);
            ctx.DrawEllipse(Brush(0xFF1E2124), null, c, r * 0.32, r * 0.32);
            if (_scale > 0.9) DrawText(ctx, d.Tag, new Point(c.X, rect.Bottom + 1), 9, Brushes.Black, center: true);
        }
        else
        {
            ctx.DrawRectangle(Brush(model.Body), Thin, rect, 2, 2);
            var inner = rect.Deflate(Math.Min(rect.Width, rect.Height) * 0.1);
            ctx.FillRectangle(Brush(d.Kind == "rejilla" ? 0xFF2B2F33 : 0xFFE9E6DA), inner);
            var n = Math.Max(3, (int)(inner.Height / 6));
            for (var i = 0; i < n; i++)
            {
                var y = inner.Top + (i + 0.5) * inner.Height / n;
                ctx.DrawLine(new Pen(Brush(0xFF8A8F94), Math.Max(1, inner.Height / n * 0.45)), new Point(inner.Left, y), new Point(inner.Right, y));
            }
            var label = d.Kind == "ventilador" ? $"{d.Tag} ↑{d.AirFlow:0} m³/h" : d.Tag;
            DrawText(ctx, label, new Point(rect.Center.X, rect.Bottom + 2), 10, Brushes.Black, center: true, bold: true);
        }
        if (_problemTags.Contains(d.Tag)) ctx.DrawRectangle(null, ErrorPen, rect.Inflate(3));
        if (IsSelected(d)) ctx.DrawRectangle(null, SelectPen, rect.Inflate(2));
        _badges.Add((rect, d));
    }

    private void DrawDevice(DrawingContext ctx, PanelDevice d)
    {
        if (DeviceLibrary.IsEnclosureAccessory(d.Kind))
        {
            DrawAccessory(ctx, d, R(d.X, d.Y, d.Width, d.Height));
            return;
        }
        var model = DeviceLibrary.Get(d.Kind);
        var rect = R(d.X, d.Y, d.Width, d.Height);
        var body = Brush(model.Body);
        var front = Brush(model.Front);
        var dark = IsDark(model.Body);
        if (d.Location == DeviceLocation.Door)
        {
            // Mandos redondos: anillo y botón.
            var c = rect.Center;
            var r = Math.Min(rect.Width, rect.Height) / 2;
            if (d.Kind == "controlador")
            {
                // Equipo de panel (Woodward 505, ProTech…): marco, pantalla arriba y teclado abajo.
                ctx.DrawRectangle(body, Thin, rect, 4, 4);
                var screen = new Rect(rect.X + rect.Width * 0.1, rect.Y + rect.Height * 0.1, rect.Width * 0.8, rect.Height * 0.38);
                ctx.DrawRectangle(Brush(0xFF9DB7A6), Thin, screen, 2, 2);
                for (var i = 0; i < 3; i++)
                for (var j = 0; j < 4; j++)
                    ctx.DrawRectangle(front, null, new Rect(rect.X + rect.Width * (0.14 + j * 0.19), rect.Y + rect.Height * (0.56 + i * 0.12), rect.Width * 0.14, rect.Height * 0.08), 1, 1);
            }
            else if (d.Kind == "instrumento")
            {
                ctx.DrawRectangle(body, Thin, rect, 3, 3);
                ctx.DrawRectangle(front, null, rect.Deflate(r * 0.15));
                ctx.DrawLine(new Pen(Brushes.Black, 1.5), new Point(c.X, c.Y + r * 0.5), new Point(c.X + r * 0.45, c.Y - r * 0.35));
            }
            else
            {
                IBrush button = d.Kind switch
                {
                    "piloto" => Brush(PanelScene.PilotColor(d.Description)),
                    "pulsador" => Brush(d.Description.Contains("rojo") ? 0xFFD32F2F : 0xFF2E9E4D),
                    "seta" => Brush(0xFFD32F2F),
                    _ => Brush(0xFF2B2F33),
                };
                if (d.Kind == "seta") ctx.DrawRectangle(Brush(0xFFE8C21F), Thin, rect.Inflate(r * 0.3), 4, 4);
                ctx.DrawEllipse(Brush(0xFF2B2F33), Thin, c, r, r);
                ctx.DrawEllipse(button, null, c, r * 0.75, r * 0.75);
                if (d.Kind == "selector") ctx.FillRectangle(Brushes.Black, new Rect(c.X - r * 0.15, c.Y - r * 0.6, r * 0.3, r * 1.2));
            }
            DrawText(ctx, d.Tag, new Point(rect.Center.X, rect.Bottom + 3), 11, Brushes.Black, center: true, bold: true);
        }
        else
        {
            ctx.DrawRectangle(body, Thin, rect, 2, 2);
            if (d.Kind == "regleta")
            {
                var n = d.Terminals.Count / 2;
                for (var i = 0; i < n; i++)
                {
                    var label = d.Terminals[2 * i].Label;
                    var fill = label is "N" || label.StartsWith("XN") ? Brush(0xFF4F8FD6) : label == "PE" ? Brush(0xFF7DBB2E) : Brush(0xFFBFC4C9);
                    var tr = R(d.X + 9 + i * DeviceLibrary.TerminalPitch + 0.2, d.Y, DeviceLibrary.TerminalPitch - 0.4, d.Height);
                    ctx.DrawRectangle(fill, Thin, tr);
                    if (_scale > 1.6) DrawText(ctx, label, new Point(tr.Center.X, tr.Center.Y - 6), 8, Brushes.Black, center: true);
                }
                // Puentes enchufables entre bornes vecinos del mismo hilo: barra roja a un tercio de la altura.
                var labels = Enumerable.Range(0, n).Select(i => d.Terminals[2 * i].Label).ToList();
                foreach (var b in _doc.Bridges.Where(b => b.Strip.Equals(d.Tag, StringComparison.OrdinalIgnoreCase)))
                {
                    var ia = labels.IndexOf(b.A);
                    var ib = labels.IndexOf(b.B);
                    if (ia < 0 || ib < 0) continue;
                    var xa = d.X + 9 + (Math.Min(ia, ib) + 0.5) * DeviceLibrary.TerminalPitch;
                    var xb = d.X + 9 + (Math.Max(ia, ib) + 0.5) * DeviceLibrary.TerminalPitch;
                    var bar = R(xa - 1.2, d.Y + d.Height * 0.62, xb - xa + 2.4, 3);
                    ctx.DrawRectangle(Brush(0xFFD32F2F), new Pen(Brush(0xFF8E1B1B), 0.8), bar, 1, 1);
                }
            }
            else
            {
                // Frente (zona de la maneta o del display).
                var inner = R(d.X + d.Width * 0.18, d.Y + d.Height * 0.36, d.Width * 0.64, d.Height * 0.16);
                ctx.FillRectangle(front, inner);
            }
            var tagBrush = dark ? Brushes.White : Brushes.Black;
            var tagY = d.Kind == "regleta" ? rect.Top - 14 : rect.Top + rect.Height * 0.12;
            DrawText(ctx, d.Tag, new Point(rect.Center.X, tagY), Math.Clamp(11 * _scale, 9, 14), d.Kind == "regleta" ? Brushes.Black : tagBrush, center: true, bold: true);
            if (_scale > 1.3 && d.Kind != "regleta")
                DrawText(ctx, Short(d), new Point(rect.Center.X, rect.Top + rect.Height * 0.62), 9, tagBrush, center: true, maxWidth: rect.Width - 2);
            // Bornes.
            if (_scale > 1.1)
                foreach (var t in d.Terminals)
                {
                    var (x, y) = d.TerminalPoint(t);
                    var p = ToPx(x, y);
                    ctx.DrawEllipse(Brushes.Goldenrod, null, p, 1.6, 1.6);
                    if (_scale > 2.2 && d.Kind != "regleta")
                        DrawText(ctx, t.Label, new Point(p.X, t.Side == TerminalSide.Top ? p.Y + 1 : p.Y - 11), 8, tagBrush, center: true);
                }
        }
        if (_problemTags.Contains(d.Tag)) ctx.DrawRectangle(null, ErrorPen, rect.Inflate(3));
        if (IsSelected(d)) ctx.DrawRectangle(null, SelectPen, rect.Inflate(2));
        _badges.Add((rect, d));
    }

    /// <summary>Texto corto del aparato para dibujarlo encima (calibre o tipo).</summary>
    private static string Short(PanelDevice d) => d.Kind switch
    {
        "magnetotermico" or "fusible" or "diferencial" or "guardamotor" or "rele_termico" or "contactor" when d.RatedA > 0 => $"{d.RatedA.ToString("0.#", CultureInfo.GetCultureInfo("es-ES"))} A",
        "plc" => "PLC",
        "mcu" => "µC",
        "variador" => "VFD",
        "fuente" => "24 V DC",
        _ => "",
    };

    private static bool IsDark(uint argb) => ((argb >> 16) & 0xFF) * 0.3 + ((argb >> 8) & 0xFF) * 0.59 + (argb & 0xFF) * 0.11 < 120;

    private static IBrush Brush(uint argb) => new SolidColorBrush(Color.FromUInt32(argb));

    private static void DrawText(DrawingContext ctx, string text, Point at, double size, IBrush brush, bool center = false, bool bold = false, double maxWidth = 0)
    {
        if (string.IsNullOrEmpty(text)) return;
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), size, brush);
        if (maxWidth > 0 && ft.Width > maxWidth) return;
        ctx.DrawText(ft, center ? new Point(at.X - ft.Width / 2, at.Y) : at);
    }

    private StreamGeometry Polygon((double X, double Y)[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(ToPx(pts[0].X, pts[0].Y), true);
        foreach (var p in pts.Skip(1)) c.LineTo(ToPx(p.X, p.Y));
        c.EndFigure(true);
        return g;
    }

    /// <summary>
    /// Canaleta vista de frente, con sus puntas cortadas en recto o en diagonal según la esquina. Si la tapa va
    /// cortada distinto que la canaleta, su corte se marca con una línea discontinua.
    /// </summary>
    private void DrawDuct(DrawingContext ctx, Duct k)
    {
        var body = DuctJoints.Outline(_doc, k);
        var geo = Polygon(body);
        var tray = k.Style is DuctStyle.BandejaRejilla or DuctStyle.BandejaPerforada;
        var slotPen = k.Color is { } sc ? new Pen(Brush(AccessoryMeshes.Shade(sc, 0.6)), 1) : DuctSlot;
        ctx.DrawGeometry(k.Color is { } kc ? Brush(kc) : DuctFill, null, geo);
        var shape = DuctJoints.Shape(_doc, k, false);
        double a0 = Math.Min(shape.S0, shape.SW), a1 = Math.Max(shape.E0, shape.EW), w = k.Width;
        void Line(IPen pen, double a, double b, double a2, double b2)
        {
            if (k.Vertical) ctx.DrawLine(pen, ToPx(k.X + b, k.Y + a), ToPx(k.X + b2, k.Y + a2));
            else ctx.DrawLine(pen, ToPx(k.X + a, k.Y + b), ToPx(k.X + a2, k.Y + b2));
        }
        using (ctx.PushGeometryClip(geo))
        {
            if (tray)
            {
                // Bandeja: varillas transversales (rejilla) o agujeros (perforada), sin ranuras de dedos.
                var pen = new Pen(Brush(0xFF6E757C), k.Style == DuctStyle.BandejaRejilla ? 1.5 : 3);
                for (var a = a0 + 25; a < a1; a += k.Style == DuctStyle.BandejaRejilla ? 50 : 25)
                    Line(pen, a, 3, a, w - 3);
            }
            // Ranuras de la canaleta.
            else if (_scale > 0.4 && k.Style != DuctStyle.Cerrada)
                for (var a = a0 + 8; a < a1 - 4; a += 12)
                {
                    Line(slotPen, a, 3, a, 10);
                    Line(slotPen, a, w - 10, a, w - 3);
                }
        }
        ctx.DrawGeometry(null, IsSelected(k) ? SelectPen : Thin, geo);
        // Corte de la tapa, si no coincide con el de la canaleta.
        var cover = DuctJoints.Shape(_doc, k, true);
        var coverPen = new Pen(Brush(0xFF2B3036), 1.5, new DashStyle([4, 3], 0));
        if (Math.Abs(cover.S0 - shape.S0) + Math.Abs(cover.SW - shape.SW) > 0.5) Line(coverPen, cover.S0, 0, cover.SW, w);
        if (Math.Abs(cover.E0 - shape.E0) + Math.Abs(cover.EW - shape.EW) > 0.5) Line(coverPen, cover.E0, 0, cover.EW, w);
    }

    private const double HandlePx = 9;

    /// <summary>Centro (mm) del tirador de cada punta: en mitad del corte guardado.</summary>
    private static (double X, double Y) HandleAt(Duct k, bool atEnd)
    {
        var a = atEnd ? k.Length : 0;
        return k.Vertical ? (k.X + k.Width / 2, k.Y + a) : (k.X + a, k.Y + k.Width / 2);
    }

    /// <summary>Cuadritos en las dos puntas de la canaleta elegida: se arrastran para cambiar su largo.</summary>
    private void DrawDuctHandles(DrawingContext ctx, Duct k)
    {
        foreach (var atEnd in new[] { false, true })
        {
            var (x, y) = HandleAt(k, atEnd);
            var c = ToPx(x, y);
            var r = new Rect(c.X - HandlePx / 2, c.Y - HandlePx / 2, HandlePx, HandlePx);
            ctx.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(0x1F, 0x6F, 0xEB)), 2), r);
        }
    }

    /// <summary>Punta de la canaleta elegida bajo el ratón (tirador para cambiar el largo), o null.</summary>
    private (Duct Duct, bool AtEnd)? HandleHit(Point p)
    {
        if (_mode != Mode.Plate || Selected is not Duct k || k.Rear != Rear || k.LockSize) return null;
        foreach (var atEnd in new[] { true, false })
        {
            var (x, y) = HandleAt(k, atEnd);
            var c = ToPx(x, y);
            if (Math.Abs(p.X - c.X) <= HandlePx && Math.Abs(p.Y - c.Y) <= HandlePx) return (k, atEnd);
        }
        return null;
    }

    /// <summary>
    /// Nueva posición (mm a lo largo desde X/Y) de la punta que se arrastra: cada 5 mm, con imán a los bordes de las
    /// otras canaletas y carriles que cruza, para que las esquinas casen justas.
    /// </summary>
    private double SnapEnd(Duct k, double a)
    {
        a = Math.Round(a / 5) * 5;
        var tol = Math.Max(4, 8 / _scale);
        var best = double.MaxValue;
        var origin = k.Vertical ? k.Y : k.X;
        foreach (var o in _doc.DuctsOf(Rear))
        {
            if (o == k || o.Vertical == k.Vertical) continue;
            // La otra cruza la línea de esta canaleta: sus dos bordes son imanes.
            var (lo, hi) = k.Vertical ? (o.Y, o.Y + o.Width) : (o.X, o.X + o.Width);
            var (from, to) = k.Vertical ? (o.X, o.X + o.Length) : (o.Y, o.Y + o.Length);
            var mid = (k.Vertical ? k.X : k.Y) + k.Width / 2;
            if (mid < from - DuctJoints.Tolerance || mid > to + DuctJoints.Tolerance) continue;
            foreach (var edge in new[] { lo - origin, hi - origin })
                if (Math.Abs(edge - a) < tol && Math.Abs(edge - a) < Math.Abs(best - a)) best = edge;
        }
        // También la placa: no se pasa del borde.
        var plate = (k.Vertical ? _doc.Enclosure.PlateHeight : _doc.Enclosure.PlateWidth) - origin;
        if (Math.Abs(plate - a) < tol && Math.Abs(plate - a) < Math.Abs(best - a)) best = plate;
        if (Math.Abs(-origin - a) < tol && Math.Abs(-origin - a) < Math.Abs(best - a)) best = -origin;
        return best == double.MaxValue ? a : best;
    }

    // ------------------------------------------------------------------ ratón y teclado

    private object? HitTest(double x, double y)
    {
        if (_mode == Mode.Faces)
        {
            foreach (var d in _doc.OnWalls.Reverse())
            {
                var (ox, oy) = FaceOrigin(d.Location);
                if (x >= ox + d.X && x <= ox + d.X + d.Width && y >= oy + d.Y && y <= oy + d.Y + d.Height) return d;
            }
            return null;
        }
        var devices = _mode == Mode.Plate ? _doc.PlateOf(Rear) : _doc.DoorOf(Rear);
        foreach (var d in devices.Reverse())
            if (x >= d.X && x <= d.X + d.Width && y >= d.Y && y <= d.Y + d.Height) return d;
        if (_mode == Mode.Door) return null;
        foreach (var k in _doc.DuctsOf(Rear))
            if (x >= k.X && x <= k.X + k.W && y >= k.Y && y <= k.Y + k.H) return k;
        foreach (var r in _doc.RailsOf(Rear))
            if (x >= r.X && x <= r.X + r.Length && y >= r.Y && y <= r.Y + DinRail.RailHeight) return r;
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var pt = e.GetCurrentPoint(this);
        if (pt.Properties.IsMiddleButtonPressed || pt.Properties.IsRightButtonPressed)
        {
            _panFrom = pt.Position;
            _rightPress = pt.Properties.IsRightButtonPressed ? pt.Position : null;
            Cursor = new Cursor(StandardCursorType.SizeAll);
            e.Pointer.Capture(this);
            return;
        }
        if (!pt.Properties.IsLeftButtonPressed) return;
        if (HandleHit(pt.Position) is { } handle)
        {
            _endDrag = handle;
            _moved = false;
            e.Pointer.Capture(this);
            Hint?.Invoke("Arrastra la punta para alargar o acortar la canaleta (cada 5 mm, con imán a los bordes de las otras canaletas).");
            return;
        }
        var (x, y) = ToMm(pt.Position);
        var hit = HitTest(x, y);
        var multi = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        // Mayús + clic: añade o quita del conjunto, sin mover nada. Con Ctrl se decide al soltar: si no se ha
        // arrastrado, añade o quita; si se arrastra, saca una copia.
        if (multi && !ctrl && hit is not null)
        {
            Toggle(hit);
            Hint?.Invoke(_selection.Count > 1 ? $"{_selection.Count} elementos seleccionados. Arrastra uno para mover todos; Supr los borra." : "");
            return;
        }
        // Ctrl o Mayús + arrastrar en vacío (o el modo «selección por área»): rectángulo de selección.
        if (hit is null && (multi || AreaSelectMode))
        {
            _band = (pt.Position, pt.Position, multi);
            e.Pointer.Capture(this);
            Hint?.Invoke("Hacia la derecha elige lo que quede dentro entero; hacia la izquierda, también lo que toque.");
            return;
        }
        _toggleOnRelease = ctrl ? hit : null;
        // Clic en uno que ya está en el conjunto: se arrastra todo el conjunto.
        if (ctrl && hit is not null) { }
        else if (hit is not null && _selection.Count > 1 && _selection.Contains(hit))
        {
            Selected = hit;
            SelectionChanged?.Invoke();
            InvalidateVisual();
        }
        else Select(hit);
        if (hit is not null)
        {
            var (ix, iy) = Position(hit);
            if (_mode == Mode.Faces && hit is PanelDevice wd)
            {
                var (fox, foy) = FaceOrigin(wd.Location);
                (ix, iy) = (ix + fox, iy + foy);
            }
            if (hit is ILockable { LockPosition: true } locked)
            {
                Hint?.Invoke(ObjectLock.Describe(locked, ItemName(hit)));
                return;
            }
            _drag = (hit, x - ix, y - iy, ix, iy);
            _groupStart = _selection.Where(o => o != hit && o is not ILockable { LockPosition: true }).Select(o => { var (ox, oy) = Position(o); return (o, ox, oy); }).ToList();
            _moved = false;
            _copyFrom = e.KeyModifiers.HasFlag(KeyModifiers.Control) ? pt.Position : null;
            e.Pointer.Capture(this);
            Hint?.Invoke(hit switch
            {
                _ when _selection.Count > 1 => $"{_selection.Count} elementos seleccionados. Arrastra para mover el conjunto; Supr los borra.",
                PanelDevice d when DeviceLibrary.IsEnclosureAccessory(d.Kind) => $"{d.Tag}: {d.Description}. Arrastra para moverlo{(_mode == Mode.Faces ? "; puedes llevarlo a otra cara" : "")}.",
                PanelDevice d => $"{d.Tag}: {d.Description}. Arrastra para moverlo; se ajusta solo al carril y a los aparatos vecinos.",
                DinRail => "Carril DIN de 35 mm. Arrastra para moverlo; cambia su largo en Propiedades.",
                Duct => "Canaleta. Arrastra para moverla; arrastra los cuadritos de sus puntas para cambiar el largo. El corte de las esquinas (recto o en diagonal) se elige en Propiedades.",
                _ => "",
            });
        }
        else
        {
            // Clic izquierdo en una zona vacía: arrastrando se mueve la vista.
            _panFrom = pt.Position;
            Cursor = new Cursor(StandardCursorType.SizeAll);
            e.Pointer.Capture(this);
        }
    }

    private static string ItemName(object o) => o switch
    {
        PanelDevice d => d.Tag,
        DinRail => "El carril",
        Duct => "La canaleta",
        _ => "",
    };

    private static (double X, double Y) Position(object o) => o switch
    {
        PanelDevice d => (d.X, d.Y),
        DinRail r => (r.X, r.Y),
        Duct k => (k.X, k.Y),
        _ => (0, 0),
    };

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _mouse = p;
        if (_band is { } band)
        {
            _band = band with { To = p };
            InvalidateVisual();
            return;
        }
        if (_panFrom is { } from)
        {
            _ox += p.X - from.X;
            _oy += p.Y - from.Y;
            _panFrom = p;
            _userZoom = true;
            InvalidateVisual();
            return;
        }
        if (_endDrag is { } ed)
        {
            var (mx, my) = ToMm(p);
            var k = ed.Duct;
            var a = (k.Vertical ? my - k.Y : mx - k.X);
            DuctJoints.SetEnd(k, ed.AtEnd, SnapEnd(k, a));
            _moved = true;
            SelectionChanged?.Invoke();
            InvalidateVisual();
            return;
        }
        if (_drag is not { } drag)
        {
            // Cursor de estirar sobre los tiradores de la canaleta elegida.
            var over = HandleHit(p);
            Cursor = over is { } h ? new Cursor(h.Duct.Vertical ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeWestEast) : Cursor.Default;
            if (ShowRulers && _mode != Mode.Faces) InvalidateVisual();
            return;
        }
        if (_copyFrom is { } cf)
        {
            if (Math.Abs(p.X - cf.X) + Math.Abs(p.Y - cf.Y) < Duplicar.UmbralArrastre) return;
            _copyFrom = null;
            _toggleOnRelease = null;
            var copy = AddCopy(drag.Item);
            drag = (copy, drag.Dx, drag.Dy, drag.X0, drag.Y0);
            _drag = drag;
            _groupStart = [];
            Select(copy);
            Hint?.Invoke("Copia: suelta donde quieras dejarla. El original se queda en su sitio.");
        }
        var (x, y) = ToMm(p);
        double nx = x - drag.Dx, ny = y - drag.Dy;
        var group = _groupStart.Count > 0;
        var stepMm = GridActive ? GridStep : 5;
        switch (drag.Item)
        {
            case PanelDevice d when _mode == Mode.Faces && !group:
            {
                // Se puede pasar de una cara a otra: manda la cara donde cae el centro.
                var face = FaceAt(nx + d.Width / 2, ny + d.Height / 2) ?? d.Location;
                var (fox, foy) = FaceOrigin(face);
                d.Location = face;
                d.X = Math.Round(nx - fox);
                d.Y = Math.Round(ny - foy);
                break;
            }
            case PanelDevice d when _mode == Mode.Faces:
                // En grupo cada uno se queda en su cara.
                d.X = Math.Round(nx - FaceOrigin(d.Location).X);
                d.Y = Math.Round(ny - FaceOrigin(d.Location).Y);
                break;
            case PanelDevice d:
                (d.X, d.Y) = Snap(d, nx, ny);
                break;
            case DinRail r:
                r.X = Math.Round(nx / stepMm) * stepMm;
                r.Y = Math.Round(ny / stepMm) * stepMm;
                break;
            case Duct k:
                k.X = Math.Round(nx / stepMm) * stepMm;
                k.Y = Math.Round(ny / stepMm) * stepMm;
                break;
        }
        // El resto del conjunto se mueve lo mismo que el principal (que ya se ha ajustado al imán).
        if (group)
        {
            var (px, py) = Position(drag.Item);
            if (_mode == Mode.Faces && drag.Item is PanelDevice pd) (px, py) = (px + FaceOrigin(pd.Location).X, py + FaceOrigin(pd.Location).Y);
            double ddx = px - drag.X0, ddy = py - drag.Y0;
            foreach (var (o, ox, oy) in _groupStart) SetPosition(o, ox + ddx, oy + ddy);
        }
        _moved = true;
        InvalidateVisual();
    }

    private static void SetPosition(object o, double x, double y)
    {
        switch (o)
        {
            case PanelDevice d: d.X = Math.Round(x, 1); d.Y = Math.Round(y, 1); break;
            case DinRail r: r.X = Math.Round(x, 1); r.Y = Math.Round(y, 1); break;
            case Duct k: k.X = Math.Round(x, 1); k.Y = Math.Round(y, 1); break;
        }
    }

    /// <summary>
    /// Imán: con la rejilla activa, a la rejilla; si no, a los cantos de los aparatos vecinos del mismo carril. En
    /// los dos casos un aparato de carril se centra en el carril más cercano.
    /// </summary>
    private (double X, double Y) Snap(PanelDevice d, double x, double y)
    {
        if (GridActive)
        {
            x = Math.Round(x / GridStep) * GridStep;
            y = Math.Round(y / GridStep) * GridStep;
        }
        x = Math.Round(x * 2) / 2;
        y = Math.Round(y * 2) / 2;
        if (d.Location != DeviceLocation.Plate) return (Math.Round(x), Math.Round(y));
        if (d.OnRail)
        {
            var center = y + d.Height / 2;
            var rail = _doc.RailsOf(Rear).Where(r => x + d.Width > r.X && x < r.X + r.Length)
                .OrderBy(r => Math.Abs(r.CenterY - center)).FirstOrDefault();
            if (rail is not null && Math.Abs(rail.CenterY - center) < 30) y = rail.CenterY - d.Height / 2;
        }
        if (GridActive) return (x, y);
        foreach (var o in _doc.PlateOf(Rear))
        {
            if (o == d || _selection.Contains(o) || Math.Abs(o.Y + o.Height / 2 - (y + d.Height / 2)) > 20) continue;
            if (Math.Abs(x - (o.X + o.Width)) < 4) x = o.X + o.Width;
            else if (Math.Abs(x + d.Width - o.X) < 4) x = o.X - d.Width;
        }
        return (x, y);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        if (_panFrom is not null) Cursor = null;
        _panFrom = null;
        if (_band is { } band)
        {
            _band = null;
            var (ax, ay) = ToMm(band.From);
            var (bx, by) = ToMm(band.To);
            if (Math.Abs(band.To.X - band.From.X) + Math.Abs(band.To.Y - band.From.Y) < 4)
            {
                if (!band.Add) Select(null);
            }
            else
            {
                var found = ItemsIn(Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by), crossing: band.To.X < band.From.X).ToList();
                SelectMany(band.Add ? _selection.Concat(found).ToList() : found);
                Hint?.Invoke(_selection.Count == 0 ? "No hay nada dentro del rectángulo."
                    : $"{_selection.Count} elementos seleccionados. Arrastra uno para mover todos; flechas = 1 mm (Mayús, 10 mm); Supr los borra.");
            }
            InvalidateVisual();
            return;
        }
        // Clic derecho quieto sobre un aparato, carril o canaleta: se selecciona y se abre su menú (arrastrando con el derecho, se mueve la vista).
        if (e.InitialPressMouseButton == MouseButton.Right && _rightPress is { } rp)
        {
            _rightPress = null;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - rp.X) + Math.Abs(p.Y - rp.Y) < 5)
            {
                var (x, y) = ToMm(p);
                if (HitTest(x, y) is { } hit)
                {
                    Select(hit);
                    ItemMenuRequested?.Invoke(hit);
                }
            }
        }
        if (_endDrag is not null)
        {
            if (_moved) Modified?.Invoke("Cambiar largo de canaleta");
            _endDrag = null;
            return;
        }
        if (_drag is { } drag && _moved)
        {
            var name = _groupStart.Count > 0 ? $"{_groupStart.Count + 1} elementos" : drag.Item switch { PanelDevice d => d.Tag, DinRail => "carril", Duct => "canaleta", _ => "" };
            Modified?.Invoke(_draggingCopy ? $"Copiar {name}" : $"Mover {name}");
            SelectionChanged?.Invoke();
        }
        else if (_toggleOnRelease is { } t && !_moved)
        {
            Toggle(t);
            Hint?.Invoke(_selection.Count > 1 ? $"{_selection.Count} elementos seleccionados. Arrastra uno para mover todos; Supr los borra." : "");
        }
        _drag = null;
        _groupStart = [];
        _copyFrom = null;
        _toggleOnRelease = null;
        _draggingCopy = false;
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ copiar y pegar
    private const string ClipKey = "tableros";
    private bool _draggingCopy;
    private int _pasteCount;

    public bool CanCopy => Selected is PanelDevice or DinRail or Duct;
    public static bool CanPaste => Portapapeles.Tiene(ClipKey);

    public void CopySelection()
    {
        if (!CanCopy) return;
        Portapapeles.Poner(ClipKey, Duplicar.Clonar(Selected!));
        _pasteCount = 0;
        Hint?.Invoke("Copiado. Pulsa Pegar (Ctrl+V) para poner otro igual al lado.");
    }

    /// <summary>Pega lo copiado un poco desplazado (cada pegado, un paso más) y lo deja seleccionado.</summary>
    public void Paste()
    {
        if (Portapapeles.Ver(ClipKey) is not { } src) return;
        _pasteCount++;
        var copy = AddCopy(src, 20 * _pasteCount);
        _draggingCopy = false;
        Select(copy);
        Modified?.Invoke("Pegar");
        SelectionChanged?.Invoke();
    }

    /// <summary>Añade al tablero una copia del elemento (nombre nuevo si es un aparato) y la devuelve.</summary>
    private object AddCopy(object item, double offset = 0)
    {
        _draggingCopy = true;
        switch (Duplicar.Clonar(item))
        {
            case PanelDevice d:
                d.Tag = Duplicar.SiguienteNombre(d.Tag, t => _doc.Devices.Any(o => o.Tag == t));
                d.X += offset; d.Y += offset;
                d.Rear = Rear;
                _doc.Devices.Add(d);
                return d;
            case DinRail r:
                r.Y += offset;
                r.Rear = Rear;
                _doc.Rails.Add(r);
                return r;
            case Duct k:
                k.X += offset; k.Y += offset;
                k.Rear = Rear;
                _doc.Ducts.Add(k);
                return k;
            default:
                return item;
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _mouse = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var p = e.GetPosition(this);
        var k = e.Delta.Y > 0 ? 1.15 : 1 / 1.15;
        _ox = p.X - (p.X - _ox) * k;
        _oy = p.Y - (p.Y - _oy) * k;
        _scale *= k;
        _userZoom = true;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.A && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            SelectAll();
            Hint?.Invoke($"{_selection.Count} elementos seleccionados.");
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && _selection.Count > 0) { Select(null); e.Handled = true; return; }
        if (_selection.Count == 0) return;
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        double dx = e.Key switch { Key.Left => -step, Key.Right => step, _ => 0 };
        double dy = e.Key switch { Key.Up => -step, Key.Down => step, _ => 0 };
        if (dx == 0 && dy == 0) return;
        var movable = _selection.Where(o => o is not ILockable { LockPosition: true }).ToList();
        if (movable.Count == 0)
        {
            if (Selected is ILockable locked) Hint?.Invoke(ObjectLock.Describe(locked, ItemName(Selected)));
            e.Handled = true;
            return;
        }
        foreach (var o in movable)
            switch (o)
            {
                case PanelDevice d: d.X += dx; d.Y += dy; break;
                case DinRail r: r.X += dx; r.Y += dy; break;
                case Duct k: k.X += dx; k.Y += dy; break;
            }
        Modified?.Invoke(movable.Count > 1 ? $"Mover {movable.Count} elementos" : "Mover");
        SelectionChanged?.Invoke();
        e.Handled = true;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        InvalidateVisual();
    }
}
