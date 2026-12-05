using System.Globalization;
using System.Text;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Simulador.Tableros.Model;

/// <summary>Guarda el plano de taller en PDF (una hoja A3 por página) y en DXF (todas las hojas una al lado de otra).</summary>
public static class WorkshopExport
{
    private const double Pt = 72 / 25.4;

    public static byte[] ToPdf(IReadOnlyList<WorkshopSheet> sheets)
    {
        var builder = new PdfDocumentBuilder();
        var regular = builder.AddStandard14Font(Standard14Font.Helvetica);
        var bold = builder.AddStandard14Font(Standard14Font.HelveticaBold);
        foreach (var sheet in sheets)
        {
            var page = builder.AddPage(WorkshopSheet.Width * Pt, WorkshopSheet.Height * Pt);
            PdfPoint P(double x, double y) => new(x * Pt, (WorkshopSheet.Height - y) * Pt);
            foreach (var item in sheet.Items)
            {
                switch (item)
                {
                    case DrawLine l when l.Dashed:
                        // PdfPig no tiene trazo discontinuo: se parte la línea en trazos de 2 mm.
                        var len = Math.Sqrt(Math.Pow(l.X2 - l.X1, 2) + Math.Pow(l.Y2 - l.Y1, 2));
                        var steps = Math.Max(1, (int)(len / 2));
                        for (var i = 0; i < steps; i += 2)
                        {
                            var t0 = (double)i / steps;
                            var t1 = Math.Min(1, (double)(i + 1) / steps);
                            page.DrawLine(P(l.X1 + (l.X2 - l.X1) * t0, l.Y1 + (l.Y2 - l.Y1) * t0), P(l.X1 + (l.X2 - l.X1) * t1, l.Y1 + (l.Y2 - l.Y1) * t1), l.Weight * Pt);
                        }
                        break;
                    case DrawLine l:
                        page.DrawLine(P(l.X1, l.Y1), P(l.X2, l.Y2), l.Weight * Pt);
                        break;
                    case DrawCircle c:
                        page.DrawCircle(P(c.Cx - c.R, c.Cy + c.R), 2 * c.R * Pt, c.Weight * Pt);
                        break;
                    case DrawText t when !string.IsNullOrEmpty(t.Text):
                        var font = t.Bold ? bold : regular;
                        var text = Sanitize(page, font, t.Text);
                        var size = t.Size * Pt;
                        var origin = P(t.X, t.Y);
                        if (t.Align != TextAlign.Left)
                        {
                            var letters = page.MeasureText(text, size, origin, font);
                            var width = letters.Count == 0 ? 0 : letters[^1].GlyphRectangle.Right - letters[0].GlyphRectangle.Left;
                            origin = new PdfPoint(origin.X - (t.Align == TextAlign.Center ? width / 2 : width), origin.Y);
                        }
                        page.AddText(text, size, origin, font);
                        break;
                }
            }
        }
        return builder.Build();
    }

    private static readonly Dictionary<(object, char), bool> Supported = [];

    /// <summary>
    /// Las fuentes estándar de PDF no traen todos los signos: los que faltan se cambian por equivalentes (× → x,
    /// Ø → diámetro escrito como «D», acentos → sin acento) para que el PDF se pueda escribir siempre.
    /// </summary>
    private static string Sanitize(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (Has(ch)) { sb.Append(ch); continue; }
            var alt = ch switch
            {
                '×' => "x", 'Ø' or 'ø' => "D", '…' => "...", '·' => "-", '–' or '—' => "-", '≤' => "<=", '≥' => ">=", 'º' or '°' => "o",
                _ => new string(ch.ToString().Normalize(NormalizationForm.FormD).Where(c => c < 128).ToArray()),
            };
            foreach (var c in alt) sb.Append(Has(c) ? c : '?');
        }
        return sb.ToString();

        bool Has(char c)
        {
            if (c < 128) return true;
            lock (Supported)
            {
                if (Supported.TryGetValue((font, c), out var ok)) return ok;
                try { page.MeasureText(c.ToString(), 10, new PdfPoint(0, 0), font); ok = true; }
                catch { ok = false; }
                Supported[(font, c)] = ok;
                return ok;
            }
        }
    }

    /// <summary>DXF R12 en mm. Cada hoja se coloca a la derecha de la anterior; capas por tipo de línea.</summary>
    public static string ToDxf(IReadOnlyList<WorkshopSheet> sheets)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        void G(int code, string value) => sb.Append(code).Append('\n').Append(value).Append('\n');
        void N(int code, double v) => G(code, v.ToString("0.###", inv));

        G(0, "SECTION"); G(2, "HEADER");
        G(9, "$ACADVER"); G(1, "AC1009");
        G(9, "$INSUNITS"); G(70, "4");
        G(0, "ENDSEC");
        G(0, "SECTION"); G(2, "TABLES");
        G(0, "TABLE"); G(2, "LTYPE"); G(70, "2");
        G(0, "LTYPE"); G(2, "CONTINUOUS"); G(70, "0"); G(3, "Solid line"); G(72, "65"); G(73, "0"); N(40, 0);
        G(0, "LTYPE"); G(2, "DASHED"); G(70, "0"); G(3, "__ __ __"); G(72, "65"); G(73, "2"); N(40, 3); N(49, 2); N(49, -1);
        G(0, "ENDTAB");
        var layers = Enum.GetValues<DrawLayer>();
        int[] colors = [7, 1, 8, 3, 7, 5];
        G(0, "TABLE"); G(2, "LAYER"); G(70, layers.Length.ToString(inv));
        for (var i = 0; i < layers.Length; i++)
        {
            G(0, "LAYER"); G(2, layers[i].ToString().ToUpperInvariant()); G(70, "0"); G(62, colors[i].ToString(inv)); G(6, "CONTINUOUS");
        }
        G(0, "ENDTAB");
        G(0, "ENDSEC");

        G(0, "SECTION"); G(2, "ENTITIES");
        for (var si = 0; si < sheets.Count; si++)
        {
            var dx = si * (WorkshopSheet.Width + 40);
            double X(double x) => dx + x;
            double Y(double y) => WorkshopSheet.Height - y;
            foreach (var item in sheets[si].Items)
            {
                var layer = item.Layer.ToString().ToUpperInvariant();
                switch (item)
                {
                    case DrawLine l:
                        G(0, "LINE"); G(8, layer); if (l.Dashed) G(6, "DASHED");
                        N(10, X(l.X1)); N(20, Y(l.Y1)); N(30, 0); N(11, X(l.X2)); N(21, Y(l.Y2)); N(31, 0);
                        break;
                    case DrawCircle c:
                        G(0, "CIRCLE"); G(8, layer); N(10, X(c.Cx)); N(20, Y(c.Cy)); N(30, 0); N(40, c.R);
                        break;
                    case DrawText t when !string.IsNullOrEmpty(t.Text):
                        G(0, "TEXT"); G(8, layer); N(10, X(t.X)); N(20, Y(t.Y)); N(30, 0); N(40, t.Size * 0.72); G(1, t.Text);
                        if (t.Align != TextAlign.Left)
                        {
                            G(72, t.Align == TextAlign.Center ? "1" : "2");
                            N(11, X(t.X)); N(21, Y(t.Y)); N(31, 0);
                        }
                        break;
                }
            }
        }
        G(0, "ENDSEC");
        G(0, "EOF");
        return sb.ToString();
    }
}
