using System.Globalization;
using System.Text;

namespace Simulador.Tableros.Model;

/// <summary>Lo que ha pasado al cambiar un aparato por un modelo de la librería.</summary>
/// <param name="Message">Resumen para la barra de estado.</param>
/// <param name="Warnings">Avisos para el usuario (se monta encima de otro, se sale de la placa…).</param>
public sealed record SwapResult(string Message, IReadOnlyList<string> Warnings);

/// <summary>
/// Cambiar un aparato ya montado por el modelo real de una librería (de serie, .edz, STEP o pieza escaneada). El
/// aparato sigue siendo el mismo para el esquema: conserva la designación, los bornes (y con ellos todo su cableado),
/// la ubicación y el sitio en el carril. Solo cambian la referencia, la descripción, el tipo, las medidas, el calor y
/// el modelo 3D.
/// </summary>
public static class DeviceSwap
{
    /// <summary>
    /// Busca en todas las librerías. Cada palabra del texto tiene que aparecer en la marca, la referencia, la
    /// descripción o el tipo (sin distinguir mayúsculas, acentos ni guiones). <paramref name="kind"/> limita al tipo.
    /// </summary>
    public static IReadOnlyList<CatalogItem> Search(string? text, string? kind = null)
    {
        var words = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Normalize).Where(w => w.Length > 0).ToArray();
        return ManufacturerCatalog.All
            .Where(i => kind is null || i.Kind == kind)
            .Select(i => (Item: i, Hay: Normalize($"{i.Brand} {i.Reference} {i.Description} {DeviceLibrary.Get(i.Kind).Name}"), Ref: Normalize(i.Reference)))
            .Where(x => words.All(w => x.Hay.Contains(w, StringComparison.Ordinal)))
            // Primero lo que coincide con la referencia; luego por marca y referencia.
            .OrderByDescending(x => words.Count(w => x.Ref.Contains(w, StringComparison.Ordinal)))
            .ThenBy(x => x.Item.Brand, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Item.Reference, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Item)
            .ToList();
    }

    /// <summary>
    /// Pone el modelo <paramref name="item"/> en lugar del aparato <paramref name="d"/>, en el mismo sitio. Si ha crecido
    /// y pisa a los de su derecha en la misma fila, los corre lo justo cuando caben; si no, lo avisa.
    /// </summary>
    public static SwapResult Replace(PanelDocument doc, PanelDevice d, CatalogItem item)
    {
        var before = d.Reference is { Length: > 0 } r ? r : DeviceLibrary.Get(d.Kind).Name;
        var (oldX, oldY, oldW, oldH) = (d.X, d.Y, d.Width, d.Height);
        var (location, oldKind) = (d.Location, d.Kind);
        var centerY = oldY + oldH / 2;

        ManufacturerCatalog.Apply(d, item);
        // Se queda donde estaba (placa o puerta, delante o detrás): lo que cambia es el aparato, no el montaje.
        d.Location = location;
        var warnings = new List<string>();
        if (location != DeviceLocation.Field)
        {
            if (location == DeviceLocation.Door)
            {
                // En la puerta se mantiene el centro (el taladro sigue en el mismo eje).
                d.X = Math.Round(oldX + oldW / 2 - d.Width / 2, 1);
                d.Y = Math.Round(centerY - d.Height / 2, 1);
            }
            else
            {
                // En la placa se mantiene el borde izquierdo y la altura del carril.
                d.X = oldX;
                d.Y = Math.Round(centerY - d.Height / 2, 1);
            }
            if (item.Location != location)
                warnings.Add(item.Location == DeviceLocation.Door
                    ? $"Este modelo suele ir en la puerta. Si es así, cámbialo en «Ubicación»."
                    : $"Este modelo suele ir en la placa. Si es así, cámbialo en «Ubicación».");
            if (location == DeviceLocation.Plate) MakeRoom(doc, d, oldW, warnings);
            CheckBounds(doc, d, warnings);
        }
        if (oldKind != d.Kind)
            warnings.Add($"Ahora es «{DeviceLibrary.Get(d.Kind).Name}» (antes «{DeviceLibrary.Get(oldKind).Name}»). Los bornes y los cables siguen igual.");
        DuctRouter.Rebuild(doc);
        return new SwapResult($"{d.Tag}: {before} → {item.FullReference}", warnings);
    }

    /// <summary>Si el aparato pisa a los de su derecha en la fila, corre esa fila lo justo (si cabe en la placa).</summary>
    private static void MakeRoom(PanelDocument doc, PanelDevice d, double oldW, List<string> warnings)
    {
        var others = doc.PlateOf(d.Rear).Where(o => o != d).ToList();
        if (!others.Any(d.Overlaps)) return;
        // Los de la misma fila a su derecha (los que empezaban en el borde derecho viejo o más allá).
        var row = others.Where(o => o.X >= d.X + oldW - 0.5 && o.Y < d.Y + d.Height && d.Y < o.Y + o.Height)
            .OrderBy(o => o.X).ToList();
        var shift = row.Count == 0 ? 0 : d.X + d.Width - row[0].X;
        var rightEdge = doc.Enclosure.PlateWidth;
        if (shift > 0 && row.Count > 0 && row.Max(o => o.X + o.Width) + shift <= rightEdge
            && !others.Except(row).Any(o => row.Any(m => o.Overlaps(Moved(m, shift)))))
        {
            foreach (var o in row) o.X = Math.Round(o.X + shift, 1);
            warnings.Add($"Es {d.Width - oldW:0.#} mm más ancho: se han corrido a la derecha {string.Join(", ", row.Select(o => o.Tag))}.");
        }
        var clash = others.Where(d.Overlaps).Select(o => o.Tag).ToList();
        if (clash.Count > 0)
            warnings.Add($"Queda encima de {string.Join(", ", clash)}. Muévelo o pulsa «Redistribuir en esta medida» en las propiedades de la envolvente.");
    }

    private static PanelDevice Moved(PanelDevice o, double dx) =>
        new() { X = o.X + dx, Y = o.Y, Width = o.Width, Height = o.Height, Rear = o.Rear };

    private static void CheckBounds(PanelDocument doc, PanelDevice d, List<string> warnings)
    {
        var e = doc.Enclosure;
        var (w, h) = d.Location == DeviceLocation.Door ? (e.Width, e.Height) : (e.PlateWidth, e.PlateHeight);
        if (d.X < -0.5 || d.Y < -0.5 || d.X + d.Width > w + 0.5 || d.Y + d.Height > h + 0.5)
            warnings.Add(d.Location == DeviceLocation.Door ? "Se sale de la puerta: muévelo o elige un armario más grande." : "Se sale de la placa: muévelo o elige un armario más grande.");
        if (d.Depth > e.UsableDepth)
            warnings.Add($"Tiene {d.Depth:0} mm de fondo y el armario deja {e.UsableDepth:0} mm: no cierra la puerta.");
    }

    internal static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
                sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }
}
