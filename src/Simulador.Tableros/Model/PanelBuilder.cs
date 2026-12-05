using Simulador.Electrico.Engine.Model;

namespace Simulador.Tableros.Model;

/// <summary>Crea o actualiza un tablero a partir de un esquema eléctrico.</summary>
public static class PanelBuilder
{
    /// <summary>Tablero nuevo: aparatos del esquema, barra de tierra, distribución automática y cableado.</summary>
    public static PanelDocument FromSchematic(Schematic schematic)
    {
        var doc = new PanelDocument
        {
            Name = $"Tablero · {schematic.Name}",
            Description = $"Generado desde el esquema «{schematic.Name}».",
            Schematic = schematic.Clone(),
            // Tableros nuevos: un borne por cable de campo, con puentes.
            Strips = new StripSettings { Bridges = true },
        };
        var analysis = SchematicImport.Analyze(schematic, stripSettings: doc.Strips);
        doc.Devices.AddRange(analysis.Devices);
        doc.Cables.AddRange(analysis.Cables);
        if (analysis.Cables.Any(c => c.WithPe)) doc.Devices.Add(DeviceLibrary.Create("barra_pe", "PE"));
        AutoLayout.Arrange(doc);
        DuctRouter.Rebuild(doc);
        SuggestFan(doc);
        return doc;
    }

    /// <summary>
    /// Actualiza el tablero con una versión nueva del esquema: conserva la posición, medidas y referencia de los
    /// aparatos que siguen, coloca los nuevos en el primer hueco libre y quita los que ya no están.
    /// Devuelve un resumen de los cambios.
    /// </summary>
    public static string UpdateFromSchematic(PanelDocument doc, Schematic schematic)
    {
        var analysis = SchematicImport.Analyze(schematic, stripSettings: doc.Strips);
        var added = new List<string>();
        var removed = new List<string>();
        var kept = new List<PanelDevice>();
        foreach (var fresh in analysis.Devices)
        {
            var old = doc.FindTag(fresh.Tag);
            // Un aparato cambiado por un modelo de la librería sigue siendo el mismo aunque su tipo ya no sea el del esquema.
            var fromLibrary = old is not null && ManufacturerCatalog.Find(old.Reference) is not null;
            if (old is not null && (old.Kind == fresh.Kind || fromLibrary))
            {
                fresh.Id = old.Id;
                fresh.X = old.X;
                fresh.Y = old.Y;
                fresh.Reference = old.Reference;
                fresh.Location = old.Location;
                fresh.Rear = old.Rear;
                if (fromLibrary)
                {
                    fresh.Kind = old.Kind;
                    fresh.Description = old.Description;
                    fresh.HeatW = old.HeatW;
                    fresh.OnRail = old.OnRail;
                }
                if (fresh.Kind != "regleta")
                {
                    fresh.Width = old.Width;
                    fresh.Height = old.Height;
                    fresh.Depth = old.Depth;
                }
                kept.Add(fresh);
            }
            else
            {
                added.Add(fresh.Tag);
                kept.Add(fresh);
            }
        }
        // Lo que se añadió a mano (sin estar en el esquema) se queda.
        var manual = doc.Devices.Where(d => analysis.Devices.All(a => !a.Tag.Equals(d.Tag, StringComparison.OrdinalIgnoreCase))
                                            && (doc.Schematic is null || SchematicImport.Analyze(doc.Schematic, stripSettings: doc.Strips).Devices.All(a => !a.Tag.Equals(d.Tag, StringComparison.OrdinalIgnoreCase))))
            .ToList();
        foreach (var d in doc.Devices)
            if (analysis.Devices.All(a => !a.Tag.Equals(d.Tag, StringComparison.OrdinalIgnoreCase)) && !manual.Contains(d)) removed.Add(d.Tag);

        doc.Devices = [.. kept, .. manual];
        if (analysis.Cables.Any(c => c.WithPe) && doc.Devices.All(d => d.Kind != "barra_pe")) doc.Devices.Add(DeviceLibrary.Create("barra_pe", "PE"));
        foreach (var d in doc.Devices.Where(d => added.Contains(d.Tag))) AutoLayout.PlaceInFreeSpot(doc, d);
        doc.Cables = analysis.Cables;
        doc.Schematic = schematic.Clone();
        DuctRouter.Rebuild(doc);

        var parts = new List<string>();
        if (added.Count > 0) parts.Add($"añadidos {string.Join(", ", added)}");
        if (removed.Count > 0) parts.Add($"quitados {string.Join(", ", removed)}");
        return parts.Count == 0 ? "El tablero ya coincidía con el esquema; cableado regenerado." : "Tablero actualizado: " + string.Join("; ", parts) + ".";
    }

    /// <summary>Caudales habituales de ventiladores con filtro (m³/h).</summary>
    public static readonly double[] FanSizes = [20, 55, 100, 160, 230, 300, 550, 700];

    /// <summary>Si dentro se pasaría de la temperatura máxima, pone el ventilador normalizado que hace falta.</summary>
    public static void SuggestFan(PanelDocument doc)
    {
        doc.Enclosure.FanFlow = 0;
        var th = PanelChecks.Thermal(doc);
        if (th.InsideC <= doc.Enclosure.MaxInsideC || !double.IsFinite(th.FanNeededM3h)) return;
        doc.Enclosure.FanFlow = FanSizes.FirstOrDefault(f => f >= th.FanNeededM3h, FanSizes[^1]);
    }

    /// <summary>
    /// Pone los accesorios de la envolvente: un prensaestopas por cable de campo en el suelo (del tamaño del cable),
    /// y, si hace falta ventilación, el ventilador con filtro Rittal TopTherm que llega abajo en la puerta y su filtro
    /// de salida arriba. Quita antes los que se pusieron así (los que no tienen otra referencia se conservan).
    /// Devuelve un resumen.
    /// </summary>
    public static string AddEnclosureAccessories(PanelDocument doc)
    {
        doc.Devices.RemoveAll(d => d.Kind is "prensaestopas" && d.Location == DeviceLocation.Floor && d.Description.StartsWith("Prensaestopas metálico", StringComparison.Ordinal)
                                   || d.Kind is "ventilador" or "filtro_salida" && d.Reference.StartsWith("Rittal SK", StringComparison.Ordinal));
        var glands = 0;
        var n = 1;
        foreach (var c in doc.Cables)
        {
            var item = AccessoryCatalog.GlandFor(AccessoryCatalog.CableDiameter(c.Cores + (c.WithPe ? 1 : 0), c.Section));
            while (doc.FindTag($"WG{n}") is not null) n++;
            var d = DeviceLibrary.Create("prensaestopas", $"WG{n}");
            ManufacturerCatalog.Apply(d, item);
            d.Location = DeviceLocation.Floor;
            d.Description = $"{item.Description} (cable {c.Tag})";
            doc.Devices.Add(d);
            AutoLayout.PlaceAccessory(doc, d);
            glands++;
        }
        doc.Enclosure.FanFlow = 0;
        var th = PanelChecks.Thermal(doc);
        var fanText = "sin ventilador (no hace falta)";
        if (th.InsideC > doc.Enclosure.MaxInsideC && double.IsFinite(th.FanNeededM3h))
        {
            var fans = ManufacturerCatalog.OfBrand("Rittal").Where(i => i.Kind == "ventilador").OrderBy(i => i.AirFlow).ToList();
            var fan = fans.FirstOrDefault(f => f.AirFlow >= th.FanNeededM3h) ?? fans[^1];
            var outlet = ManufacturerCatalog.OfBrand("Rittal").FirstOrDefault(i => i.Kind == "filtro_salida" && i.Width == fan.Width);
            foreach (var (item, prefix) in new[] { (fan, "EV"), (outlet, "EV") })
            {
                if (item is null) continue;
                var k = 1;
                while (doc.FindTag($"{prefix}{k}") is not null) k++;
                var d = DeviceLibrary.Create(item.Kind, $"{prefix}{k}");
                ManufacturerCatalog.Apply(d, item);
                doc.Devices.Add(d);
                AutoLayout.PlaceAccessory(doc, d);
            }
            fanText = $"ventilador {fan.FullReference} ({fan.AirFlow:0} m³/h) abajo en la puerta y su filtro de salida arriba";
        }
        return $"Accesorios: {glands} prensaestopas en el suelo (uno por cable de campo) y {fanText}.";
    }

    /// <summary>Ejemplos: los esquemas de Instalaciones eléctricas convertidos en tableros.</summary>
    public static IReadOnlyList<(string Name, Func<PanelDocument> Create)> Examples { get; } =
    [
        ("Arranque directo con autorretención", () => FromExample("Arranque directo con autorretención")),
        ("Arranque estrella-triángulo", () => FromExample("Arranque estrella-triángulo")),
        ("Inversión de giro con enclavamiento", () => FromExample("Inversión de giro con enclavamiento")),
        ("Cuadro de vivienda con diferencial", () => FromExample("Cuadro de vivienda con diferencial y fuga a tierra")),
        ("Marcha-paro de motor con PLC", () => FromExample("Marcha-paro de motor con PLC")),
        ("Variador de frecuencia", () => FromExample("Variador de frecuencia: rampa y dos sentidos de giro")),
        ("Cintas transportadoras en cascada", () => FromExample("Cintas transportadoras en cascada")),
        ("Variador con ventilación, prensaestopas y canaletas de marca", VentilatedExample),
    ];

    /// <summary>Ejemplo del variador con canaletas Legrand Lina 25, bandeja Cablofil, prensaestopas y ventilador.</summary>
    private static PanelDocument VentilatedExample()
    {
        var doc = FromExample("Variador de frecuencia: rampa y dos sentidos de giro");
        doc.Name = "Variador con ventilación y prensaestopas";
        foreach (var k in doc.Ducts)
            DuctCatalog.All.FirstOrDefault(m => m.Series == "Lina 25" && m.Width == k.Width && m.Depth == k.Depth)?.ApplyTo(k);
        AddEnclosureAccessories(doc);
        // Ventilación en el lateral derecho: ventilador Pfannenberg abajo y su filtro de salida arriba.
        doc.Devices.RemoveAll(d => d.Kind is "ventilador" or "filtro_salida");
        {
            foreach (var reference in new[] { "Pfannenberg PF 22000", "Pfannenberg PFA 20000" })
            {
                var item = ManufacturerCatalog.Find(reference)!;
                var d = DeviceLibrary.Create(item.Kind, item.Kind == "ventilador" ? "EV1" : "EV2");
                ManufacturerCatalog.Apply(d, item);
                d.Location = DeviceLocation.RightSide;
                doc.Devices.Add(d);
                AutoLayout.PlaceAccessory(doc, d);
            }
        }
        return doc;
    }

    public static PanelDocument FromExample(string schematicName)
    {
        var ex = Simulador.Electrico.Engine.Model.Examples.All.First(e => e.Name == schematicName);
        return FromSchematic(ex.Create());
    }
}
