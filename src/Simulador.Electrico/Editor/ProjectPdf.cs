using Simulador.Electrico.Engine.Catalog;
using Simulador.Electrico.Engine.Model;
using Simulador.Shared;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Simulador.Electrico.Editor;

/// <summary>
/// PDF del proyecto eléctrico en A3 apaisado: la portada y cada hoja del esquema tal como se ven (sin rejilla), y
/// detrás los informes (índice, aparatos, materiales, bornes y conductores) como tablas.
/// </summary>
internal static class ProjectPdf
{
    private const double Margin = 28;
    private const double RowHeight = 13;
    private const double TextSize = 8.5;

    public static byte[] Build(ElementCatalog catalog, Schematic s, bool sheets = true, IReadOnlyList<ProjectReport>? reports = null, double imageScale = 2.5)
    {
        s.EnsurePages();
        var builder = new PdfDocumentBuilder();
        var regular = builder.AddStandard14Font(Standard14Font.Helvetica);
        var bold = builder.AddStandard14Font(Standard14Font.HelveticaBold);
        var title = string.IsNullOrWhiteSpace(s.Name) ? "Proyecto" : s.Name;

        if (sheets)
            foreach (var p in s.Pages)
            {
                var page = builder.AddPage(PageSize.A3, false);
                var png = SchematicCanvas.RenderPagePng(catalog, s, p.Id, imageScale);
                var w = page.PageSize.Width - 2 * Margin;
                var h = page.PageSize.Height - 2 * Margin;
                var k = Math.Min(w / SchematicCanvas.BaseWidth, h / SchematicCanvas.BaseHeight);
                var iw = SchematicCanvas.BaseWidth * k;
                var ih = SchematicCanvas.BaseHeight * k;
                var x = (page.PageSize.Width - iw) / 2;
                var y = (page.PageSize.Height - ih) / 2;
                page.AddPng(png, new PdfRectangle(x, y, x + iw, y + ih));
            }

        foreach (var table in reports ?? [])
            AddTable(builder, regular, bold, title, table);

        return builder.Build();
    }

    private static void AddTable(PdfDocumentBuilder builder, PdfDocumentBuilder.AddedFont regular, PdfDocumentBuilder.AddedFont bold, string project, ProjectReport table)
    {
        var rows = table.Rows.Count == 0 ? [new[] { "(vacío)" }] : table.Rows;
        var index = 0;
        var part = 0;
        while (index < rows.Count)
        {
            part++;
            var page = builder.AddPage(PageSize.A3, false);
            var pw = page.PageSize.Width;
            var ph = page.PageSize.Height;
            var left = Margin;
            var right = pw - Margin;
            page.DrawRectangle(new PdfPoint(Margin / 2, Margin / 2), pw - Margin, ph - Margin, 0.8);

            var y = ph - Margin - 10;
            Text(page, bold, table.Title + (part > 1 ? " (cont.)" : ""), 15, left, y);
            var head = PdfText.Sanitize(page, regular, project);
            page.AddText(head, 9, new PdfPoint(right - PdfText.Width(page, regular, head, 9), y), regular);
            y -= 16;
            Text(page, regular, table.Description, 9, left, y);
            y -= 18;

            // Columnas repartidas según su ancho relativo.
            var total = table.Widths.Sum();
            var xs = new double[table.Columns.Count + 1];
            xs[0] = left;
            for (var c = 0; c < table.Columns.Count; c++) xs[c + 1] = xs[c] + (right - left) * table.Widths[c] / total;

            page.SetTextAndFillColor(225, 232, 240);
            page.DrawRectangle(new PdfPoint(left, y - 4), right - left, RowHeight + 2, 0, fill: true);
            page.ResetColor();
            for (var c = 0; c < table.Columns.Count; c++) Cell(page, bold, table.Columns[c], xs[c], xs[c + 1], y);
            y -= RowHeight + 2;
            page.DrawLine(new PdfPoint(left, y + RowHeight - 3), new PdfPoint(right, y + RowHeight - 3), 0.6);

            var bottom = Margin + 14;
            var stripe = false;
            while (index < rows.Count && y > bottom)
            {
                var row = rows[index++];
                if (stripe)
                {
                    page.SetTextAndFillColor(245, 247, 250);
                    page.DrawRectangle(new PdfPoint(left, y - 4), right - left, RowHeight, 0, fill: true);
                    page.ResetColor();
                }
                stripe = !stripe;
                for (var c = 0; c < table.Columns.Count && c < row.Length; c++) Cell(page, regular, row[c], xs[c], xs[c + 1], y);
                y -= RowHeight;
            }
            var foot = PdfText.Sanitize(page, regular, $"{table.Rows.Count} filas");
            page.AddText(foot, 8, new PdfPoint(left, Margin), regular);
        }
    }

    private static void Text(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, string text, double size, double x, double y) =>
        page.AddText(PdfText.Sanitize(page, font, text), size, new PdfPoint(x, y), font);

    private static void Cell(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, string text, double x0, double x1, double y)
    {
        var t = PdfText.Fit(page, font, PdfText.Sanitize(page, font, text), TextSize, x1 - x0 - 6);
        if (t.Length > 0) page.AddText(t, TextSize, new PdfPoint(x0 + 3, y), font);
    }
}
