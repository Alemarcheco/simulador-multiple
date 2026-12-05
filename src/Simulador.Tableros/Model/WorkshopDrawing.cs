using System.Globalization;
using System.Text.RegularExpressions;

namespace Simulador.Tableros.Model;

/// <summary>Capas del plano de taller (se respetan en el DXF).</summary>
public enum DrawLayer { Contorno, Taladros, Aparatos, Cotas, Texto, Marco }

/// <summary>Elementos sueltos de un plano de taller, en mm de la hoja (origen arriba a la izquierda, Y hacia abajo).</summary>
public abstract record DrawPrim(DrawLayer Layer);
public sealed record DrawLine(double X1, double Y1, double X2, double Y2, DrawLayer Layer, double Weight = 0.25, bool Dashed = false) : DrawPrim(Layer);
public sealed record DrawCircle(double Cx, double Cy, double R, DrawLayer Layer, double Weight = 0.35) : DrawPrim(Layer);
public enum TextAlign { Left, Center, Right }
public sealed record DrawText(double X, double Y, double Size, string Text, DrawLayer Layer = DrawLayer.Texto, TextAlign Align = TextAlign.Left, bool Bold = false) : DrawPrim(Layer);

/// <summary>Una hoja A3 apaisada del plano de taller.</summary>
public sealed class WorkshopSheet
{
    public const double Width = 420;
    public const double Height = 297;

    public string Title { get; init; } = "";
    public List<DrawPrim> Items { get; } = [];
    /// <summary>Taladros y recortes de la hoja, por si se quieren listar aparte.</summary>
    public List<Cutout> Cutouts { get; } = [];
}

/// <summary>Un taladro o recorte: centro medido desde la esquina superior izquierda de la pieza.</summary>
public sealed record Cutout(string Tag, string What, double Cx, double Cy, double Diameter, double W, double H, bool Approximate)
{
    public bool Round => Diameter > 0;
    public string SizeText => Round ? $"Ø{Fmt(Diameter)}" : $"{Fmt(W)}×{Fmt(H)}";
    internal static string Fmt(double v) => v.ToString(Math.Abs(v - Math.Round(v)) < 0.05 ? "0" : "0.#", CultureInfo.GetCultureInfo("es-ES"));
}

/// <summary>
/// Plano de taller del tablero: vistas acotadas de la envolvente, la placa de montaje (carriles y canaletas con su
/// corte), la puerta y las caras con los taladros y recortes de cada aparato, sobre hojas A3 con cajetín.
/// Todo en mm; las medidas de recorte son las habituales de cada tipo de aparato (Ø22,5 para mandos de 22 mm,
/// 68×68 para instrumentos de 72×72…) y se marcan como aproximadas cuando hay que confirmarlas en la ficha.
/// </summary>
public static class WorkshopDrawing
{
    private const double M = 10;                     // margen de la hoja
    private const double TitleH = 28;                // alto del cajetín
    private const double TableW = 128;               // ancho de la tabla de taladros a la derecha
    private static readonly double[] Scales = [1, 2, 2.5, 5, 10, 15, 20, 25, 50];

    public static List<WorkshopSheet> Build(PanelDocument doc)
    {
        var sheets = new List<WorkshopSheet> { EnclosureSheet(doc), PlateSheet(doc, false) };
        if (doc.Enclosure.DoubleFront) sheets.Add(PlateSheet(doc, true));
        sheets.Add(DoorSheet(doc, false));
        if (doc.Enclosure.DoubleFront) sheets.Add(DoorSheet(doc, true));
        if (doc.Devices.Any(d => d.Location.IsWall())) sheets.Add(FacesSheet(doc));
        for (var i = 0; i < sheets.Count; i++) Frame(sheets[i], doc, i + 1, sheets.Count);
        return sheets;
    }

    // ------------------------------------------------------------------ hojas

    private static WorkshopSheet EnclosureSheet(PanelDocument doc)
    {
        var e = doc.Enclosure;
        var s = new WorkshopSheet { Title = "Envolvente: vistas generales" };
        var plinth = e.Plinth ? 100 : 0;
        var totalH = e.Height + plinth;
        // Alzado, perfil y planta, con 40 mm de hoja entre vistas para las cotas.
        var area = (x0: M + 20, y0: M + 20, w: WorkshopSheet.Width - 2 * M - 40, h: WorkshopSheet.Height - 2 * M - TitleH - 40);
        var scale = PickScale((e.Width + e.Depth) * 1.0, totalH + e.Depth, area.w - 60, area.h - 50);
        double Sc(double v) => v / scale;

        var fx = area.x0 + 10;
        var fy = area.y0 + Sc(e.Depth) + 30;
        // Alzado (frente).
        Rect(s, fx, fy, Sc(e.Width), Sc(e.Height), DrawLayer.Contorno, 0.5);
        if (plinth > 0) Rect(s, fx, fy + Sc(e.Height), Sc(e.Width), Sc(plinth), DrawLayer.Contorno, 0.35);
        if (e.Doors > 1) s.Items.Add(new DrawLine(fx + Sc(e.Width) / 2, fy, fx + Sc(e.Width) / 2, fy + Sc(e.Height), DrawLayer.Contorno, 0.25));
        HDim(s, fx, fx + Sc(e.Width), fy + Sc(totalH) + 8, e.Width);
        VDim(s, fy, fy + Sc(e.Height), fx - 8, e.Height);
        if (plinth > 0) VDim(s, fy + Sc(e.Height), fy + Sc(totalH), fx - 8, plinth);
        Label(s, fx + Sc(e.Width) / 2, fy + Sc(totalH) + 18, "Alzado (frente)");

        // Perfil (lateral derecho).
        var px = fx + Sc(e.Width) + 30;
        Rect(s, px, fy, Sc(e.Depth), Sc(e.Height), DrawLayer.Contorno, 0.5);
        if (plinth > 0) Rect(s, px, fy + Sc(e.Height), Sc(e.Depth), Sc(plinth), DrawLayer.Contorno, 0.35);
        if (e.DoubleFront) s.Items.Add(new DrawLine(px + Sc(e.Depth) / 2, fy, px + Sc(e.Depth) / 2, fy + Sc(e.Height), DrawLayer.Contorno, 0.18, true));
        HDim(s, px, px + Sc(e.Depth), fy + Sc(totalH) + 8, e.Depth);
        Label(s, px + Sc(e.Depth) / 2, fy + Sc(totalH) + 18, "Perfil (lateral derecho)");

        // Planta (techo), encima del alzado.
        var ty = fy - Sc(e.Depth) - 16;
        Rect(s, fx, ty, Sc(e.Width), Sc(e.Depth), DrawLayer.Contorno, 0.5);
        Label(s, fx + Sc(e.Width) / 2, ty - 4, "Planta (techo, frente abajo)");
        VDim(s, ty, ty + Sc(e.Depth), fx - 8, e.Depth);

        // Datos.
        var tx = px + Sc(e.Depth) + 30;
        var lines = new List<string>
        {
            Enclosure.KindName(e.Kind) + (e.Brand is null ? "" : $" · {e.Brand} {e.Reference}"),
            $"Medidas: {Cutout.Fmt(e.Width)} × {Cutout.Fmt(e.Height)} × {Cutout.Fmt(e.Depth)} mm (ancho × alto × fondo)",
            $"Placa de montaje: {Cutout.Fmt(e.PlateWidth)} × {Cutout.Fmt(e.PlateHeight)} mm",
            $"Grado de protección: {e.Ip}",
            e.Doors > 1 ? "Dos hojas de puerta" : "Una hoja de puerta",
        };
        if (e.DoubleFront) lines.Add("Doble frente: placa delante y detrás");
        if (plinth > 0) lines.Add("Zócalo de 100 mm");
        var y = area.y0 + 4;
        foreach (var l in lines) { s.Items.Add(new DrawText(Math.Min(tx, WorkshopSheet.Width - M - 150), y, 3.2, l)); y += 6; }
        ScaleNote(s, scale);
        return s;
    }

    private static WorkshopSheet PlateSheet(PanelDocument doc, bool rear)
    {
        var e = doc.Enclosure;
        var s = new WorkshopSheet { Title = rear ? "Placa de montaje trasera: carriles y canaletas" : "Placa de montaje: carriles y canaletas" };
        var (x0, y0, w, h) = DrawArea();
        var scale = PickScale(e.PlateWidth, e.PlateHeight, w - 30, h - 30);
        double Sc(double v) => v / scale;
        var ox = x0 + 18;
        var oy = y0 + 6;
        Rect(s, ox, oy, Sc(e.PlateWidth), Sc(e.PlateHeight), DrawLayer.Contorno, 0.5);
        HDim(s, ox, ox + Sc(e.PlateWidth), oy + Sc(e.PlateHeight) + 8, e.PlateWidth);
        VDim(s, oy, oy + Sc(e.PlateHeight), ox - 8, e.PlateHeight);

        var rows = new List<string[]>();
        var n = 0;
        foreach (var r in doc.RailsOf(rear).OrderBy(r => r.Y).ThenBy(r => r.X))
        {
            n++;
            Rect(s, ox + Sc(r.X), oy + Sc(r.Y), Sc(r.Length), Sc(35), DrawLayer.Aparatos, 0.3);
            s.Items.Add(new DrawLine(ox + Sc(r.X), oy + Sc(r.Y + 17.5), ox + Sc(r.X + r.Length), oy + Sc(r.Y + 17.5), DrawLayer.Cotas, 0.13, true));
            s.Items.Add(new DrawText(ox + Sc(r.X) + 1, oy + Sc(r.Y) - 0.8, 2.2, $"C{n}", DrawLayer.Texto));
            rows.Add([$"C{n}", "Carril DIN 35", Cutout.Fmt(r.Length), Cutout.Fmt(r.X), Cutout.Fmt(r.Y + 17.5)]);
        }
        n = 0;
        foreach (var k in doc.DuctsOf(rear).OrderBy(k => k.Vertical).ThenBy(k => k.Y).ThenBy(k => k.X))
        {
            n++;
            Rect(s, ox + Sc(k.X), oy + Sc(k.Y), Sc(k.W), Sc(k.H), DrawLayer.Aparatos, 0.3);
            s.Items.Add(new DrawText(ox + Sc(k.CenterX), oy + Sc(k.CenterY) + 1, 2.2, $"K{n}", DrawLayer.Texto, TextAlign.Center));
            rows.Add([$"K{n}", $"Canaleta {k.SizeText}", Cutout.Fmt(k.Length), Cutout.Fmt(k.X), Cutout.Fmt(k.Y)]);
        }
        foreach (var d in doc.PlateOf(rear))
        {
            Rect(s, ox + Sc(d.X), oy + Sc(d.Y), Sc(d.Width), Sc(d.Height), DrawLayer.Aparatos, 0.13, dashed: true);
            if (Sc(d.Width) > 6) s.Items.Add(new DrawText(ox + Sc(d.X + d.Width / 2), oy + Sc(d.Y + d.Height / 2) + 0.8, 1.8, d.Tag, DrawLayer.Texto, TextAlign.Center));
            if (!d.OnRail)
            {
                // Fijación directa a la placa: se marca el centro para trazar los taladros con la ficha del aparato.
                Cross(s, ox + Sc(d.X + d.Width / 2), oy + Sc(d.Y + d.Height / 2), 2);
                rows.Add([d.Tag, $"Fijación directa ({Cutout.Fmt(d.Width)}×{Cutout.Fmt(d.Height)})", "", Cutout.Fmt(d.X + d.Width / 2), Cutout.Fmt(d.Y + d.Height / 2)]);
            }
        }
        Table(s, "Corte y posición (mm desde la esquina superior izquierda de la placa)",
            ["Ref.", "Pieza", "Largo", "X", "Y"], [14, 58, 18, 18, 18], rows);
        s.Items.Add(new DrawText(x0, WorkshopSheet.Height - M - TitleH - 4, 2.4,
            "Carriles: Y al eje del carril. Canaletas: X, Y a la esquina superior izquierda. Fijación directa: X, Y al centro del aparato (taladros según su ficha). Aparatos en discontinua, solo como referencia.", DrawLayer.Texto));
        ScaleNote(s, scale);
        return s;
    }

    private static WorkshopSheet DoorSheet(PanelDocument doc, bool rear)
    {
        var e = doc.Enclosure;
        var s = new WorkshopSheet { Title = rear ? "Puerta trasera: taladros y recortes (vista desde fuera)" : "Puerta: taladros y recortes (vista desde fuera)" };
        var (x0, y0, w, h) = DrawArea();
        var scale = PickScale(e.Width, e.Height, w - 40, h - 30);
        double Sc(double v) => v / scale;
        var ox = x0 + 26;
        var oy = y0 + 6;
        Rect(s, ox, oy, Sc(e.Width), Sc(e.Height), DrawLayer.Contorno, 0.5);
        if (e.Doors > 1) s.Items.Add(new DrawLine(ox + Sc(e.Width / 2), oy, ox + Sc(e.Width / 2), oy + Sc(e.Height), DrawLayer.Contorno, 0.35));
        HDim(s, ox, ox + Sc(e.Width), oy + Sc(e.Height) + 8, e.Width);
        VDim(s, oy, oy + Sc(e.Height), ox - 8, e.Height);

        var cuts = doc.DoorOf(rear).OrderBy(d => d.Y).ThenBy(d => d.X).Select(CutoutFor).ToList();
        DrawCutouts(s, cuts, ox, oy, scale, e.Width, e.Height);
        s.Cutouts.AddRange(cuts);
        CutoutTable(s, cuts, "Taladros y recortes (centro, mm desde la esquina superior izquierda de la puerta)");
        ScaleNote(s, scale);
        return s;
    }

    private static WorkshopSheet FacesSheet(PanelDocument doc)
    {
        var e = doc.Enclosure;
        var s = new WorkshopSheet { Title = "Techo, suelo y laterales: taladros y recortes (vista desde fuera)" };
        var (x0, y0, w, h) = DrawArea();
        DeviceLocation[] faces = [DeviceLocation.Roof, DeviceLocation.Floor, DeviceLocation.LeftSide, DeviceLocation.RightSide];
        var used = faces.Where(f => doc.Devices.Any(d => d.Location == f)).ToList();
        // Techo y suelo en una columna; laterales al lado.
        var colW = e.Width + (used.Any(f => f is DeviceLocation.LeftSide or DeviceLocation.RightSide) ? 2 * e.Depth + 60 : 0);
        var rowH = Math.Max(2 * e.Depth + 60, used.Any(f => f is DeviceLocation.LeftSide or DeviceLocation.RightSide) ? e.Height : 0);
        var scale = PickScale(colW, rowH, w - 40, h - 40);
        double Sc(double v) => v / scale;
        var all = new List<Cutout>();
        var x = x0 + 22;
        var yTop = y0 + 8;
        double yCol = yTop;
        foreach (var f in used.Where(f => f is DeviceLocation.Roof or DeviceLocation.Floor))
        {
            DrawFace(f, x, yCol);
            yCol += Sc(e.Depth) + 22;
        }
        var sx = x + Sc(e.Width) + 24;
        foreach (var f in used.Where(f => f is DeviceLocation.LeftSide or DeviceLocation.RightSide))
        {
            DrawFace(f, sx, yTop);
            sx += Sc(e.Depth) + 24;
        }
        s.Cutouts.AddRange(all);
        CutoutTable(s, all, "Taladros y recortes por cara (centro, mm desde la esquina superior izquierda de la cara)");
        ScaleNote(s, scale);
        return s;

        void DrawFace(DeviceLocation f, double fx, double fy)
        {
            var (fw, fh) = f.FaceSize(e);
            Rect(s, fx, fy, Sc(fw), Sc(fh), DrawLayer.Contorno, 0.5);
            HDim(s, fx, fx + Sc(fw), fy + Sc(fh) + 7, fw);
            VDim(s, fy, fy + Sc(fh), fx - 7, fh);
            Label(s, fx + Sc(fw) / 2, fy - 2.5, f.Name());
            var cuts = doc.Devices.Where(d => d.Location == f).OrderBy(d => d.Y).ThenBy(d => d.X)
                .Select(d => CutoutFor(d) with { Tag = $"{ShortFace(f)}·{d.Tag}" }).ToList();
            DrawCutouts(s, cuts, fx, fy, scale, fw, fh, dims: false);
            all.AddRange(cuts);
        }
    }

    private static string ShortFace(DeviceLocation f) => f switch
    {
        DeviceLocation.Roof => "T",
        DeviceLocation.Floor => "S",
        DeviceLocation.LeftSide => "LI",
        _ => "LD",
    };

    // ------------------------------------------------------------------ recortes

    private static readonly Regex Thread = new(@"\bM\s?(\d{2})\b", RegexOptions.IgnoreCase);

    /// <summary>Taladro o recorte que necesita un aparato de puerta o de cara, con las medidas habituales de su tipo.</summary>
    public static Cutout CutoutFor(PanelDevice d)
    {
        var cx = d.X + d.Width / 2;
        var cy = d.Y + d.Height / 2;
        var kind = d.Kind.ToLowerInvariant();
        switch (kind)
        {
            case "pulsador" or "selector" or "piloto" or "seta":
                return new Cutout(d.Tag, KindText(d), cx, cy, 22.5, 0, 0, false);
            case "instrumento" when Math.Abs(d.Width - 72) < 1 && Math.Abs(d.Height - 72) < 1:
                return new Cutout(d.Tag, KindText(d), cx, cy, 0, 68, 68, false);
            case "instrumento" when Math.Abs(d.Width - 96) < 1 && Math.Abs(d.Height - 96) < 1:
                return new Cutout(d.Tag, KindText(d), cx, cy, 0, 92, 92, false);
            case "prensaestopas":
                var m = Thread.Match($"{d.Reference} {d.Description}");
                var thread = m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : Math.Round(d.Width / 1.16 / 1.2);
                return new Cutout(d.Tag, KindText(d), cx, cy, thread + 0.5, 0, 0, !m.Success);
        }
        // Resto (ventiladores, filtros, pantallas, controladores…): recorte rectangular algo menor que el frente.
        var margin = kind is "ventilador" or "filtro_salida" ? 12 : 5;
        return new Cutout(d.Tag, KindText(d), cx, cy, 0, Math.Max(5, d.Width - 2 * margin), Math.Max(5, d.Height - 2 * margin), true);
    }

    private static string KindText(PanelDevice d)
    {
        var t = DeviceLibrary.All.FirstOrDefault(m => m.Kind == d.Kind)?.Name ?? d.Kind;
        return string.IsNullOrWhiteSpace(d.Reference) ? t : $"{t} ({d.Reference})";
    }

    private static void DrawCutouts(WorkshopSheet s, List<Cutout> cuts, double ox, double oy, double scale, double partW, double partH, bool dims = true)
    {
        double Sc(double v) => v / scale;
        foreach (var c in cuts)
        {
            var x = ox + Sc(c.Cx);
            var y = oy + Sc(c.Cy);
            if (c.Round) s.Items.Add(new DrawCircle(x, y, Math.Max(0.6, Sc(c.Diameter / 2)), DrawLayer.Taladros));
            else Rect(s, x - Sc(c.W / 2), y - Sc(c.H / 2), Sc(c.W), Sc(c.H), DrawLayer.Taladros, 0.35);
            Cross(s, x, y, Math.Max(1.5, Sc(Math.Max(c.Diameter, Math.Max(c.W, c.H)) / 2) + 1.2));
            s.Items.Add(new DrawText(x + 1.2, y - Math.Max(1.6, Sc(Math.Max(c.Diameter, c.H) / 2)) - 0.6, 2, c.Tag, DrawLayer.Texto));
        }
        if (!dims || cuts.Count == 0) return;
        // Cotas acumuladas desde el borde: una fila arriba con las X y una columna a la derecha con las Y distintas.
        var xs = cuts.Select(c => Math.Round(c.Cx, 1)).Distinct().OrderBy(v => v).ToList();
        var ys = cuts.Select(c => Math.Round(c.Cy, 1)).Distinct().OrderBy(v => v).ToList();
        var top = oy - 4;
        foreach (var v in xs)
        {
            s.Items.Add(new DrawLine(ox + Sc(v), oy, ox + Sc(v), top, DrawLayer.Cotas, 0.13));
            s.Items.Add(new DrawText(ox + Sc(v), top - 0.8, 1.9, Cutout.Fmt(v), DrawLayer.Cotas, TextAlign.Center));
        }
        var right = ox + Sc(partW) + 4;
        foreach (var v in ys)
        {
            s.Items.Add(new DrawLine(ox + Sc(partW), oy + Sc(v), right, oy + Sc(v), DrawLayer.Cotas, 0.13));
            s.Items.Add(new DrawText(right + 0.8, oy + Sc(v) + 0.7, 1.9, Cutout.Fmt(v), DrawLayer.Cotas));
        }
    }

    private static void CutoutTable(WorkshopSheet s, List<Cutout> cuts, string title)
    {
        var rows = cuts.Select(c => new[] { c.Tag, c.SizeText + (c.Approximate ? " *" : ""), Cutout.Fmt(c.Cx), Cutout.Fmt(c.Cy), c.What }).ToList();
        Table(s, title, ["Ref.", "Medida", "X", "Y", "Aparato"], [16, 20, 14, 14, 62], rows);
        if (cuts.Any(c => c.Approximate))
            s.Items.Add(new DrawText(WorkshopSheet.Width - M - TableW, WorkshopSheet.Height - M - TitleH - 4, 2.2,
                "* Medida habitual del tipo de aparato: confirmarla en la ficha del fabricante.", DrawLayer.Texto));
    }

    // ------------------------------------------------------------------ dibujo básico

    private static (double x0, double y0, double w, double h) DrawArea() =>
        (M + 6, M + 14, WorkshopSheet.Width - 2 * M - TableW - 14, WorkshopSheet.Height - 2 * M - TitleH - 22);

    /// <summary>Escala normalizada (1:n) con la que la pieza cabe en el hueco.</summary>
    private static double PickScale(double w, double h, double availW, double availH)
    {
        var need = Math.Max(w / Math.Max(1, availW), h / Math.Max(1, availH));
        foreach (var sc in Scales) if (sc >= need) return sc;
        return Math.Ceiling(need / 10) * 10;
    }

    private static void ScaleNote(WorkshopSheet s, double scale) =>
        s.Items.Add(new DrawText(M + 6, M + 7, 3, $"Escala 1:{Cutout.Fmt(scale)} (A3)  ·  medidas en mm", DrawLayer.Texto));

    private static void Rect(WorkshopSheet s, double x, double y, double w, double h, DrawLayer layer, double weight, bool dashed = false)
    {
        s.Items.Add(new DrawLine(x, y, x + w, y, layer, weight, dashed));
        s.Items.Add(new DrawLine(x + w, y, x + w, y + h, layer, weight, dashed));
        s.Items.Add(new DrawLine(x + w, y + h, x, y + h, layer, weight, dashed));
        s.Items.Add(new DrawLine(x, y + h, x, y, layer, weight, dashed));
    }

    private static void Cross(WorkshopSheet s, double x, double y, double r)
    {
        s.Items.Add(new DrawLine(x - r, y, x + r, y, DrawLayer.Cotas, 0.13));
        s.Items.Add(new DrawLine(x, y - r, x, y + r, DrawLayer.Cotas, 0.13));
    }

    private static void Label(WorkshopSheet s, double cx, double y, string text) =>
        s.Items.Add(new DrawText(cx, y, 3, text, DrawLayer.Texto, TextAlign.Center, true));

    private static void HDim(WorkshopSheet s, double x1, double x2, double y, double value)
    {
        s.Items.Add(new DrawLine(x1, y, x2, y, DrawLayer.Cotas, 0.18));
        s.Items.Add(new DrawLine(x1, y - 2, x1, y + 2, DrawLayer.Cotas, 0.18));
        s.Items.Add(new DrawLine(x2, y - 2, x2, y + 2, DrawLayer.Cotas, 0.18));
        Arrow(s, x1, y, 1, 0); Arrow(s, x2, y, -1, 0);
        s.Items.Add(new DrawText((x1 + x2) / 2, y - 1, 2.6, Cutout.Fmt(value), DrawLayer.Cotas, TextAlign.Center));
    }

    private static void VDim(WorkshopSheet s, double y1, double y2, double x, double value)
    {
        s.Items.Add(new DrawLine(x, y1, x, y2, DrawLayer.Cotas, 0.18));
        s.Items.Add(new DrawLine(x - 2, y1, x + 2, y1, DrawLayer.Cotas, 0.18));
        s.Items.Add(new DrawLine(x - 2, y2, x + 2, y2, DrawLayer.Cotas, 0.18));
        Arrow(s, x, y1, 0, 1); Arrow(s, x, y2, 0, -1);
        s.Items.Add(new DrawText(x - 1.2, (y1 + y2) / 2 + 1, 2.6, Cutout.Fmt(value), DrawLayer.Cotas, TextAlign.Right));
    }

    private static void Arrow(WorkshopSheet s, double x, double y, double dx, double dy)
    {
        const double L = 2.2, Wd = 0.8;
        var bx = x + dx * L;
        var by = y + dy * L;
        s.Items.Add(new DrawLine(x, y, bx - dy * Wd, by + dx * Wd, DrawLayer.Cotas, 0.18));
        s.Items.Add(new DrawLine(x, y, bx + dy * Wd, by - dx * Wd, DrawLayer.Cotas, 0.18));
    }

    private static void Table(WorkshopSheet s, string title, string[] header, double[] widths, List<string[]> rows)
    {
        var x0 = WorkshopSheet.Width - M - TableW;
        var y = M + 14.0;
        var title1 = new DrawText(x0, y, 2.6, title, DrawLayer.Texto, TextAlign.Left, true);
        s.Items.Add(title1);
        y += 3;
        var scale = TableW / widths.Sum();
        const double rowH = 5;
        var maxRows = (int)((WorkshopSheet.Height - M - TitleH - 10 - y) / rowH) - 1;
        void Row(string[] cells, bool bold)
        {
            var x = x0;
            for (var i = 0; i < widths.Length; i++)
            {
                var cw = widths[i] * scale;
                var text = i < cells.Length ? cells[i] : "";
                var max = Math.Max(3, (int)(cw / 1.25));
                if (text.Length > max) text = text[..(max - 1)] + "…";
                s.Items.Add(new DrawText(x + 0.8, y + 3.6, 2.2, text, DrawLayer.Texto, TextAlign.Left, bold));
                x += cw;
            }
            s.Items.Add(new DrawLine(x0, y + rowH, x0 + TableW, y + rowH, DrawLayer.Marco, 0.13));
            y += rowH;
        }
        var top = y;
        s.Items.Add(new DrawLine(x0, y, x0 + TableW, y, DrawLayer.Marco, 0.25));
        Row(header, true);
        if (rows.Count == 0) Row(["—", "Sin taladros ni recortes en esta pieza", "", "", ""], false);
        foreach (var r in rows.Take(maxRows)) Row(r, false);
        if (rows.Count > maxRows) Row(["…", $"y {rows.Count - maxRows} más (ver DXF)", "", "", ""], false);
        var xx = x0;
        foreach (var wd in widths) { s.Items.Add(new DrawLine(xx, top, xx, y, DrawLayer.Marco, 0.13)); xx += wd * scale; }
        s.Items.Add(new DrawLine(x0 + TableW, top, x0 + TableW, y, DrawLayer.Marco, 0.13));
    }

    /// <summary>Marco de la hoja y cajetín.</summary>
    private static void Frame(WorkshopSheet s, PanelDocument doc, int n, int total)
    {
        const double W = WorkshopSheet.Width, H = WorkshopSheet.Height;
        Rect(s, M, M, W - 2 * M, H - 2 * M, DrawLayer.Marco, 0.5);
        var ty = H - M - TitleH;
        s.Items.Add(new DrawLine(M, ty, W - M, ty, DrawLayer.Marco, 0.5));
        double[] cols = [0, 150, 300, 360, W - 2 * M];
        for (var i = 1; i < cols.Length - 1; i++) s.Items.Add(new DrawLine(M + cols[i], ty, M + cols[i], H - M, DrawLayer.Marco, 0.25));
        void Cell(int i, string caption, string main, string sub)
        {
            var x = M + cols[i] + 2;
            s.Items.Add(new DrawText(x, ty + 4, 2, caption, DrawLayer.Marco));
            s.Items.Add(new DrawText(x, ty + 12, 4, main, DrawLayer.Marco, TextAlign.Left, true));
            if (sub.Length > 0) s.Items.Add(new DrawText(x, ty + 20, 2.6, sub, DrawLayer.Marco));
        }
        var e = doc.Enclosure;
        Cell(0, "Tablero", Clip(doc.Name, 58), Clip(doc.Description, 90));
        Cell(1, "Hoja", Clip(s.Title, 58), $"{Cutout.Fmt(e.Width)}×{Cutout.Fmt(e.Height)}×{Cutout.Fmt(e.Depth)} mm · {e.Ip}");
        Cell(2, "Fecha", DateTime.Today.ToString("dd/MM/yyyy"), "Plano de taller");
        Cell(3, "Hoja nº", $"{n} / {total}", "A3");
    }

    private static string Clip(string s, int max) => string.IsNullOrEmpty(s) || s.Length <= max ? s ?? "" : s[..(max - 1)] + "…";
}
