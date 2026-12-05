using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Simulador.Electrico.Engine.Model;

/// <summary>Línea de un dibujo de fondo (unidades de rejilla de la hoja).</summary>
public sealed record PageLine(double X1, double Y1, double X2, double Y2);

/// <summary>Arco o círculo (Sweep = 360) de un dibujo de fondo. Ángulos en grados, en el sentido de la hoja (Y hacia abajo).</summary>
public sealed record PageArc(double Cx, double Cy, double R, double Start, double Sweep);

/// <summary>Texto de un dibujo de fondo: (X, Y) es la base del texto; H, su alto; Angle en grados.</summary>
public sealed record PageText(double X, double Y, double H, string Text, double Angle);

/// <summary>
/// Dibujo de fondo de una hoja, traído de un DXF (plano de planta, disposición, logotipo, un esquema viejo para
/// redibujarlo encima). Solo se ve y se imprime: no es parte del circuito.
/// </summary>
public sealed class PageDrawing
{
    /// <summary>Archivo del que vino.</summary>
    public string Source { get; set; } = "";
    public List<PageLine> Lines { get; set; } = [];
    public List<PageArc> Arcs { get; set; } = [];
    public List<PageText> Texts { get; set; } = [];

    [JsonIgnore] public int Count => Lines.Count + Arcs.Count + Texts.Count;
}

/// <summary>Resultado de leer un DXF, en las unidades del dibujo (Y hacia arriba, como en CAD).</summary>
public sealed class DxfDrawing
{
    public List<PageLine> Lines { get; } = [];
    public List<PageArc> Arcs { get; } = [];
    public List<PageText> Texts { get; } = [];
    /// <summary>Tipos de entidad que no se pudieron leer (sombreados, imágenes…) y cuántas había.</summary>
    public Dictionary<string, int> Skipped { get; } = [];
    /// <summary>Unidad declarada en el archivo ($INSUNITS): «mm», «cm», «m», «pulg»… o «» si no la dice.</summary>
    public string Units { get; set; } = "";
    public bool Truncated { get; set; }

    public int Count => Lines.Count + Arcs.Count + Texts.Count;

    public (double X0, double Y0, double X1, double Y1)? Bounds()
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        void Add(double x, double y) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        foreach (var l in Lines) { Add(l.X1, l.Y1); Add(l.X2, l.Y2); }
        foreach (var a in Arcs) { Add(a.Cx - a.R, a.Cy - a.R); Add(a.Cx + a.R, a.Cy + a.R); }
        foreach (var t in Texts) { Add(t.X, t.Y); Add(t.X + t.H * 0.6 * t.Text.Length, t.Y + t.H); }
        return x0 <= x1 ? (x0, y0, x1, y1) : null;
    }

    /// <summary>
    /// Lo pasa a la hoja: lo ajusta (sin deformarlo) dentro del rectángulo de (x, y) con ancho w y alto h en
    /// unidades de rejilla, y da la vuelta al eje Y.
    /// </summary>
    public PageDrawing FitTo(double x, double y, double w, double h, string source = "")
    {
        var result = new PageDrawing { Source = source };
        if (Bounds() is not { } b) return result;
        var bw = Math.Max(b.X1 - b.X0, 1e-9);
        var bh = Math.Max(b.Y1 - b.Y0, 1e-9);
        var k = Math.Min(w / bw, h / bh);
        var ox = x + (w - bw * k) / 2;
        var oy = y + (h - bh * k) / 2;
        double X(double v) => Math.Round(ox + (v - b.X0) * k, 3);
        double Y(double v) => Math.Round(oy + (b.Y1 - v) * k, 3);
        foreach (var l in Lines) result.Lines.Add(new PageLine(X(l.X1), Y(l.Y1), X(l.X2), Y(l.Y2)));
        // Con Y hacia abajo los ángulos cambian de signo: el arco de a a a+s pasa a ir de -(a+s) a -a.
        foreach (var a in Arcs) result.Arcs.Add(new PageArc(X(a.Cx), Y(a.Cy), Math.Round(a.R * k, 3), Norm(-(a.Start + a.Sweep)), a.Sweep));
        foreach (var t in Texts) result.Texts.Add(new PageText(X(t.X), Y(t.Y), Math.Round(t.H * k, 3), t.Text, Norm(-t.Angle)));
        return result;
    }

    private static double Norm(double a) => ((a % 360) + 360) % 360;
}

/// <summary>
/// Lector de DXF de texto (AutoCAD R12 a 2018 y lo que exportan otros programas): líneas, polilíneas (también con
/// tramos curvos), círculos, arcos, elipses, splines (aproximadas), textos y bloques insertados (con su escala y giro).
/// Los sombreados, imágenes y sólidos se saltan y se cuentan.
/// </summary>
public static partial class DxfImport
{
    /// <summary>Límite de elementos, para que un plano enorme no deje la hoja inservible.</summary>
    public const int MaxItems = 60000;

    private sealed record Pair(int Code, string Value);

    private sealed class Entity
    {
        public string Type = "";
        public List<Pair> Data = [];
        public List<Entity> Vertices = []; // POLYLINE
        public string S(int code, string fallback = "") => Data.FirstOrDefault(p => p.Code == code)?.Value ?? fallback;
        public double D(int code, double fallback = 0) =>
            Data.FirstOrDefault(p => p.Code == code) is { } p && double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
        public IEnumerable<double> All(int code) =>
            Data.Where(p => p.Code == code).Select(p => double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0);
    }

    public static DxfDrawing Parse(string text)
    {
        var pairs = ReadPairs(text);
        var drawing = new DxfDrawing();
        var blocks = new Dictionary<string, (double Bx, double By, List<Entity> Items)>(StringComparer.OrdinalIgnoreCase);
        var entities = new List<Entity>();

        var i = 0;
        while (i < pairs.Count)
        {
            if (pairs[i] is { Code: 0, Value: "SECTION" } && i + 1 < pairs.Count && pairs[i + 1].Code == 2)
            {
                var name = pairs[i + 1].Value.ToUpperInvariant();
                i += 2;
                var end = pairs.FindIndex(i, p => p is { Code: 0, Value: "ENDSEC" });
                if (end < 0) end = pairs.Count;
                var section = pairs.GetRange(i, end - i);
                switch (name)
                {
                    case "HEADER": drawing.Units = Units(section); break;
                    case "BLOCKS": ReadBlocks(section, blocks); break;
                    case "ENTITIES": entities.AddRange(ReadEntities(section)); break;
                }
                i = end + 1;
            }
            else i++;
        }

        var ctx = new Context(drawing, blocks);
        foreach (var e in entities)
        {
            if (drawing.Count >= MaxItems) { drawing.Truncated = true; break; }
            ctx.Emit(e, Transform.Identity, 0);
        }
        return drawing;
    }

    private static List<Pair> ReadPairs(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var pairs = new List<Pair>(lines.Length / 2);
        for (var k = 0; k + 1 < lines.Length; k += 2)
        {
            if (!int.TryParse(lines[k].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code)) { k--; continue; }
            pairs.Add(new Pair(code, lines[k + 1].Trim()));
        }
        return pairs;
    }

    private static string Units(List<Pair> header)
    {
        var at = header.FindIndex(p => p is { Code: 9, Value: "$INSUNITS" });
        if (at < 0 || at + 1 >= header.Count) return "";
        return header[at + 1].Value switch
        {
            "1" => "pulg", "2" => "pies", "4" => "mm", "5" => "cm", "6" => "m", _ => "",
        };
    }

    private static List<Entity> ReadEntities(List<Pair> pairs)
    {
        var list = new List<Entity>();
        Entity? current = null;
        Entity? polyline = null;
        foreach (var p in pairs)
        {
            if (p.Code == 0)
            {
                var type = p.Value.ToUpperInvariant();
                if (type == "VERTEX" && polyline is not null)
                {
                    current = new Entity { Type = type };
                    polyline.Vertices.Add(current);
                    continue;
                }
                if (type == "SEQEND") { polyline = null; current = null; continue; }
                current = new Entity { Type = type };
                list.Add(current);
                polyline = type == "POLYLINE" ? current : null;
                continue;
            }
            current?.Data.Add(p);
        }
        return list;
    }

    private static void ReadBlocks(List<Pair> pairs, Dictionary<string, (double, double, List<Entity>)> blocks)
    {
        var i = 0;
        while (i < pairs.Count)
        {
            if (pairs[i] is { Code: 0, Value: "BLOCK" })
            {
                var end = pairs.FindIndex(i + 1, p => p is { Code: 0, Value: "ENDBLK" });
                if (end < 0) end = pairs.Count;
                // Cabecera del bloque: hasta la primera entidad.
                var first = pairs.FindIndex(i + 1, p => p.Code == 0);
                if (first < 0 || first > end) first = end;
                var head = new Entity { Type = "BLOCK", Data = pairs.GetRange(i + 1, first - i - 1) };
                var name = head.S(2);
                if (name.Length > 0) blocks[name] = (head.D(10), head.D(20), ReadEntities(pairs.GetRange(first, end - first)));
                i = end + 1;
            }
            else i++;
        }
    }

    /// <summary>Transformación afín 2D: (x, y) → (a x + b y + c, d x + e y + f).</summary>
    private readonly record struct Transform(double A, double B, double C, double D, double E, double F)
    {
        public static readonly Transform Identity = new(1, 0, 0, 0, 1, 0);
        public (double X, double Y) Apply(double x, double y) => (A * x + B * y + C, D * x + E * y + F);
        public Transform Then(Transform o) => // primero this, luego o
            new(o.A * A + o.B * D, o.A * B + o.B * E, o.A * C + o.B * F + o.C, o.D * A + o.E * D, o.D * B + o.E * E, o.D * C + o.E * F + o.F);
        public double Scale => Math.Sqrt(Math.Abs(A * E - B * D));
        public double Rotation => Math.Atan2(D, A) * 180 / Math.PI;
        public bool Mirrored => A * E - B * D < 0;
        /// <summary>Sin deformar (escala igual en X e Y, sin sesgo): los círculos siguen siendo círculos.</summary>
        public bool Uniform => Math.Abs(A * A + D * D - (B * B + E * E)) < 1e-6 * (A * A + D * D + 1e-12) && Math.Abs(A * B + D * E) < 1e-6 * (A * A + D * D + 1e-12);
    }

    private sealed class Context(DxfDrawing drawing, Dictionary<string, (double Bx, double By, List<Entity> Items)> blocks)
    {
        private void Line(Transform t, double x1, double y1, double x2, double y2)
        {
            var (a, b) = t.Apply(x1, y1);
            var (c, d) = t.Apply(x2, y2);
            drawing.Lines.Add(new PageLine(a, b, c, d));
        }

        private void Arc(Transform t, double cx, double cy, double r, double start, double sweep)
        {
            if (t.Uniform)
            {
                var (x, y) = t.Apply(cx, cy);
                var rot = t.Rotation;
                var s = t.Mirrored ? rot - (start + sweep) : rot + start;
                drawing.Arcs.Add(new PageArc(x, y, r * t.Scale, ((s % 360) + 360) % 360, sweep));
                return;
            }
            // Escala distinta en X e Y: se dibuja con tramos rectos.
            var n = Math.Max(8, (int)(sweep / 10));
            for (var k = 0; k < n; k++)
            {
                var a0 = (start + sweep * k / n) * Math.PI / 180;
                var a1 = (start + sweep * (k + 1) / n) * Math.PI / 180;
                Line(t, cx + r * Math.Cos(a0), cy + r * Math.Sin(a0), cx + r * Math.Cos(a1), cy + r * Math.Sin(a1));
            }
        }

        private void Text(Transform t, double x, double y, double h, string text, double angle)
        {
            text = CleanText(text);
            if (text.Length == 0) return;
            var (px, py) = t.Apply(x, y);
            drawing.Texts.Add(new PageText(px, py, h * t.Scale, text, angle + t.Rotation));
        }

        /// <summary>Polilínea con abombamiento (bulge) en cada vértice: los tramos curvos se pasan a arcos.</summary>
        private void Poly(Transform t, List<(double X, double Y, double Bulge)> pts, bool closed)
        {
            var n = closed ? pts.Count : pts.Count - 1;
            for (var k = 0; k < n; k++)
            {
                var p = pts[k];
                var q = pts[(k + 1) % pts.Count];
                if (Math.Abs(p.Bulge) < 1e-9) { Line(t, p.X, p.Y, q.X, q.Y); continue; }
                var theta = 4 * Math.Atan(p.Bulge); // ángulo del arco, con signo
                var chord = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
                if (chord < 1e-12) continue;
                var r = chord / (2 * Math.Sin(Math.Abs(theta) / 2));
                var mx = (p.X + q.X) / 2;
                var my = (p.Y + q.Y) / 2;
                var d = Math.Sqrt(Math.Max(0, r * r - chord * chord / 4));
                // El centro queda a la izquierda de p→q si el arco va en sentido antihorario y es menor de 180°.
                var nx = -(q.Y - p.Y) / chord;
                var ny = (q.X - p.X) / chord;
                var sign = (theta > 0) == (Math.Abs(theta) < Math.PI) ? 1 : -1;
                var cx = mx + nx * d * sign;
                var cy = my + ny * d * sign;
                var a0 = Math.Atan2(p.Y - cy, p.X - cx) * 180 / Math.PI;
                var a1 = Math.Atan2(q.Y - cy, q.X - cx) * 180 / Math.PI;
                if (theta > 0) Arc(t, cx, cy, r, a0, (((a1 - a0) % 360) + 360) % 360);
                else Arc(t, cx, cy, r, a1, (((a0 - a1) % 360) + 360) % 360);
            }
        }

        public void Emit(Entity e, Transform t, int depth)
        {
            if (drawing.Count >= MaxItems) { drawing.Truncated = true; return; }
            switch (e.Type)
            {
                case "LINE":
                    Line(t, e.D(10), e.D(20), e.D(11), e.D(21));
                    break;
                case "CIRCLE":
                    Arc(t, e.D(10), e.D(20), e.D(40), 0, 360);
                    break;
                case "ARC":
                {
                    var a0 = e.D(50);
                    var a1 = e.D(51);
                    Arc(t, e.D(10), e.D(20), e.D(40), a0, (((a1 - a0) % 360) + 360) % 360 is var s && s == 0 ? 360 : s);
                    break;
                }
                case "LWPOLYLINE":
                {
                    // Vértices: 10/20 seguidos y, si lo hay, 42 (bulge) detrás de su 20.
                    var pts = new List<(double, double, double)>();
                    double? x = null;
                    foreach (var p in e.Data)
                    {
                        var v = double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var dv) ? dv : 0;
                        if (p.Code == 10) x = v;
                        else if (p.Code == 20 && x is { } px) { pts.Add((px, v, 0)); x = null; }
                        else if (p.Code == 42 && pts.Count > 0) pts[^1] = (pts[^1].Item1, pts[^1].Item2, v);
                    }
                    if (pts.Count >= 2) Poly(t, pts, ((int)e.D(70) & 1) == 1);
                    break;
                }
                case "POLYLINE":
                {
                    var pts = e.Vertices.Select(v => (v.D(10), v.D(20), v.D(42))).ToList();
                    if (pts.Count >= 2) Poly(t, pts, ((int)e.D(70) & 1) == 1);
                    break;
                }
                case "ELLIPSE":
                {
                    double cx = e.D(10), cy = e.D(20), mx = e.D(11), my = e.D(21), ratio = e.D(40, 1);
                    double p0 = e.D(41), p1 = e.D(42, 2 * Math.PI);
                    if (p1 <= p0) p1 += 2 * Math.PI;
                    var n = Math.Max(12, (int)((p1 - p0) / (Math.PI / 24)));
                    (double, double) P(double u) => (cx + mx * Math.Cos(u) - my * ratio * Math.Sin(u), cy + my * Math.Cos(u) + mx * ratio * Math.Sin(u));
                    var prev = P(p0);
                    for (var k = 1; k <= n; k++)
                    {
                        var cur = P(p0 + (p1 - p0) * k / n);
                        Line(t, prev.Item1, prev.Item2, cur.Item1, cur.Item2);
                        prev = cur;
                    }
                    break;
                }
                case "SPLINE":
                {
                    var pts = SplinePoints(e);
                    for (var k = 0; k + 1 < pts.Count; k++) Line(t, pts[k].X, pts[k].Y, pts[k + 1].X, pts[k + 1].Y);
                    break;
                }
                case "TEXT":
                case "ATTRIB":
                    Text(t, e.D(10), e.D(20), e.D(40, 2.5), e.S(1), e.D(50));
                    break;
                case "MTEXT":
                {
                    var raw = string.Concat(e.Data.Where(p => p.Code == 3).Select(p => p.Value)) + e.S(1);
                    var h = e.D(40, 2.5);
                    var angle = e.Data.Any(p => p.Code == 50) ? e.D(50) : Math.Atan2(e.D(21), e.D(11, 1)) * 180 / Math.PI;
                    var lines = Regex.Split(raw, @"\\P|\n").Select(CleanText).ToList();
                    // Punto de inserción (71): 1-3 arriba, 4-6 en medio, 7-9 abajo; izquierda, centro, derecha.
                    var attach = Math.Clamp((int)e.D(71, 1), 1, 9) - 1;
                    var width = lines.Count == 0 ? 0 : lines.Max(l => l.Length) * h * 0.6;
                    var total = lines.Count * h * 1.6;
                    var shiftX = -(attach % 3) * 0.5 * width;
                    var shiftY = (attach / 3) * 0.5 * total;
                    var rad = angle * Math.PI / 180;
                    for (var k = 0; k < lines.Count; k++)
                    {
                        // MTEXT se apoya arriba: cada línea baja 1,6 alturas.
                        var dy = shiftY - (k + 1) * h * 1.6 + h * 0.6;
                        var x = e.D(10) + shiftX * Math.Cos(rad) - dy * Math.Sin(rad);
                        var y = e.D(20) + shiftX * Math.Sin(rad) + dy * Math.Cos(rad);
                        Text(t, x, y, h, lines[k], angle);
                    }
                    break;
                }
                case "INSERT":
                case "DIMENSION":
                {
                    if (depth > 8 || !blocks.TryGetValue(e.S(2), out var block)) break;
                    Transform local;
                    if (e.Type == "DIMENSION") local = Transform.Identity; // el bloque de la cota ya está en su sitio
                    else
                    {
                        double sx = e.D(41, 1), sy = e.D(42, 1), rot = e.D(50) * Math.PI / 180;
                        double cos = Math.Cos(rot), sin = Math.Sin(rot);
                        var toBase = new Transform(1, 0, -block.Bx, 0, 1, -block.By);
                        var scaleRot = new Transform(sx * cos, -sy * sin, e.D(10), sx * sin, sy * cos, e.D(20));
                        local = toBase.Then(scaleRot);
                    }
                    var full = local.Then(t);
                    foreach (var child in block.Items) Emit(child, full, depth + 1);
                    break;
                }
                case "POINT":
                case "VIEWPORT":
                case "ATTDEF":
                case "SEQEND":
                    break;
                default:
                    drawing.Skipped[e.Type] = drawing.Skipped.GetValueOrDefault(e.Type) + 1;
                    break;
            }
        }
    }

    /// <summary>
    /// Puntos de una spline: evaluada con sus nudos y puntos de control (de Boor) o, si solo trae puntos de paso,
    /// curva suave que pasa por ellos (Catmull-Rom).
    /// </summary>
    private static List<(double X, double Y)> SplinePoints(Entity e)
    {
        var cx = e.All(10).ToList();
        var cy = e.All(20).ToList();
        var knots = e.All(40).ToList();
        var weights = e.All(41).ToList();
        var degree = (int)e.D(71, 3);
        var n = Math.Min(cx.Count, cy.Count);
        var result = new List<(double, double)>();
        if (n >= 2 && degree >= 1 && knots.Count == n + degree + 1)
        {
            var w = weights.Count == n ? weights : Enumerable.Repeat(1.0, n).ToList();
            double u0 = knots[degree], u1 = knots[n];
            var samples = Math.Clamp(n * 8, 16, 400);
            for (var k = 0; k <= samples; k++)
            {
                var u = u0 + (u1 - u0) * k / samples;
                var span = degree;
                while (span < n - 1 && u >= knots[span + 1]) span++;
                var dx = new double[degree + 1];
                var dy = new double[degree + 1];
                var dw = new double[degree + 1];
                for (var j = 0; j <= degree; j++)
                {
                    var idx = span - degree + j;
                    dw[j] = w[idx];
                    dx[j] = cx[idx] * w[idx];
                    dy[j] = cy[idx] * w[idx];
                }
                for (var r = 1; r <= degree; r++)
                    for (var j = degree; j >= r; j--)
                    {
                        var i = span - degree + j;
                        var den = knots[i + degree - r + 1] - knots[i];
                        var a = den < 1e-12 ? 0 : (u - knots[i]) / den;
                        dx[j] = (1 - a) * dx[j - 1] + a * dx[j];
                        dy[j] = (1 - a) * dy[j - 1] + a * dy[j];
                        dw[j] = (1 - a) * dw[j - 1] + a * dw[j];
                    }
                result.Add(dw[degree] == 0 ? (dx[degree], dy[degree]) : (dx[degree] / dw[degree], dy[degree] / dw[degree]));
            }
            return result;
        }
        var fx = e.All(11).ToList();
        var fy = e.All(21).ToList();
        var m = Math.Min(fx.Count, fy.Count);
        if (m < 2) { for (var k = 0; k < n; k++) result.Add((cx[k], cy[k])); return result; }
        (double, double) P(int i) => (fx[Math.Clamp(i, 0, m - 1)], fy[Math.Clamp(i, 0, m - 1)]);
        for (var i = 0; i + 1 < m; i++)
        {
            var (x0, y0) = P(i - 1); var (x1, y1) = P(i); var (x2, y2) = P(i + 1); var (x3, y3) = P(i + 2);
            for (var k = 0; k < 8; k++)
            {
                var tt = k / 8.0;
                double t2 = tt * tt, t3 = t2 * tt;
                result.Add((0.5 * (2 * x1 + (-x0 + x2) * tt + (2 * x0 - 5 * x1 + 4 * x2 - x3) * t2 + (-x0 + 3 * x1 - 3 * x2 + x3) * t3),
                            0.5 * (2 * y1 + (-y0 + y2) * tt + (2 * y0 - 5 * y1 + 4 * y2 - y3) * t2 + (-y0 + 3 * y1 - 3 * y2 + y3) * t3)));
            }
        }
        result.Add(P(m - 1));
        return result;
    }

    /// <summary>Quita los códigos de formato de MTEXT y los caracteres especiales (%%c → Ø, %%d → °, %%p → ±).</summary>
    public static string CleanText(string s)
    {
        s = Regex.Replace(s, @"\\[ACcFfHQTWp][^;]*;", "");
        s = Regex.Replace(s, @"\\[LlOoKk]", "");
        s = s.Replace("\\~", " ").Replace("{", "").Replace("}", "").Replace("\\\\", "\\");
        s = Regex.Replace(s, @"\\U\+([0-9A-Fa-f]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
        s = s.Replace("%%c", "Ø").Replace("%%C", "Ø").Replace("%%d", "°").Replace("%%D", "°").Replace("%%p", "±").Replace("%%P", "±").Replace("%%%", "%");
        s = Regex.Replace(s, "%%[uUoO]", "");
        return s.Trim();
    }

    /// <summary>Lee el archivo probando UTF-8 y, si trae caracteres raros, la página de códigos de Windows.</summary>
    public static string ReadFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var utf8 = new UTF8Encoding(false, true);
        try { return utf8.GetString(bytes); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }
}
