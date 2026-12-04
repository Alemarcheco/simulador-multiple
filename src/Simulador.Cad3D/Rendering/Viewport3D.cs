using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Simulador.Cad3D.Geometry;

namespace Simulador.Cad3D.Rendering;

/// <summary>Una malla a dibujar con su color.</summary>
/// <param name="TriangleColors">Color de cada triángulo (ARGB), p. ej. el de la textura de un escaneo; null = todo <paramref name="Color"/>.</param>
public sealed record RenderItem(Mesh Mesh, Color Color, bool Overlay = false, IReadOnlyList<uint>? TriangleColors = null);

/// <summary>Rejilla del plano de trabajo: medio ancho y medio fondo (mm, centrada en el origen), paso y cada cuántas líneas una marcada.</summary>
public sealed record GridSpec(double HalfX, double HalfY, double Step, int MajorEvery)
{
    public static readonly GridSpec Default = new(110, 110, 10, 5);

    /// <summary>Largo de las flechas de los ejes, proporcional al plano.</summary>
    public double AxisLength => Math.Max(5, Math.Min(HalfX, HalfY) * 0.3);
}

/// <summary>
/// Visor 3D por software (sin dependencias nativas): cámara orbital, sombreado plano y orden por profundidad.
/// Ratón: izquierdo gira, derecho o central desplaza, rueda acerca. Suficiente para piezas de miles de triángulos;
/// se sustituirá por un visor OpenGL cuando llegue el motor exacto.
/// </summary>
public sealed class Viewport3D : Control
{
    private IReadOnlyList<RenderItem> _items = Array.Empty<RenderItem>();
    private readonly OrbitCamera _camera;
    private GridSpec _grid = GridSpec.Default;

    public static readonly IBrush Background = new ImmutableSolidColorBrush(Color.FromRgb(0x23, 0x27, 0x2E));
    private static readonly IPen GridPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IPen GridPenMajor = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IPen GridPenEdge = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0xE0, 0xF2, 0xC1, 0x4E)), 2);
    private static readonly IBrush PlaneFill = new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0x7F, 0xA8, 0xD8));

    public Viewport3D(OrbitCamera camera)
    {
        _camera = camera;
        ClipToBounds = true;
        IsHitTestVisible = false; // el ratón lo gestiona el contenedor (ViewportHost)
    }

    public void SetItems(IReadOnlyList<RenderItem> items)
    {
        _items = items;
        InvalidateVisual();
    }

    public void SetGrid(GridSpec grid)
    {
        _grid = grid;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.FillRectangle(Background, bounds);
        var (eye, right, up, forward) = _camera.Basis();
        double focal = Math.Min(bounds.Width, bounds.Height) * OrbitCamera.FocalFactor;
        double cx = bounds.Width / 2, cy = bounds.Height / 2;
        const double near = 1;

        (Point P, double Depth)? Project(Vec3 p)
        {
            var d = p - eye;
            double z = d.Dot(forward);
            if (z < near) return null;
            return (new Point(cx + focal * d.Dot(right) / z, cy - focal * d.Dot(up) / z), z);
        }

        DrawGrid(ctx, Project, _grid);

        var light = (-forward + up * 0.5 + right * 0.3).Normalized();
        var opaque = new List<(double Depth, Point A, Point B, Point C, Color Color)>();
        var overlay = new List<(double Depth, Point A, Point B, Point C, Color Color)>();
        foreach (var item in _items)
        {
            var list = item.Overlay ? overlay : opaque;
            var colors = item.TriangleColors is { } tc && tc.Count == item.Mesh.TriangleCount ? tc : null;
            int ti = -1;
            foreach (var (a, b, c) in item.Mesh.Triangles())
            {
                ti++;
                var n = (b - a).Cross(c - a);
                if (n.Length < 1e-12) continue;
                n = n.Normalized();
                bool facing = n.Dot(eye - a) > 0;
                if (!facing && !item.Overlay) continue; // cara trasera
                var pa = Project(a); var pb = Project(b); var pc = Project(c);
                if (pa is null || pb is null || pc is null) continue;
                double shade = 0.35 + 0.65 * Math.Abs(n.Dot(light));
                var col = colors is null ? item.Color : Color.FromUInt32(colors[ti]);
                var shaded = Color.FromArgb(col.A, (byte)(col.R * shade), (byte)(col.G * shade), (byte)(col.B * shade));
                list.Add(((pa.Value.Depth + pb.Value.Depth + pc.Value.Depth) / 3, pa.Value.P, pb.Value.P, pc.Value.P, shaded));
            }
        }
        DrawTriangles(ctx, opaque);
        DrawTriangles(ctx, overlay);
        DrawAxes(ctx, Project, _grid.AxisLength);
    }

    private static void DrawTriangles(DrawingContext ctx, List<(double Depth, Point A, Point B, Point C, Color Color)> tris)
    {
        tris.Sort((x, y) => y.Depth.CompareTo(x.Depth));
        // Agrupa triángulos consecutivos del mismo color en una sola geometría para dibujar más rápido.
        int i = 0;
        while (i < tris.Count)
        {
            var color = tris[i].Color;
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                int start = i;
                while (i < tris.Count && tris[i].Color == color && i - start < 256)
                {
                    g.BeginFigure(tris[i].A, true);
                    g.LineTo(tris[i].B);
                    g.LineTo(tris[i].C);
                    g.EndFigure(true);
                    i++;
                }
            }
            var brush = new ImmutableSolidColorBrush(color);
            // Un trazo fino del mismo color tapa las rendijas entre triángulos vecinos.
            ctx.DrawGeometry(brush, color.A == 255 ? new ImmutablePen(brush, 0.6) : null, geo);
        }
    }

    private static void DrawGrid(DrawingContext ctx, Func<Vec3, (Point P, double Depth)?> project, GridSpec g)
    {
        // Fondo del plano (un poco azulado) para que se vea como un tablero.
        var c = new[] { new Vec3(-g.HalfX, -g.HalfY, 0), new Vec3(g.HalfX, -g.HalfY, 0), new Vec3(g.HalfX, g.HalfY, 0), new Vec3(-g.HalfX, g.HalfY, 0) }
            .Select(project).ToList();
        if (c.All(p => p is not null))
        {
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                gc.BeginFigure(c[0]!.Value.P, true);
                for (int i = 1; i < 4; i++) gc.LineTo(c[i]!.Value.P);
                gc.EndFigure(true);
            }
            ctx.DrawGeometry(PlaneFill, null, geo);
        }
        foreach (var (a, b, major) in GridLines(g))
            Line(ctx, project, a, b, major ? GridPenMajor : GridPen);
        Line(ctx, project, new Vec3(-g.HalfX, -g.HalfY, 0), new Vec3(g.HalfX, -g.HalfY, 0), GridPenEdge);
        Line(ctx, project, new Vec3(g.HalfX, -g.HalfY, 0), new Vec3(g.HalfX, g.HalfY, 0), GridPenEdge);
        Line(ctx, project, new Vec3(g.HalfX, g.HalfY, 0), new Vec3(-g.HalfX, g.HalfY, 0), GridPenEdge);
        Line(ctx, project, new Vec3(-g.HalfX, g.HalfY, 0), new Vec3(-g.HalfX, -g.HalfY, 0), GridPenEdge);
    }

    /// <summary>Líneas de la rejilla, desde el origen hacia fuera (así el origen siempre cae en una línea).</summary>
    internal static IEnumerable<(Vec3 A, Vec3 B, bool Major)> GridLines(GridSpec g)
    {
        double step = Math.Max(0.01, g.Step);
        int nx = (int)Math.Floor(g.HalfX / step + 1e-9), ny = (int)Math.Floor(g.HalfY / step + 1e-9);
        for (int i = -nx; i <= nx; i++)
            yield return (new Vec3(i * step, -g.HalfY, 0), new Vec3(i * step, g.HalfY, 0), i % g.MajorEvery == 0);
        for (int j = -ny; j <= ny; j++)
            yield return (new Vec3(-g.HalfX, j * step, 0), new Vec3(g.HalfX, j * step, 0), j % g.MajorEvery == 0);
    }

    private static void DrawAxes(DrawingContext ctx, Func<Vec3, (Point P, double Depth)?> project, double len)
    {
        Line(ctx, project, Vec3.Zero, new Vec3(len, 0, 0), new ImmutablePen(Brushes.IndianRed.ToImmutable(), 2));
        Line(ctx, project, Vec3.Zero, new Vec3(0, len, 0), new ImmutablePen(Brushes.LimeGreen.ToImmutable(), 2));
        Line(ctx, project, Vec3.Zero, new Vec3(0, 0, len), new ImmutablePen(Brushes.DodgerBlue.ToImmutable(), 2));
    }

    private static void Line(DrawingContext ctx, Func<Vec3, (Point P, double Depth)?> project, Vec3 a, Vec3 b, IPen pen)
    {
        // Recorte sencillo: subdivide para que los tramos detrás de la cámara no rompan la línea entera.
        const int parts = 8;
        Point? prev = null;
        for (int i = 0; i <= parts; i++)
        {
            var p = project(Vec3.Lerp(a, b, i / (double)parts));
            if (p is null) { prev = null; continue; }
            if (prev is not null) ctx.DrawLine(pen, prev.Value, p.Value.P);
            prev = p.Value.P;
        }
    }

}
