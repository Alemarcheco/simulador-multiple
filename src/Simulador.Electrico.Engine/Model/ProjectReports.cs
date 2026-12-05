using System.Text;
using Simulador.Electrico.Engine.Catalog;

namespace Simulador.Electrico.Engine.Model;

/// <summary>Tabla de un informe: título, columnas (con su ancho relativo) y filas de texto.</summary>
public sealed record ProjectReport(string Title, string Description, IReadOnlyList<string> Columns, IReadOnlyList<double> Widths, IReadOnlyList<string[]> Rows)
{
    /// <summary>CSV con punto y coma (lo abre Excel en español sin preguntar).</summary>
    public string ToCsv()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(";", Columns.Select(Quote)));
        foreach (var r in Rows) sb.AppendLine(string.Join(";", r.Select(Quote)));
        return sb.ToString();

        static string Quote(string s) => s.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }
}

/// <summary>
/// Informes que se sacan del esquema, como en los programas de ingeniería eléctrica: índice de hojas, lista de
/// aparatos con su sitio, lista de materiales agrupada por referencia, plano de bornes y lista de conductores.
/// Se rehacen cada vez desde el esquema, así que siempre están al día.
/// </summary>
public static class ProjectReports
{
    public static IReadOnlyList<ProjectReport> All(Schematic s, ElementCatalog catalog) =>
        [PageIndex(s), Devices(s, catalog), Materials(s, catalog), Terminals(s, catalog), WireList(s, catalog)];

    private static bool IsDevicePart(ElementType t) => t.Behavior is not (Behavior.Junction or Behavior.PageLink or Behavior.Graphic);

    private static int PageOf(Schematic s, PlacedElement e) => e.PageId is { } p ? s.PageNumber(p) : int.MaxValue;

    private static IEnumerable<PlacedElement> Ordered(Schematic s, IEnumerable<PlacedElement> items) =>
        items.OrderBy(e => PageOf(s, e)).ThenBy(e => e.X).ThenBy(e => e.Y);

    private static string TagOf(PlacedElement e) => string.IsNullOrWhiteSpace(e.Tag) ? "(sin nombre)" : e.Tag.Trim();

    // ---------------------------------------------------------------- índice

    public static ProjectReport PageIndex(Schematic s)
    {
        s.EnsurePages();
        var rows = new List<string[]>();
        foreach (var p in s.Pages)
        {
            var count = s.Elements.Count(e => e.PageId == p.Id);
            rows.Add([s.PageNumber(p.Id).ToString(), p.Kind == PageKind.Cover ? "Portada" : "Esquema", p.Name, p.Description ?? "",
                p.Kind == PageKind.Cover ? "" : count.ToString()]);
        }
        return new("Índice de hojas", "Todas las hojas del proyecto en orden.",
            ["Hoja", "Tipo", "Nombre", "Descripción", "Símbolos"], [0.6, 0.9, 2.4, 3.6, 0.8], rows);
    }

    // ---------------------------------------------------------------- aparatos

    /// <summary>Aparatos del proyecto (todas las partes con la misma designación son uno solo).</summary>
    public static ProjectReport Devices(Schematic s, ElementCatalog catalog)
    {
        var rows = new List<string[]>();
        foreach (var (tag, parts) in DeviceGroups(s, catalog))
        {
            var main = MainPart(parts);
            rows.Add([tag, DeviceName(main.T), Reference(parts), Detail(parts), string.Join(" ", parts.Select(p => CrossReferences.Location(s, p.E)).Distinct())]);
        }
        return new("Lista de aparatos", "Cada designación una vez, con lo que es y dónde está dibujada cada parte (/hoja.columna).",
            ["Designación", "Aparato", "Referencia", "Partes", "Sitio"], [1, 2.6, 1.6, 2.6, 1.8], rows);
    }

    /// <summary>Materiales: aparatos iguales (misma referencia, o mismo tipo si no la tienen) en una fila con su cantidad.</summary>
    public static ProjectReport Materials(Schematic s, ElementCatalog catalog)
    {
        var lines = new List<(string Key, string Name, string Reference, string Tag)>();
        foreach (var (tag, parts) in DeviceGroups(s, catalog))
        {
            var main = MainPart(parts);
            var reference = Reference(parts);
            lines.Add((reference.Length > 0 ? "R:" + reference.ToUpperInvariant() : "T:" + main.T.Id, DeviceName(main.T), reference, tag));
        }
        // Los bornes cuentan como material: uno por cada borne dibujado.
        foreach (var e in s.Elements)
            if (catalog.TryGet(e.Type, out var t) && t.Behavior == Behavior.Junction)
                lines.Add(("T:" + t.Id, "Borne de paso", e.Text("Referencia"), TagOf(e)));

        var rows = lines
            .GroupBy(l => l.Key)
            .Select(g => new[]
            {
                g.Count().ToString(), g.First().Name, g.First().Reference,
                string.Join(", ", g.Select(l => l.Tag).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t, NaturalComparer.Instance)),
            })
            .OrderBy(r => r[1]).ThenBy(r => r[2])
            .Select((r, i) => new[] { (i + 1).ToString() }.Concat(r).ToArray())
            .ToList();
        return new("Lista de materiales", "Para pedir el material: cantidad de cada aparato. Sin referencia, se agrupan por tipo.",
            ["Pos.", "Cant.", "Descripción", "Referencia", "Designaciones"], [0.5, 0.5, 2.8, 1.8, 3.6], rows);
    }

    private static List<(string Tag, List<(PlacedElement E, ElementType T)> Parts)> DeviceGroups(Schematic s, ElementCatalog catalog) =>
        Ordered(s, s.Elements)
            .Select(e => (E: e, T: catalog.TryGet(e.Type, out var t) ? t : null))
            .Where(p => p.T is not null && IsDevicePart(p.T))
            .Select(p => (p.E, T: p.T!))
            .GroupBy(p => TagOf(p.E), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, NaturalComparer.Instance)
            .Select(g => (g.Key, g.ToList()))
            .ToList();

    /// <summary>La parte que da nombre al aparato: la bobina, si la hay; si no, la que no es un contacto.</summary>
    private static (PlacedElement E, ElementType T) MainPart(List<(PlacedElement E, ElementType T)> parts)
    {
        foreach (var p in parts) if (p.T.IsCoil) return p;
        foreach (var p in parts) if (!p.T.IsFollowerContact) return p;
        return parts[0];
    }

    /// <summary>Nombre del aparato entero: la bobina de contactor es «Contactor».</summary>
    private static string DeviceName(ElementType t) => t.Behavior == Behavior.CoilContactor ? "Contactor" : t.Name;

    private static string Reference(List<(PlacedElement E, ElementType T)> parts) =>
        parts.Select(p => p.E.Text("Referencia").Trim()).FirstOrDefault(r => r.Length > 0) ?? "";

    private static string Detail(List<(PlacedElement E, ElementType T)> parts)
    {
        if (parts.Count == 1) return "";
        return string.Join(", ", parts.GroupBy(p => ShortName(p.T)).Select(g => g.Count() > 1 ? $"{g.Count()}× {g.Key}" : g.Key));
    }

    private static string ShortName(ElementType t) => t.Behavior switch
    {
        Behavior.ContactNO => "NA",
        Behavior.ContactNC => "NC",
        Behavior.TimedContactNO => "NA temp.",
        Behavior.TimedContactNC => "NC temp.",
        Behavior.MainPoles => "polos principales",
        _ when t.IsCoil => "bobina",
        _ => t.Name.ToLowerInvariant(),
    };

    // ---------------------------------------------------------------- potenciales

    private sealed class Nets
    {
        private readonly Dictionary<string, string> _parent = [];
        public string Find(string k)
        {
            if (!_parent.TryGetValue(k, out var p)) { _parent[k] = k; return k; }
            return p == k ? k : _parent[k] = Find(p);
        }
        public void Union(string a, string b) { a = Find(a); b = Find(b); if (a != b) _parent[a] = b; }
    }

    private static Nets BuildNets(Schematic s, ElementCatalog catalog)
    {
        var nets = new Nets();
        foreach (var w in s.Wires) nets.Union(w.A.Key, w.B.Key);
        foreach (var g in s.Elements.Where(e => catalog.TryGet(e.Type, out var t) && t.Behavior == Behavior.PageLink && !string.IsNullOrWhiteSpace(e.Tag))
                     .GroupBy(e => e.Tag.Trim(), StringComparer.OrdinalIgnoreCase))
            foreach (var e in g.Skip(1)) nets.Union(new TerminalRef(g.First().Id, "1").Key, new TerminalRef(e.Id, "1").Key);
        return nets;
    }

    /// <summary>Nombre de un borne de aparato como se escribe en los planos: «KM1:A1», «F2:13».</summary>
    public static string EndName(Schematic s, ElementCatalog catalog, TerminalRef r)
    {
        if (s.Find(r.Element) is not { } e) return "?";
        if (!catalog.TryGet(e.Type, out var t)) return $"{TagOf(e)}:{r.Terminal}";
        if (t.Behavior == Behavior.PageLink) return $"→ {TagOf(e)}";
        var i = t.Terminals.ToList().FindIndex(x => x.Id == r.Terminal);
        if (t.Behavior == Behavior.Junction) return TerminalName(e);
        var label = i < 0 ? r.Terminal : TerminalLabel(e, t, i);
        return $"{TagOf(e)}:{label}";
    }

    /// <summary>Texto de un borne de un aparato: el del campo «Bornes» (p. ej. «13-14») o el del símbolo.</summary>
    public static string TerminalLabel(PlacedElement e, ElementType t, int index)
    {
        var term = t.Terminals[index];
        var custom = e.Text("Bornes", t.DefaultTerminalText);
        var parts = custom.Split('-', 2);
        var label = t.Terminals.Count == 2 && parts.Length == 2 && parts[index].Trim().Length > 0 ? parts[index].Trim() : term.Label;
        return string.IsNullOrEmpty(label) ? term.Id : label;
    }

    private static string TerminalName(PlacedElement e)
    {
        var custom = e.Text("Bornes").Trim();
        return custom.Length > 0 ? $"{TagOf(e)}:{custom}" : TagOf(e);
    }

    // ---------------------------------------------------------------- bornes

    /// <summary>
    /// Plano de bornes: cada regleta (bornes con la misma designación) con sus bornes en orden y lo que llega a cada
    /// uno. El número de borne es el del campo «Bornes» o, si no lo tiene, el orden en la regleta.
    /// </summary>
    public static ProjectReport Terminals(Schematic s, ElementCatalog catalog)
    {
        var nets = BuildNets(s, catalog);
        var byNet = new Dictionary<string, List<TerminalRef>>();
        foreach (var w in s.Wires)
            foreach (var r in new[] { w.A, w.B })
            {
                var k = nets.Find(r.Key);
                if (!byNet.TryGetValue(k, out var l)) byNet[k] = l = [];
                if (!l.Any(x => x.Key == r.Key)) l.Add(r);
            }
        var numberOf = s.Wires.Where(w => !string.IsNullOrEmpty(w.Number)).GroupBy(w => nets.Find(w.A.Key)).ToDictionary(g => g.Key, g => g.First().Number!);

        var rows = new List<string[]>();
        var junctions = s.Elements.Where(e => catalog.TryGet(e.Type, out var t) && t.Behavior == Behavior.Junction);
        foreach (var strip in junctions.GroupBy(TagOf, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, NaturalComparer.Instance))
        {
            var n = 0;
            foreach (var e in Ordered(s, strip))
            {
                n++;
                var custom = e.Text("Bornes").Trim();
                var key = nets.Find(new TerminalRef(e.Id, "1").Key);
                var others = byNet.TryGetValue(key, out var ends)
                    ? ends.Where(r => r.Element != e.Id).Select(r => EndName(s, catalog, r)).Distinct().ToList()
                    : [];
                rows.Add([strip.Key, custom.Length > 0 ? custom : n.ToString(), numberOf.GetValueOrDefault(key, ""),
                    string.Join(", ", others), CrossReferences.Location(s, e)]);
            }
        }
        return new("Plano de bornes", "Cada regleta con sus bornes en orden, el número de hilo y a qué va conectado cada uno.",
            ["Regleta", "Borne", "Hilo", "Conectado a", "Sitio"], [0.9, 0.7, 0.8, 5, 1], rows);
    }

    // ---------------------------------------------------------------- conductores

    /// <summary>Lista de conductores: cada hilo dibujado, de dónde a dónde va y su número.</summary>
    public static ProjectReport WireList(Schematic s, ElementCatalog catalog)
    {
        var rows = new List<(int Page, int Col, string[] Row)>();
        foreach (var w in s.Wires)
        {
            var a = s.Find(w.A.Element);
            var page = a is null ? int.MaxValue : PageOf(s, a);
            var col = a is null ? 0 : CrossReferences.Column(a);
            rows.Add((page, col, [w.Number ?? "", EndName(s, catalog, w.A), EndName(s, catalog, w.B), a is null ? "" : CrossReferences.Location(s, a)]));
        }
        var ordered = rows.OrderBy(r => r.Page).ThenBy(r => r.Col).ThenBy(r => r.Row[0], NaturalComparer.Instance)
            .Select(r => r.Row).ToList();
        return new("Lista de conductores", "Cada conductor dibujado con su número de hilo (Editar › Numerar hilos) y sus dos extremos.",
            ["Hilo", "Desde", "Hasta", "Sitio"], [0.9, 2.4, 2.4, 1], ordered);
    }
}

/// <summary>Ordena «X2» antes que «X10» y «KM2» antes que «KM10».</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        x ??= ""; y ??= "";
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                var si = i; while (i < x.Length && char.IsDigit(x[i])) i++;
                var sj = j; while (j < y.Length && char.IsDigit(y[j])) j++;
                var a = x[si..i].TrimStart('0'); var b = y[sj..j].TrimStart('0');
                if (a.Length != b.Length) return a.Length.CompareTo(b.Length);
                var c = string.CompareOrdinal(a, b);
                if (c != 0) return c;
            }
            else
            {
                var c = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}
