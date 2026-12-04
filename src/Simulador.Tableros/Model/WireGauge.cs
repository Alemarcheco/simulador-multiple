using System.Globalization;

namespace Simulador.Tableros.Model;

/// <summary>Cómo se escriben los calibres del cable: secciones europeas en mm² o calibres americanos AWG/kcmil.</summary>
public enum GaugeUnit { Mm2, Awg }

/// <summary>Qué se pone en la punta de los hilos que van a bornes de tornillo o de resorte.</summary>
public enum TerminalStyle
{
    /// <summary>Puntera tubular aislada (ferrule, DIN 46228-4). Si dos hilos van al mismo borne, puntera doble.</summary>
    Puntera,
    /// <summary>Terminal de horquilla preaislado (rojo, azul o amarillo según el calibre).</summary>
    Horquilla,
    /// <summary>Terminal de ojal preaislado (rojo, azul o amarillo según el calibre).</summary>
    Ojal,
}

/// <summary>Un calibre normalizado de conductor de cobre.</summary>
public sealed record Gauge(string Name, double Mm2, GaugeUnit Unit)
{
    /// <summary>Texto para listas: «2,5 mm²» o «14 AWG (2,08 mm²)».</summary>
    public string Label => Unit == GaugeUnit.Mm2 ? Name : $"{Name} ({WireGauge.Num(Mm2)} mm²)";
}

/// <summary>Una clase de terminal o puntera para la lista de materiales (se agrupan las iguales).</summary>
public sealed record WireTerminal(string Description, double Mm2, bool Twin);

/// <summary>
/// Calibres de cable (mm² y AWG), el calibre que el usuario fija por tipo de hilo o por potencial, y los terminales que
/// lleva cada punta según su calibre.
/// </summary>
public static class WireGauge
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static string Num(double v) => v.ToString("0.##", Es);

    /// <summary>Secciones normalizadas IEC 60228 (mm²).</summary>
    public static readonly Gauge[] Metric =
        new[] { 0.5, 0.75, 1, 1.5, 2.5, 4, 6, 10, 16, 25, 35, 50, 70, 95, 120, 150, 185, 240 }
            .Select(s => new Gauge($"{Num(s)} mm²", s, GaugeUnit.Mm2)).ToArray();

    /// <summary>Calibres AWG y kcmil con su sección real (ASTM B258).</summary>
    public static readonly Gauge[] American =
    [
        new("22 AWG", 0.326, GaugeUnit.Awg), new("20 AWG", 0.518, GaugeUnit.Awg), new("18 AWG", 0.823, GaugeUnit.Awg),
        new("16 AWG", 1.31, GaugeUnit.Awg), new("14 AWG", 2.08, GaugeUnit.Awg), new("12 AWG", 3.31, GaugeUnit.Awg),
        new("10 AWG", 5.26, GaugeUnit.Awg), new("8 AWG", 8.37, GaugeUnit.Awg), new("6 AWG", 13.3, GaugeUnit.Awg),
        new("4 AWG", 21.2, GaugeUnit.Awg), new("3 AWG", 26.7, GaugeUnit.Awg), new("2 AWG", 33.6, GaugeUnit.Awg),
        new("1 AWG", 42.4, GaugeUnit.Awg), new("1/0 AWG", 53.5, GaugeUnit.Awg), new("2/0 AWG", 67.4, GaugeUnit.Awg),
        new("3/0 AWG", 85.0, GaugeUnit.Awg), new("4/0 AWG", 107.2, GaugeUnit.Awg), new("250 kcmil", 126.7, GaugeUnit.Awg),
        new("300 kcmil", 152.0, GaugeUnit.Awg), new("350 kcmil", 177.3, GaugeUnit.Awg), new("500 kcmil", 253.4, GaugeUnit.Awg),
    ];

    public static Gauge[] For(GaugeUnit unit) => unit == GaugeUnit.Awg ? American : Metric;

    /// <summary>El calibre de la tabla que corresponde a una sección (el igual, o si no hay, el más cercano).</summary>
    public static Gauge Nearest(double mm2, GaugeUnit unit) =>
        For(unit).OrderBy(g => Math.Abs(Math.Log(g.Mm2 / Math.Max(mm2, 0.01)))).First();

    /// <summary>
    /// El calibre de la tabla igual o mayor que una sección (para pasar una sección calculada en mm² a AWG sin quedarse
    /// cortos). Solo se acepta un 5 % por debajo, para redondeos de las tablas.
    /// </summary>
    public static Gauge AtLeast(double mm2, GaugeUnit unit) =>
        For(unit).FirstOrDefault(g => g.Mm2 >= mm2 * 0.95) ?? For(unit)[^1];

    /// <summary>Texto de un calibre en la unidad del tablero: «2,5 mm²» o «14 AWG (2,08 mm²)».</summary>
    public static string Label(double mm2, GaugeUnit unit)
    {
        var exact = For(unit).FirstOrDefault(g => Math.Abs(g.Mm2 - mm2) < 0.005);
        if (exact is not null) return exact.Label;
        var other = For(unit == GaugeUnit.Mm2 ? GaugeUnit.Awg : GaugeUnit.Mm2).FirstOrDefault(g => Math.Abs(g.Mm2 - mm2) < 0.005);
        return other?.Label ?? $"{Num(mm2)} mm²";
    }

    /// <summary>
    /// Lee un calibre escrito a mano: «2,5», «2.5 mm2», «14 AWG», «#14», «1/0», «250 kcmil» o «250 MCM». Sin unidad se
    /// entiende la del tablero.
    /// </summary>
    public static double? Parse(string? text, GaugeUnit unit)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim().ToLowerInvariant().Replace("²", "2").Replace(" ", "");
        var awg = unit == GaugeUnit.Awg;
        if (t.StartsWith('#')) { awg = true; t = t[1..]; }
        if (t.EndsWith("awg")) { awg = true; t = t[..^3]; }
        else if (t.EndsWith("kcmil") || t.EndsWith("mcm"))
        {
            t = t.EndsWith("mcm") ? t[..^3] : t[..^5];
            return double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var k) && k > 0 ? k * 0.5067 : null;
        }
        else if (t.EndsWith("mm2")) { awg = false; t = t[..^3]; }
        if (t.Contains('/') || t.Length == 0) awg = true;
        if (awg)
        {
            var name = t.Contains('/') ? $"{t} AWG" : $"{t.TrimStart('0')} AWG";
            var g = American.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (g is not null) return g.Mm2;
            if (int.TryParse(t, out var n) && n >= 250) return n * 0.5067; // kcmil sin unidad
            return null;
        }
        return double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 && v <= 500 ? v : null;
    }

    /// <summary>
    /// Pone a cada hilo el calibre que manda: primero el que el usuario fijó para su potencial (número de hilo), luego el
    /// de su tipo (potencia, neutro, mando…) y si no, el calculado desde el esquema. El calculado se guarda en
    /// <see cref="PanelWire.AutoSection"/> para poder volver a él.
    /// </summary>
    public static void Apply(PanelDocument doc)
    {
        foreach (var w in doc.Wires)
        {
            if (w.AutoSection <= 0) w.AutoSection = w.Section;
            if (doc.SectionByWire.TryGetValue(w.Number, out var own) && own > 0) w.Section = own;
            else if (doc.SectionByKind.TryGetValue(w.Kind, out var byKind) && byKind > 0) w.Section = byKind;
            else w.Section = doc.GaugeUnit == GaugeUnit.Awg ? AtLeast(w.AutoSection, GaugeUnit.Awg).Mm2 : w.AutoSection;
        }
    }

    /// <summary>Hasta esta sección (mm²) se usan punteras o terminales preaislados; por encima, terminal tubular de compresión.</summary>
    public const double MaxSmallTerminal = 16;

    /// <summary>Color de la puntera aislada según DIN 46228-4 (el código de color alemán, el más usado en cuadros).</summary>
    public static string FerruleColor(double ferrule) => ferrule switch
    {
        <= 0.5 => "blanca",
        <= 0.75 => "gris",
        <= 1 => "roja",
        <= 1.5 => "negra",
        <= 2.5 => "azul",
        <= 4 => "gris",
        <= 6 => "amarilla",
        <= 10 => "roja",
        <= 16 => "azul",
        <= 25 => "amarilla",
        _ => "roja",
    };

    /// <summary>Medidas de puntera que se fabrican (mm²).</summary>
    private static readonly double[] FerruleSizes = [0.5, 0.75, 1, 1.5, 2.5, 4, 6, 10, 16];

    /// <summary>La puntera que le va a un hilo: la menor que admite su sección (14 AWG → 2,5; 12 AWG → 4).</summary>
    public static double FerruleFor(double mm2) => FerruleSizes.FirstOrDefault(f => f >= mm2 * 0.95, mm2);

    /// <summary>Gama de terminal preaislado (horquilla u ojal) por calibre: roja, azul o amarilla.</summary>
    public static (string Color, string Range) InsulatedRange(double mm2) => mm2 switch
    {
        <= 1.5 => ("rojo", "0,5–1,5 mm² / 22–16 AWG"),
        <= 2.5 => ("azul", "1,5–2,5 mm² / 16–14 AWG"),
        _ => ("amarillo", "4–6 mm² / 12–10 AWG"),
    };

    /// <summary>Tubular de cobre: sección del terminal (la normalizada igual o mayor).</summary>
    private static double LugSize(double mm2) => Metric.FirstOrDefault(g => g.Mm2 >= mm2 * 0.95)?.Mm2 ?? mm2;

    private static bool IsStud(PanelDocument doc, WireEnd end) => doc.FindTag(end.Tag)?.Kind == "barra_pe";

    /// <summary>
    /// Terminales y punteras de todas las puntas de los hilos. Cada borne con dos hilos del mismo calibre lleva una
    /// puntera doble (si el estilo es puntera); las barras de tierra llevan terminal de ojal; por encima de 16 mm²,
    /// terminal tubular de compresión.
    /// </summary>
    public static List<(WireTerminal Terminal, int Count)> Terminals(PanelDocument doc)
    {
        var count = new Dictionary<WireTerminal, int>();
        void Add(WireTerminal t, int n = 1) => count[t] = count.GetValueOrDefault(t) + n;
        var unit = doc.GaugeUnit;

        foreach (var g in doc.Wires.SelectMany(w => new[] { (End: w.From, W: w), (End: w.To, W: w) }).GroupBy(e => e.End))
        {
            var ends = g.Select(e => e.W).ToList();
            var stud = IsStud(doc, g.Key);
            // Puntera doble: dos hilos del mismo calibre en el mismo borne (de tornillo o resorte).
            if (!stud && doc.TerminalStyle == TerminalStyle.Puntera)
                foreach (var pair in ends.Where(w => w.Section <= 10).GroupBy(w => FerruleFor(w.Section)).ToList())
                {
                    var twins = pair.Count() / 2;
                    if (twins == 0) continue;
                    var f = pair.Key;
                    Add(new WireTerminal($"Puntera doble aislada 2 × {SizeText(f, unit)}, {FerruleColor(f)} (DIN 46228-4)", f, true), twins);
                    foreach (var w in pair.Take(twins * 2)) ends.Remove(w);
                }
            foreach (var w in ends) Add(Single(w.Section, stud, doc.TerminalStyle, unit));
        }
        return [.. count.OrderBy(k => k.Key.Mm2).ThenBy(k => k.Key.Twin).ThenBy(k => k.Key.Description).Select(k => (k.Key, k.Value))];
    }

    /// <summary>Terminal de una sola punta.</summary>
    public static WireTerminal Single(double mm2, bool stud, TerminalStyle style, GaugeUnit unit)
    {
        if (mm2 > MaxSmallTerminal)
        {
            var lug = LugSize(mm2);
            return new WireTerminal($"Terminal tubular de cobre estañado para {Label(mm2, unit)} (ojal, compresión con hexagonal) y funda termorretráctil", lug, false);
        }
        if (stud || style == TerminalStyle.Ojal)
        {
            if (mm2 > 6) return new WireTerminal($"Terminal de ojal tubular de cobre para {Label(mm2, unit)}", LugSize(mm2), false);
            var (c, r) = InsulatedRange(mm2);
            return new WireTerminal($"Terminal de ojal preaislado {c} ({r}){(stud ? " para barra de tierra" : "")}", RangeKey(mm2), false);
        }
        if (style == TerminalStyle.Horquilla)
        {
            if (mm2 > 6) return new WireTerminal($"Terminal de horquilla tubular de cobre para {Label(mm2, unit)}", LugSize(mm2), false);
            var (c, r) = InsulatedRange(mm2);
            return new WireTerminal($"Terminal de horquilla preaislado {c} ({r})", RangeKey(mm2), false);
        }
        var f = FerruleFor(mm2);
        return new WireTerminal($"Puntera aislada {SizeText(f, unit)}, {FerruleColor(f)} (DIN 46228-4)", f, false);
    }

    private static double RangeKey(double mm2) => mm2 <= 1.5 ? 1.5 : mm2 <= 2.5 ? 2.5 : 6;

    /// <summary>Medida de puntera: «2,5 mm²» o, con AWG, «2,5 mm² (14 AWG)».</summary>
    private static string SizeText(double ferrule, GaugeUnit unit)
    {
        if (unit == GaugeUnit.Mm2) return $"{Num(ferrule)} mm²";
        var awg = American.LastOrDefault(g => g.Mm2 <= ferrule * 1.05 && g.Mm2 > ferrule * 0.6);
        return awg is null ? $"{Num(ferrule)} mm²" : $"{Num(ferrule)} mm² ({awg.Name})";
    }

    /// <summary>Nombre del conductor para la lista de materiales.</summary>
    public static string ConductorName(double mm2, GaugeUnit unit) => unit == GaugeUnit.Awg
        ? $"Conductor flexible de cobre THHN/MTW {Label(mm2, unit)}"
        : $"Conductor flexible H07V-K {Label(mm2, unit)}";
}
