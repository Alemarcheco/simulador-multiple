using System.Globalization;
using System.Text;

namespace Simulador.Tableros.Model;

/// <summary>Una línea de una tabla (lista de materiales, de cableado o de bornes).</summary>
public sealed record ReportTable(string Title, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>CSV con punto y coma (lo abre Excel en español sin preguntar) y BOM UTF-8.</summary>
    public string ToCsv()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', Headers.Select(Esc)));
        foreach (var r in Rows) sb.AppendLine(string.Join(';', r.Select(Esc)));
        return sb.ToString();
    }

    /// <summary>Texto con tabuladores, para pegar en una hoja de cálculo.</summary>
    public string ToTabbed()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join('\t', Headers));
        foreach (var r in Rows) sb.AppendLine(string.Join('\t', r));
        return sb.ToString();
    }

    private static string Esc(string s) => s.Contains(';') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}

/// <summary>Listas de fabricación: materiales, cableado (de-a), bornes y cables de campo.</summary>
public static class Reports
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private static string N(double v, string f = "0.##") => v.ToString(f, Es);

    /// <summary>Lista de materiales agrupada: aparatos iguales en una línea, con sus designaciones.</summary>
    public static ReportTable BillOfMaterials(PanelDocument doc)
    {
        var rows = new List<(string Group, double Qty, string Unit, string Desc, string Tags, string Ref)>();
        var e = doc.Enclosure;
        rows.Add(("Envolvente", 1, "ud", $"{Enclosure.KindName(e.Kind)}{(e.DoubleFront ? " de doble frente (puerta delantera y trasera)" : "")} {N(e.Width)}×{N(e.Height)}×{N(e.Depth)} mm, {e.Ip}{(e.Doors > 1 ? ", 2 hojas" : "")}{(e.Series is null ? "" : $" ({e.Series})")}", "", e.Reference is null ? "" : $"{e.Brand} {e.Reference}"));
        if (e.Plinth)
            rows.Add(("Envolvente", 1, "ud", $"Zócalo de 100 mm para {N(e.Width)}×{N(e.Depth)} mm", "", ""));
        rows.Add(("Envolvente", e.DoubleFront ? 2 : 1, "ud", $"Placa de montaje galvanizada {N(e.PlateWidth)}×{N(e.PlateHeight)} mm", "", ""));
        if (e.FanFlow > 0 && !doc.Devices.Any(d => d.AirFlow > 0 && d.Location != DeviceLocation.Field))
            rows.Add(("Envolvente", 1, "ud", $"Ventilador con filtro {N(e.FanFlow)} m³/h y rejilla de salida", "", ""));

        foreach (var g in doc.Devices.Where(d => d.Location != DeviceLocation.Field && d.Kind != "regleta")
                     .GroupBy(d => (d.Description, d.Reference))
                     .OrderBy(g => SchematicImport.Order(g.First().Kind)).ThenBy(g => g.First().Tag, TagComparer.Instance))
        {
            var first = g.First();
            var group = DeviceLibrary.IsEnclosureAccessory(first.Kind)
                ? (first.Kind == "prensaestopas" ? "Entrada de cables" : "Ventilación")
                : first.Location == DeviceLocation.Door ? "Puerta" : "Aparamenta";
            rows.Add((group, g.Count(), "ud", g.Key.Description, string.Join(", ", g.Select(d => d.Tag).OrderBy(t => t, TagComparer.Instance)), g.Key.Reference));
            foreach (var acc in g.SelectMany(d => d.Accessories).GroupBy(a => a))
                rows.Add((group, acc.Count(), "ud", acc.Key, string.Join(", ", g.Select(d => d.Tag)), ""));
        }

        // Regletas: bornes por sección, tapas y topes.
        var strips = doc.Devices.Where(d => d.Kind == "regleta").ToList();
        if (strips.Count > 0)
        {
            var bySection = new Dictionary<double, int>();
            foreach (var s in strips)
                foreach (var label in s.Terminals.Select(t => t.Label).Distinct())
                {
                    var sec = doc.Wires.Where(w => (w.From.Tag == s.Tag && w.From.Terminal == label) || (w.To.Tag == s.Tag && w.To.Terminal == label))
                        .Select(w => w.Section).DefaultIfEmpty(1.5).Max();
                    var field = doc.Cables.Where(c => c.Terminals.Contains($"{s.Tag}:{label}")).Select(c => c.Section).DefaultIfEmpty(0).Max();
                    var size = DeviceLibrary.StripTerminalSection(Math.Max(sec, field));
                    bySection[size] = bySection.GetValueOrDefault(size) + 1;
                }
            foreach (var (sec, count) in bySection.OrderBy(k => k.Key))
                rows.Add(("Bornes", count, "ud", $"Borne de paso de carril {N(sec)} mm²", string.Join(", ", strips.Select(s => s.Tag)), ""));
            rows.Add(("Bornes", strips.Count, "ud", "Tapa final de borne", "", ""));
            rows.Add(("Bornes", 2 * strips.Count, "ud", "Tope final de carril", "", ""));
            rows.Add(("Bornes", strips.Sum(s => s.Terminals.Count / 2), "ud", "Marcador de borne", "", ""));
            if (doc.Bridges.Count > 0)
                rows.Add(("Bornes", doc.Bridges.Count, "ud", "Puente enchufable de 2 polos", string.Join(", ", doc.Bridges.Select(b => b.Strip).Distinct()), ""));
        }

        // Carril y canaletas (barras de 2 m).
        if (doc.Rails.Count > 0)
            rows.Add(("Montaje", Math.Round(doc.Rails.Sum(r => r.Length) / 1000, 2), "m", "Carril DIN simétrico 35×7,5 mm perforado", "", ""));
        foreach (var g in doc.Ducts.GroupBy(k => (k.Width, k.Depth, k.Reference, k.Style)))
        {
            var model = DuctCatalog.Find(g.Key.Reference);
            var what = g.Key.Style switch
            {
                DuctStyle.BandejaRejilla or DuctStyle.BandejaPerforada => $"{DuctModel.StyleName(g.Key.Style)} {N(g.Key.Width)}×{N(g.Key.Depth)} mm",
                _ => $"{DuctModel.StyleName(g.Key.Style)}{(model is null ? " gris" : "")} {N(g.Key.Width)}×{N(g.Key.Depth)} mm con tapa",
            };
            rows.Add(("Montaje", Math.Round(g.Sum(k => k.Length) / 1000, 2), "m", what, "", model?.FullReference ?? ""));
        }

        // Conductores por calibre (+10 % de recortes) y los terminales que van con cada calibre.
        var unit = doc.GaugeUnit;
        foreach (var g in doc.Wires.GroupBy(w => (w.Section, w.Color)).OrderByDescending(g => g.Key.Section))
            rows.Add(("Cableado", Math.Ceiling(g.Sum(w => w.Length) * 1.1 / 1000), "m", $"{WireGauge.ConductorName(g.Key.Section, unit)} {g.Key.Color.ToLowerInvariant()}", Potentials(g), ""));
        foreach (var (t, count) in WireGauge.Terminals(doc))
            rows.Add(("Terminales", count, "ud", t.Description, "", ""));
        if (doc.Wires.Count > 0)
            rows.Add(("Cableado", 2 * doc.Wires.Count, "ud", "Marcador de hilo (número de potencial)", "", ""));
        foreach (var c in doc.Cables)
            rows.Add(("Cables de campo", 1, "ud", $"Manguera {c.Designation} mm² hacia {c.Target} (longitud según obra)", c.Tag, ""));
        var glands = doc.Devices.Count(d => d.Kind == "prensaestopas" && d.Location != DeviceLocation.Field);
        if (doc.Cables.Count > glands)
            rows.Add(("Cables de campo", doc.Cables.Count - glands, "ud", glands == 0 ? "Prensaestopas para la entrada de cables" : "Prensaestopas que faltan por colocar (uno por cable de campo)", "", ""));

        var table = rows.Select((r, i) => (IReadOnlyList<string>)[(i + 1).ToString(), r.Group, N(r.Qty), r.Unit, r.Desc, r.Tags, r.Ref]).ToList();
        return new ReportTable("Lista de materiales", ["Pos.", "Grupo", "Cant.", "Ud.", "Descripción", "Designaciones", "Referencia"], table);
    }

    private static string Potentials(IEnumerable<PanelWire> wires)
    {
        var numbers = wires.Select(w => w.Number).Distinct().OrderBy(n => int.TryParse(n, out var i) ? i : int.MaxValue).ThenBy(n => n).ToList();
        return numbers.Count <= 12 ? string.Join(", ", numbers) : $"{string.Join(", ", numbers.Take(12))}… ({numbers.Count} potenciales)";
    }

    /// <summary>Metros de cable por calibre (todos los colores juntos, con +10 % de recortes), para pedir bobinas.</summary>
    public static ReportTable WireByGauge(PanelDocument doc)
    {
        var rows = doc.Wires.GroupBy(w => w.Section).OrderByDescending(g => g.Key).Select(g => (IReadOnlyList<string>)
        [
            WireGauge.Label(g.Key, doc.GaugeUnit), g.Count().ToString(), N(g.Sum(w => w.Length) / 1000, "0.0"), N(Math.Ceiling(g.Sum(w => w.Length) * 1.1 / 1000), "0"),
            string.Join(", ", g.Select(w => w.Color.ToLowerInvariant()).Distinct()),
            Origin(doc, g),
        ]).ToList();
        return new ReportTable("Cable por calibre", ["Calibre", "Hilos", "Largo (m)", "A pedir +10 % (m)", "Colores", "Calibre fijado por"], rows);
    }

    private static string Origin(PanelDocument doc, IEnumerable<PanelWire> wires)
    {
        var parts = new List<string>();
        foreach (var w in wires)
            parts.Add(doc.SectionByWire.ContainsKey(w.Number) ? "usted (por potencial)"
                : doc.SectionByKind.TryGetValue(w.Kind, out var k) && k > 0 ? $"usted ({KindName(w.Kind)})"
                : "cálculo del esquema");
        return string.Join(", ", parts.Distinct());
    }

    public static string KindName(WireKind k) => k switch
    {
        WireKind.Potencia => "potencia",
        WireKind.Neutro => "neutro",
        WireKind.Mando => "mando CA",
        WireKind.MandoDc => "mando CC",
        _ => "tierra",
    };

    /// <summary>Lista de cableado de-a (lo que necesita el montador o una máquina de corte y marcado).</summary>
    public static ReportTable WireList(PanelDocument doc)
    {
        var rows = doc.Wires
            .OrderBy(w => int.TryParse(w.Number, out var n) ? n : -1).ThenBy(w => w.Number)
            .Select((w, i) => (IReadOnlyList<string>)
            [
                (i + 1).ToString(), w.Number, w.From.ToString(), w.To.ToString(), WireGauge.Label(w.Section, doc.GaugeUnit), w.Color, N(w.Length, "0"), N(w.Reserve, "0"), w.Kind.ToString(),
            ]).ToList();
        return new ReportTable("Lista de cableado", ["Nº", "Hilo", "Desde", "Hasta", "Calibre", "Color", "Longitud (mm)", "De ella, reserva (mm)", "Tipo"], rows);
    }

    /// <summary>Plano de bornes: cada borne de regleta, qué hilo le llega por dentro y qué cable sale por fuera.</summary>
    public static ReportTable TerminalPlan(PanelDocument doc)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var s in doc.Devices.Where(d => d.Kind == "regleta").OrderBy(d => d.Tag, TagComparer.Instance))
            foreach (var label in s.Terminals.Select(t => t.Label).Distinct())
            {
                var key = new WireEnd(s.Tag, label);
                var inner = doc.Wires.Where(w => w.From == key || w.To == key).ToList();
                var others = string.Join(", ", inner.Select(w => w.From == key ? w.To.ToString() : w.From.ToString()));
                var number = inner.FirstOrDefault()?.Number ?? "";
                var cable = doc.Cables.FirstOrDefault(c => c.Terminals.Contains(key.ToString()));
                var bridges = doc.Bridges.Where(b => b.Strip.Equals(s.Tag, StringComparison.OrdinalIgnoreCase) && (b.A == label || b.B == label))
                    .Select(b => b.A == label ? b.B : b.A).ToList();
                if (number.Length == 0 && bridges.Count > 0)
                    number = doc.Wires.FirstOrDefault(w => bridges.Any(o => w.From == new WireEnd(s.Tag, o) || w.To == new WireEnd(s.Tag, o)))?.Number ?? "";
                if (inner.Count == 0 && cable is null && bridges.Count == 0) others = "(reserva)";
                rows.Add([s.Tag, label, number, others, cable?.Tag ?? "", cable?.Target ?? "", bridges.Count == 0 ? "" : "↔ " + string.Join(", ", bridges)]);
            }
        return new ReportTable("Plano de bornes", ["Regleta", "Borne", "Hilo", "Interior (hacia)", "Cable", "Exterior (hacia)", "Puente con"], rows);
    }

    public static ReportTable CableList(PanelDocument doc)
    {
        var rows = doc.Cables.Select(c => (IReadOnlyList<string>)[c.Tag, c.Designation + " mm²", string.Join(", ", c.Terminals), c.Target, c.Description]).ToList();
        return new ReportTable("Cables de campo", ["Cable", "Tipo", "Bornes del tablero", "Destino", "Descripción"], rows);
    }

    /// <summary>Resumen de cifras para la cabecera de las listas.</summary>
    public static string Summary(PanelDocument doc)
    {
        var meters = doc.Wires.Sum(w => w.Length) / 1000;
        var th = PanelChecks.Thermal(doc);
        var where = doc.Enclosure.DoubleFront
            ? $"doble frente: {doc.PlateOf(false).Count()} aparatos delante y {doc.PlateOf(true).Count()} detrás · {doc.OnDoor.Count()} en puertas"
            : $"{doc.OnPlate.Count()} aparatos en placa · {doc.OnDoor.Count()} en puerta";
        return $"{where} · {doc.Wires.Count} hilos ({N(meters, "0.0")} m) · " +
               $"{doc.Devices.Where(d => d.Kind == "regleta").Sum(d => d.Terminals.Count / 2)} bornes · {N(th.PowerW, "0")} W · ≈{N(th.InsideC, "0")} °C dentro";
    }
}
