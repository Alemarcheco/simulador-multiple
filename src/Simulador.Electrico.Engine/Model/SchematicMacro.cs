using System.Text.Json;
using System.Text.RegularExpressions;
using Simulador.Electrico.Engine.Catalog;

namespace Simulador.Electrico.Engine.Model;

/// <summary>
/// Macro de esquema: un trozo de circuito guardado (símbolos y los conductores entre ellos) para volver a ponerlo
/// en cualquier hoja. Al ponerlo, cada aparato toma el siguiente nombre libre (KM1 → KM2 si KM1 ya existe), y todas
/// las partes con el mismo nombre siguen juntas (la bobina y sus contactos). Se guarda como JSON <c>.smacro</c>.
/// </summary>
public sealed partial class SchematicMacro
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Medida del trozo, en unidades de rejilla (los símbolos empiezan en 0, 0).</summary>
    public int Width { get; set; }
    public int Height { get; set; }
    public List<PlacedElement> Elements { get; set; } = [];
    public List<Wire> Wires { get; set; } = [];

    public const string Extension = ".smacro";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static SchematicMacro FromJson(string json) => JsonSerializer.Deserialize<SchematicMacro>(json, Json) ?? new();

    /// <summary>Macro con los elementos dados y los conductores que van entre ellos (los que salen fuera se quedan).</summary>
    public static SchematicMacro Create(Schematic s, IEnumerable<PlacedElement> items, string name, string description = "", ElementCatalog? catalog = null)
    {
        var list = items.ToList();
        var ids = list.Select(e => e.Id).ToHashSet();
        var m = new SchematicMacro { Name = name, Description = description };
        if (list.Count == 0) return m;
        var x0 = list.Min(e => e.X);
        var y0 = list.Min(e => e.Y);
        foreach (var e in list)
        {
            var c = Clone(e);
            c.X -= x0;
            c.Y -= y0;
            c.PageId = null;
            c.LockPosition = false;
            m.Elements.Add(c);
        }
        foreach (var w in s.Wires.Where(w => ids.Contains(w.A.Element) && ids.Contains(w.B.Element)))
            m.Wires.Add(new Wire { A = new TerminalRef(w.A.Element, w.A.Terminal), B = new TerminalRef(w.B.Element, w.B.Terminal) });
        catalog ??= ElementCatalog.Default;
        m.Width = list.Max(e => catalog.TryGet(e.Type, out var t) ? (int)Math.Ceiling(Layout.WorldBounds(e, t).X1) : e.X + 2) - x0;
        m.Height = list.Max(e => catalog.TryGet(e.Type, out var t) ? (int)Math.Ceiling(Layout.WorldBounds(e, t).Y1) : e.Y + 2) - y0;
        return m;
    }

    /// <summary>
    /// Pone una copia en la hoja <paramref name="pageId"/> con su esquina en (x, y). Devuelve los elementos nuevos.
    /// Las flechas de potencial y los bornes conservan su nombre (unen con lo que ya hay); el resto toma el
    /// siguiente nombre libre si ya existe.
    /// </summary>
    public List<PlacedElement> Insert(Schematic s, Guid pageId, int x, int y, ElementCatalog? catalog = null)
    {
        catalog ??= ElementCatalog.Default;
        var rename = NewTags(s, catalog);
        var map = new Dictionary<Guid, Guid>();
        var added = new List<PlacedElement>();
        foreach (var e in Elements)
        {
            var c = Clone(e);
            c.Id = Guid.NewGuid();
            map[e.Id] = c.Id;
            c.X += x;
            c.Y += y;
            c.PageId = pageId;
            if (rename.TryGetValue(e.Tag.Trim(), out var tag)) c.Tag = tag;
            s.Elements.Add(c);
            added.Add(c);
        }
        foreach (var w in Wires)
            if (map.TryGetValue(w.A.Element, out var a) && map.TryGetValue(w.B.Element, out var b))
                s.Wires.Add(new Wire { A = new TerminalRef(a, w.A.Terminal), B = new TerminalRef(b, w.B.Terminal) });
        return added;
    }

    /// <summary>Nombre nuevo para cada designación de la macro que ya está en el esquema.</summary>
    private Dictionary<string, string> NewTags(Schematic s, ElementCatalog catalog)
    {
        var used = s.Elements.Select(e => e.Tag.Trim()).Where(t => t.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in Elements.Where(e => !string.IsNullOrWhiteSpace(e.Tag)).GroupBy(e => e.Tag.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var keep = g.All(e => catalog.TryGet(e.Type, out var t) && t.Behavior is Behavior.PageLink or Behavior.Junction);
            if (keep || !used.Contains(g.Key)) { used.Add(g.Key); continue; }
            var next = NextFree(g.Key, used);
            used.Add(next);
            result[g.Key] = next;
        }
        return result;
    }

    /// <summary>«KM1» → «KM2», «KM3»… (el primero libre); «F3.1» → «F3.2»; sin número, «X» → «X1».</summary>
    public static string NextFree(string tag, ICollection<string> used)
    {
        var m = TrailingNumber().Match(tag);
        var prefix = m.Success ? tag[..m.Index] : tag;
        var n = m.Success ? int.Parse(m.Value) + 1 : 1;
        while (used.Contains(prefix + n)) n++;
        return prefix + n;
    }

    [GeneratedRegex(@"\d+$")]
    private static partial Regex TrailingNumber();

    private static PlacedElement Clone(PlacedElement e) => new()
    {
        Id = e.Id,
        Type = e.Type,
        Tag = e.Tag,
        X = e.X,
        Y = e.Y,
        Rotation = e.Rotation,
        Params = new Dictionary<string, double>(e.Params),
        Texts = new Dictionary<string, string>(e.Texts),
        PageId = e.PageId,
        LockPosition = e.LockPosition,
        LockSize = e.LockSize,
    };
}

/// <summary>Macros que vienen de serie: trozos de circuito habituales listos para poner.</summary>
public static class BuiltInMacros
{
    public static IReadOnlyList<SchematicMacro> All { get; } = [MotorFeeder(), StartStop(), Pilots(), ControlSupply()];

    private static SchematicMacro From(SchematicBuilder b, string description) =>
        SchematicMacro.Create(b.Schematic, b.Schematic.Elements, b.Schematic.Name, description);

    private static PlacedElement Link(SchematicBuilder b, string name, int x, int y)
    {
        var e = b.Add("flecha_potencial", name, x, y);
        e.Rotation = 2;
        return e;
    }

    private static SchematicMacro MotorFeeder()
    {
        var b = new SchematicBuilder("Salida a motor (arranque directo)");
        var l1 = Link(b, "L1", 6, 0);
        var l2 = Link(b, "L2", 6, 2);
        var l3 = Link(b, "L3", 6, 4);
        var q1 = b.Add("guardamotor", "Q1", 0, 7, ("Ir", 8.5));
        var km = b.Add("contactos_principales", "KM1", 0, 14, ("In", 9));
        var m = b.Add("motor_3f", "M1", 0, 22);
        b.Wire(l1, "1", q1, "1").Wire(l2, "1", q1, "3").Wire(l3, "1", q1, "5");
        b.Wire(q1, "2", km, "1").Wire(q1, "4", km, "3").Wire(q1, "6", km, "5");
        b.Wire(km, "2", m, "U").Wire(km, "4", m, "V").Wire(km, "6", m, "W");
        return From(b, "Guardamotor, contactor y motor trifásico, alimentados por las flechas L1, L2 y L3 (ponlas también donde esté la red).");
    }

    private static SchematicMacro StartStop()
    {
        var b = new SchematicBuilder("Marcha-paro con autorretención");
        var s1 = b.Add("pulsador_nc", "S1", 0, 0);
        var s2 = b.Add("pulsador_na", "S2", 0, 5);
        var ka = b.Add("contacto_na", "KM1", 4, 5);
        b.Text(ka, "Bornes", "13-14");
        var coil = b.Add("bobina_contactor", "KM1", 0, 11);
        b.Wire(s1, "2", s2, "1").Wire(s1, "2", ka, "1").Wire(s2, "2", coil, "A1").Wire(ka, "2", coil, "A1");
        return From(b, "Paro S1, marcha S2 y la bobina KM1 enclavada por su contacto 13-14. Cablea arriba la fase y abajo el neutro.");
    }

    private static SchematicMacro Pilots()
    {
        var b = new SchematicBuilder("Pilotos de marcha y disparo");
        var ka = b.Add("contacto_na", "KM1", 0, 0);
        b.Text(ka, "Bornes", "13-14");
        var qnc = b.Add("contacto_nc", "Q1", 5, 0);
        b.Text(qnc, "Bornes", "21-22");
        var h1 = b.Add("piloto", "H1", 0, 6, ("color", 1));
        var h2 = b.Add("piloto", "H2", 5, 6, ("color", 0));
        b.Wire(ka, "1", qnc, "1").Wire(ka, "2", h1, "1").Wire(qnc, "2", h2, "1").Wire(h1, "2", h2, "2");
        return From(b, "H1 verde con el contactor en marcha (KM1 13-14) y H2 rojo con el guardamotor disparado (Q1 21-22).");
    }

    private static SchematicMacro ControlSupply()
    {
        var b = new SchematicBuilder("Alimentación del mando");
        var l1 = Link(b, "L1", 4, 0);
        var n = Link(b, "N", 4, 2);
        var f = b.Add("fusible", "F3", 8, 4, ("In", 2), ("tipo", 0));
        var xn = b.Add("borne", "XN", 12, 2);
        b.Wire(l1, "1", f, "1").Wire(n, "1", xn, "1");
        return From(b, "Fase L1 con su fusible de mando F3 y el neutro N al borne XN, traídos de la hoja de potencia con flechas.");
    }
}
