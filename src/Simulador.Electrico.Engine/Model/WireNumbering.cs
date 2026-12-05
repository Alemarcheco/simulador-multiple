using Simulador.Electrico.Engine.Catalog;

namespace Simulador.Electrico.Engine.Model;

/// <summary>Cómo se numeran los hilos.</summary>
public enum WireNumberingMode
{
    /// <summary>1, 2, 3… de hoja en hoja, de izquierda a derecha y de arriba abajo.</summary>
    Sequential,
    /// <summary>Hoja y columna donde empieza el potencial: 304 = hoja 3, columna 4 (304.1, 304.2… si se repite).</summary>
    PageColumn,
}

/// <summary>
/// Numeración automática de hilos: cada potencial (los conductores unidos, también entre hojas por flechas de
/// potencial) lleva un número. Los que salen de la acometida conservan su nombre (L1, L2, L3, N, PE) y los que pasan
/// por una flecha de potencial toman el nombre de la flecha.
/// </summary>
public static class WireNumbering
{
    public static int Apply(Schematic s, ElementCatalog catalog, WireNumberingMode mode)
    {
        var groups = Potentials(s, catalog);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var count = 0;
        var perKey = new Dictionary<string, int>();
        foreach (var g in groups)
        {
            string number;
            if (g.Name is { } name) number = name;
            else if (mode == WireNumberingMode.Sequential) number = (++count).ToString();
            else
            {
                var key = $"{g.Page}{g.Column:00}";
                var n = perKey[key] = perKey.GetValueOrDefault(key) + 1;
                number = n == 1 ? key : $"{key}.{n - 1}";
            }
            // Dos potenciales distintos no pueden llevar el mismo número (p. ej. dos redes con L1).
            var unique = number;
            for (var k = 2; !used.Add(unique); k++) unique = $"{number}.{k}";
            foreach (var w in g.Wires) w.Number = unique;
        }
        return groups.Count;
    }

    public static void Clear(Schematic s)
    {
        foreach (var w in s.Wires) w.Number = null;
    }

    private sealed record Potential(List<Wire> Wires, string? Name, int Page, int Column, int Y);

    /// <summary>Potenciales del proyecto en el orden de numeración.</summary>
    private static List<Potential> Potentials(Schematic s, ElementCatalog catalog)
    {
        var parent = new Dictionary<string, string>();
        string Find(string k)
        {
            if (!parent.TryGetValue(k, out var p)) { parent[k] = k; return k; }
            return p == k ? k : parent[k] = Find(p);
        }
        void Union(string a, string b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
        foreach (var w in s.Wires) Union(w.A.Key, w.B.Key);
        foreach (var g in s.Elements.Where(e => catalog.TryGet(e.Type, out var t) && t.Behavior == Behavior.PageLink && !string.IsNullOrWhiteSpace(e.Tag))
                     .GroupBy(e => e.Tag.Trim(), StringComparer.OrdinalIgnoreCase))
            foreach (var e in g.Skip(1)) Union(new TerminalRef(g.First().Id, "1").Key, new TerminalRef(e.Id, "1").Key);

        var result = new List<Potential>();
        foreach (var group in s.Wires.GroupBy(w => Find(w.A.Key)))
        {
            var wires = group.ToList();
            var ends = wires.SelectMany(w => new[] { w.A, w.B }).Distinct().ToList();
            string? name = null;
            foreach (var r in ends)
            {
                if (s.Find(r.Element) is not { } e || !catalog.TryGet(e.Type, out var t)) continue;
                if (t.IsSource) { name = r.Terminal; break; }
                if (t.Behavior == Behavior.PageLink && !string.IsNullOrWhiteSpace(e.Tag)) name ??= e.Tag.Trim();
            }
            var placed = ends.Select(r => s.Find(r.Element)).OfType<PlacedElement>().ToList();
            var first = placed.OrderBy(e => e.PageId is { } p ? s.PageNumber(p) : int.MaxValue).ThenBy(e => e.X).ThenBy(e => e.Y).FirstOrDefault();
            var page = first?.PageId is { } pg ? s.PageNumber(pg) : 0;
            result.Add(new Potential(wires, name, page, first is null ? 0 : CrossReferences.Column(first), first?.Y ?? 0));
        }
        return result.OrderBy(p => p.Page).ThenBy(p => p.Column).ThenBy(p => p.Y).ToList();
    }
}
