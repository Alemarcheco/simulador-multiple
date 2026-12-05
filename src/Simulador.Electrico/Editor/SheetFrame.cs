using Avalonia;
using Avalonia.Media;
using Simulador.Electrico.Engine.Model;
using static Simulador.Electrico.Editor.SymbolPainter;

namespace Simulador.Electrico.Editor;

/// <summary>
/// Marco de las hojas del proyecto eléctrico: columnas numeradas arriba, filas con letra a la izquierda, cajetín
/// con los datos del proyecto abajo, y la portada.
/// </summary>
internal static class SheetFrame
{
    /// <summary>Ancho de cada columna del marco, en unidades de rejilla.</summary>
    public const int ColumnWidth = Engine.Model.CrossReferences.ColumnWidth;
    /// <summary>Alto de cada fila del marco, en unidades de rejilla.</summary>
    public const int RowHeight = 10;

    private static readonly IPen Border = new Pen(Ink, 1.4);
    private static readonly IPen Thin = new Pen(Ink, 0.8);
    private static readonly IBrush Header = new SolidColorBrush(Color.Parse("#F3F6FA"));

    /// <summary>Columna (1, 2, 3…) en la que cae una posición X de la hoja.</summary>
    public static int ColumnOf(double gridX) => (int)Math.Floor(gridX / ColumnWidth) + 1;

    /// <summary>Fila (A, B, C…) en la que cae una posición Y de la hoja.</summary>
    public static char RowOf(double gridY) => (char)('A' + Math.Clamp((int)Math.Floor(gridY / RowHeight), 0, 25));

    /// <summary>
    /// Dibuja el marco de una hoja de esquema. <paramref name="topLeft"/> y <paramref name="drawBottomRight"/> limitan la
    /// zona de dibujo; el cajetín va de ahí hasta <paramref name="sheetBottomRight"/>.
    /// </summary>
    public static void DrawFrame(DrawingContext dc, Schematic s, Guid pageId, Point topLeft, Point drawBottomRight, Point sheetBottomRight)
    {
        var w = drawBottomRight.X - topLeft.X;
        var h = drawBottomRight.Y - topLeft.Y;
        var columns = (int)Math.Round(w / (ColumnWidth * G));
        var rows = (int)Math.Round(h / (RowHeight * G));
        var cw = w / columns;
        var rh = h / rows;

        // Números de columna arriba y letras de fila a la izquierda, en el margen de la hoja.
        for (var c = 0; c < columns; c++)
        {
            var x = topLeft.X + c * cw;
            dc.DrawLine(Thin, new Point(x, topLeft.Y - 14), new Point(x, topLeft.Y));
            var t = Text((c + 1).ToString(), 10, Muted);
            dc.DrawText(t, new Point(x + cw / 2 - t.Width / 2, topLeft.Y - 14));
        }
        dc.DrawLine(Thin, new Point(topLeft.X, topLeft.Y - 14), new Point(drawBottomRight.X, topLeft.Y - 14));
        for (var r = 0; r < rows; r++)
        {
            var y = topLeft.Y + r * rh;
            dc.DrawLine(Thin, new Point(topLeft.X - 14, y), new Point(topLeft.X, y));
            var t = Text(((char)('A' + r)).ToString(), 10, Muted);
            dc.DrawText(t, new Point(topLeft.X - 7 - t.Width / 2, y + rh / 2 - t.Height / 2));
        }
        dc.DrawLine(Thin, new Point(topLeft.X - 14, topLeft.Y), new Point(topLeft.X - 14, drawBottomRight.Y));
        dc.DrawRectangle(null, Border, new Rect(topLeft, drawBottomRight));

        DrawTitleBlock(dc, s, pageId, new Rect(new Point(topLeft.X, drawBottomRight.Y), sheetBottomRight));
    }

    private static void DrawTitleBlock(DrawingContext dc, Schematic s, Guid pageId, Rect r)
    {
        var page = s.Page(pageId);
        var p = s.Project;
        dc.DrawRectangle(Paper, Border, r);
        // Proporciones de las casillas del cajetín.
        double[] widths = [0.18, 0.30, 0.30, 0.12, 0.10];
        var x = r.X;
        var cells = new List<Rect>();
        foreach (var f in widths)
        {
            var cell = new Rect(x, r.Y, r.Width * f, r.Height);
            cells.Add(cell);
            x += cell.Width;
            if (x < r.Right - 1) dc.DrawLine(Thin, new Point(x, r.Y), new Point(x, r.Bottom));
        }

        Cell(dc, cells[0], "Empresa", Or(p.Company, "—"), Or(p.Author, "") is { Length: > 0 } a ? $"Dibujó: {a}" : "");
        Cell(dc, cells[1], "Proyecto", Or(s.Name, "Proyecto sin título"),
            string.Join("  ·  ", new[] { p.Client, p.Site }.Where(v => !string.IsNullOrWhiteSpace(v))));
        Cell(dc, cells[2], "Hoja", page is null ? "" : page.Name, page?.Description ?? "");
        Cell(dc, cells[3], "Fecha / revisión", Or(p.Date, DateTime.Today.ToString("dd/MM/yyyy")), $"Rev. {Or(p.Revision, "0")}");
        Cell(dc, cells[4], "Hoja nº", $"{s.PageNumber(pageId)} / {s.Pages.Count}", Or(p.Number, ""));
    }

    private static void Cell(DrawingContext dc, Rect c, string caption, string main, string sub)
    {
        dc.DrawText(Text(caption, 8, Muted), new Point(c.X + 4, c.Y + 2));
        var m = Text(Fit(main, c.Width, 7.2), 12, Ink, FontWeight.SemiBold);
        dc.DrawText(m, new Point(c.X + 4, c.Y + 13));
        if (sub.Length > 0) dc.DrawText(Text(Fit(sub, c.Width, 5.6), 9, Muted), new Point(c.X + 4, c.Y + 30));
    }

    /// <summary>Recorta el texto para que quepa en la casilla (aproximado por ancho medio de letra).</summary>
    private static string Fit(string s, double width, double charWidth)
    {
        var max = Math.Max(4, (int)((width - 8) / charWidth));
        return s.Length <= max ? s : s[..(max - 1)] + "…";
    }

    private static string Or(string? v, string fallback) => string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();

    /// <summary>Portada: título del proyecto, datos del proyecto e índice de hojas.</summary>
    public static void DrawCover(DrawingContext dc, Schematic s, Guid pageId, Point topLeft, Point bottomRight)
    {
        var r = new Rect(topLeft, bottomRight);
        dc.DrawRectangle(null, Border, r);
        dc.DrawRectangle(null, Thin, r.Deflate(6));
        var p = s.Project;
        var y = r.Y + r.Height * 0.12;
        void Centered(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
        {
            var t = Text(text, size, brush, weight);
            dc.DrawText(t, new Point(r.X + r.Width / 2 - t.Width / 2, y));
            y += t.Height + size * 0.5;
        }
        if (!string.IsNullOrWhiteSpace(p.Company)) Centered(p.Company.Trim(), 16, Muted, FontWeight.SemiBold);
        Centered(Or(s.Name, "Proyecto sin título"), 30, Ink, FontWeight.Bold);
        if (!string.IsNullOrWhiteSpace(s.Description))
        {
            var d = Text(s.Description.Trim(), 13, Muted);
            d.MaxTextWidth = r.Width * 0.7;
            d.TextAlignment = TextAlignment.Center;
            dc.DrawText(d, new Point(r.X + r.Width * 0.15, y));
            y += d.Height + 6;
        }
        y += 18;

        // Tabla de datos del proyecto.
        (string, string)[] rows =
        [
            ("Cliente", p.Client), ("Obra / instalación", p.Site), ("Nº de proyecto", p.Number),
            ("Dibujó", p.Author), ("Fecha", Or(p.Date, DateTime.Today.ToString("dd/MM/yyyy"))), ("Revisión", Or(p.Revision, "0")),
        ];
        var tableW = Math.Min(520, r.Width * 0.6);
        var x0 = r.X + r.Width / 2 - tableW / 2;
        foreach (var (k, v) in rows)
        {
            var row = new Rect(x0, y, tableW, 24);
            dc.DrawRectangle(null, Thin, row);
            dc.DrawRectangle(Header, null, new Rect(row.X, row.Y, tableW * 0.38, row.Height));
            dc.DrawLine(Thin, new Point(row.X + tableW * 0.38, row.Y), new Point(row.X + tableW * 0.38, row.Bottom));
            dc.DrawText(Text(k, 11, Muted), new Point(row.X + 8, row.Y + 5));
            dc.DrawText(Text(Fit(Or(v, "—"), tableW * 0.62, 7), 12, Ink, FontWeight.SemiBold), new Point(row.X + tableW * 0.38 + 8, row.Y + 4));
            y += 24;
        }
        y += 24;

        // Índice de hojas.
        dc.DrawText(Text("Índice de hojas", 13, Ink, FontWeight.SemiBold), new Point(x0, y));
        y += 22;
        for (var i = 0; i < s.Pages.Count && y < r.Bottom - 40; i++)
        {
            var page = s.Pages[i];
            var line = $"{i + 1,3}   {page.Name}" + (string.IsNullOrWhiteSpace(page.Description) || page.Description == page.Name ? "" : $"  —  {page.Description}");
            dc.DrawText(Text(Fit(line, tableW, 6.4), 11, page.Id == pageId ? Muted : Ink), new Point(x0, y));
            y += 17;
        }
        if (!string.IsNullOrWhiteSpace(p.Notes))
        {
            var notes = Text(p.Notes.Trim(), 10, Muted);
            notes.MaxTextWidth = r.Width - 40;
            dc.DrawText(notes, new Point(r.X + 20, r.Bottom - 20 - Math.Min(notes.Height, 80)));
        }
    }
}
