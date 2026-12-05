namespace Simulador.Tableros.Model;

/// <summary>
/// Lo que se leyó de un plano eléctrico (PDF) y se guarda con el tablero: los aparatos del plano con sus bornes, los
/// hilos y los cables de campo. Sirve para trabajar de dos maneras:
/// <list type="bullet">
/// <item>Desde el plano: el programa monta y acomoda todo (cada aparato queda enlazado con el suyo del plano) y
/// después se mueve a mano.</item>
/// <item>Desde el tablero: se arma el panel primero (aparatos de la librería, a mano) y después se dice, uno a uno,
/// qué aparato del plano es cada uno. Los hilos del plano aparecen entre los aparatos enlazados.</item>
/// </list>
/// </summary>
public sealed class PlanReference
{
    /// <summary>Nombre del PDF.</summary>
    public string FileName { get; set; } = "";
    /// <summary>Aparatos tal como salen del plano (designación, tipo, descripción, referencia y bornes).</summary>
    public List<PanelDevice> Devices { get; set; } = [];
    /// <summary>Hilos del plano, de borne a borne, con las designaciones del plano.</summary>
    public List<PanelWire> Wires { get; set; } = [];
    public List<FieldCable> Cables { get; set; } = [];

    public PanelDevice? Find(string tag) => Devices.FirstOrDefault(d => string.Equals(d.Tag, tag, StringComparison.OrdinalIgnoreCase));

    /// <summary>Copia lo leído del plano (los aparatos se copian, para que moverlos en el tablero no cambie el plano).</summary>
    public static PlanReference From(PanelDocument doc, string fileName)
    {
        var copy = doc.Clone();
        return new PlanReference
        {
            FileName = fileName,
            Devices = copy.Devices,
            Wires = copy.Wires,
            Cables = copy.Cables,
        };
    }
}

/// <summary>Enlaza los aparatos del tablero con los del plano y rehace los hilos entre los enlazados.</summary>
public static class PlanLinker
{
    /// <summary>Guarda el plano en el tablero. Con <paramref name="linkAll"/> cada aparato queda enlazado con el suyo.</summary>
    public static void Attach(PanelDocument doc, PlanReference plan, bool linkAll)
    {
        doc.Plan = plan;
        if (linkAll)
            foreach (var d in doc.Devices)
                if (plan.Find(d.Tag) is not null) d.PlanTag = plan.Find(d.Tag)!.Tag;
    }

    /// <summary>Aparato del tablero enlazado con la designación del plano (o null).</summary>
    public static PanelDevice? LinkedTo(PanelDocument doc, string planTag) =>
        doc.Devices.FirstOrDefault(d => string.Equals(d.PlanTag, planTag, StringComparison.OrdinalIgnoreCase));

    /// <summary>Aparatos del plano que todavía no tienen aparato en el tablero.</summary>
    public static IEnumerable<PanelDevice> Unlinked(PanelDocument doc) =>
        doc.Plan is null ? [] : doc.Plan.Devices.Where(p => LinkedTo(doc, p.Tag) is null);

    /// <summary>
    /// Dice que <paramref name="device"/> es, en el plano, el aparato <paramref name="planTag"/>: toma su designación
    /// y los bornes que le falten (sin mover el aparato ni cambiar el modelo elegido). Si otro aparato estaba enlazado
    /// con esa designación, deja de estarlo.
    /// </summary>
    public static string Link(PanelDocument doc, PanelDevice device, string planTag)
    {
        if (doc.Plan?.Find(planTag) is not { } p) return $"{planTag} no está en el plano.";
        var before = device.Tag;
        if (LinkedTo(doc, p.Tag) is { } old && old != device) old.PlanTag = null;
        // Otro aparato del tablero con la misma designación: se le pone otra libre para que no se confundan.
        foreach (var other in doc.Devices.Where(o => o != device && string.Equals(o.Tag, p.Tag, StringComparison.OrdinalIgnoreCase)).ToList())
            other.Tag = FreeTag(doc, other.Tag);
        device.PlanTag = p.Tag;
        device.Tag = p.Tag;
        if (string.IsNullOrWhiteSpace(device.Description) || device.Kind == "aparato") device.Description = p.Description;
        if (string.IsNullOrWhiteSpace(device.Reference)) device.Reference = p.Reference;
        if (device.RatedA <= 0) device.RatedA = p.RatedA;
        // Bornes del plano que el aparato no tiene: se añaden repartidos por su lado (arriba o abajo).
        var missing = p.Terminals.Where(t => device.Terminal(t.Label) is null).ToList();
        foreach (var t in missing)
            device.Terminals.Add(new DeviceTerminal { Label = t.Label, Side = t.Side, Slot = t.Slot });
        if (missing.Count > 0) Respread(device);
        Rewire(doc);
        return before.Equals(p.Tag, StringComparison.OrdinalIgnoreCase)
            ? $"{p.Tag} enlazado con el plano"
            : $"{before} es {p.Tag} en el plano: enlazado";
    }

    /// <summary>Quita el enlace (el aparato se queda donde está, con su designación, pero sin los hilos del plano).</summary>
    public static void Unlink(PanelDocument doc, PanelDevice device)
    {
        device.PlanTag = null;
        Rewire(doc);
    }

    /// <summary>Pone en el tablero un aparato del plano que falta (en el primer hueco libre de la cara indicada) y lo enlaza.</summary>
    public static PanelDevice AddFromPlan(PanelDocument doc, string planTag, bool rear)
    {
        var p = doc.Plan?.Find(planTag) ?? throw new ArgumentException($"{planTag} no está en el plano.");
        var d = PanelDocument.FromJson(new PanelDocument { Devices = [p] }.ToJson()).Devices[0];
        d.Id = Guid.NewGuid();
        d.Rear = rear && doc.Enclosure.DoubleFront;
        if (d.Location is not (DeviceLocation.Door or DeviceLocation.Field)) d.Location = DeviceLocation.Plate;
        foreach (var other in doc.Devices.Where(o => string.Equals(o.Tag, d.Tag, StringComparison.OrdinalIgnoreCase)).ToList())
            other.Tag = FreeTag(doc, other.Tag);
        if (LinkedTo(doc, p.Tag) is { } old) old.PlanTag = null;
        d.PlanTag = p.Tag;
        doc.Devices.Add(d);
        if (d.Location != DeviceLocation.Field) AutoLayout.PlaceInFreeSpot(doc, d);
        Rewire(doc);
        return d;
    }

    /// <summary>
    /// Enlaza solos los que está claro: misma designación, o la misma referencia de fabricante cuando solo hay uno
    /// de cada lado. Devuelve cuántos enlazó.
    /// </summary>
    public static int AutoLink(PanelDocument doc)
    {
        if (doc.Plan is null) return 0;
        var n = 0;
        foreach (var p in Unlinked(doc).ToList())
        {
            var free = doc.Devices.Where(d => d.PlanTag is null && d.Location != DeviceLocation.Field && !DeviceLibrary.IsEnclosureAccessory(d.Kind)).ToList();
            var byTag = free.FirstOrDefault(d => string.Equals(d.Tag, p.Tag, StringComparison.OrdinalIgnoreCase) && Compatible(d, p));
            var byRef = byTag ?? (p.Reference is { Length: > 0 } r
                ? Single(free.Where(d => string.Equals(d.Reference, r, StringComparison.OrdinalIgnoreCase)), Unlinked(doc).Count(o => string.Equals(o.Reference, r, StringComparison.OrdinalIgnoreCase)))
                : null);
            if (byRef is null) continue;
            byRef.PlanTag = p.Tag;
            byRef.Tag = p.Tag;
            var missing = p.Terminals.Where(t => byRef.Terminal(t.Label) is null).ToList();
            foreach (var t in missing)
                byRef.Terminals.Add(new DeviceTerminal { Label = t.Label, Side = t.Side, Slot = t.Slot });
            if (missing.Count > 0) Respread(byRef);
            n++;
        }
        if (n > 0) Rewire(doc);
        return n;

        static PanelDevice? Single(IEnumerable<PanelDevice> candidates, int planCount)
        {
            var list = candidates.ToList();
            return list.Count == 1 && planCount == 1 ? list[0] : null;
        }
    }

    /// <summary>Mismo tipo o uno de los dos genérico (un aparato de librería puede llevar otro tipo que el leído).</summary>
    private static bool Compatible(PanelDevice d, PanelDevice p) =>
        d.Kind == p.Kind || d.Kind == "aparato" || p.Kind == "aparato" || !string.IsNullOrEmpty(d.Reference);

    /// <summary>
    /// Rehace los hilos del tablero con los del plano, solo entre aparatos enlazados (y regletas). Cada potencial se
    /// cablea en cadena según dónde están ahora los aparatos.
    /// </summary>
    public static void Rewire(PanelDocument doc)
    {
        if (doc.Plan is not { } plan || doc.Schematic is not null) return;
        var toDoc = doc.Devices.Where(d => d.PlanTag is not null)
            .GroupBy(d => d.PlanTag!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Tag, StringComparer.OrdinalIgnoreCase);
        var nets = new Dictionary<string, PanelNet>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in plan.Wires)
        {
            if (!nets.TryGetValue(w.Number, out var net))
                nets[w.Number] = net = new PanelNet { Number = w.Number, Kind = w.Kind, Section = w.Section };
            foreach (var e in new[] { w.From, w.To })
                if (toDoc.TryGetValue(e.Tag, out var tag) && !net.Ends.Any(x => x.Tag == tag && x.Terminal == e.Terminal))
                    net.Ends.Add(new WireEnd(tag, e.Terminal));
        }
        doc.Wires = DuctRouter.BuildWires(doc, nets.Values);
        doc.Cables = plan.Cables
            .Where(c => c.Terminals.Count == 0 || c.Terminals.Any(t => toDoc.ContainsKey(t.Split(':')[0])))
            .Select(c => new FieldCable
            {
                Tag = c.Tag, Target = c.Target, Description = c.Description, Cores = c.Cores, WithPe = c.WithPe, Section = c.Section,
                Terminals = c.Terminals.Select(t => t.Split(':') is [var s, var b] && toDoc.TryGetValue(s, out var ds) ? $"{ds}:{b}" : t).ToList(),
            }).ToList();
    }

    /// <summary>Reparte los bornes de cada lado a lo ancho del aparato.</summary>
    private static void Respread(PanelDevice d)
    {
        foreach (var side in new[] { TerminalSide.Top, TerminalSide.Bottom })
        {
            var list = d.Terminals.Where(t => t.Side == side).ToList();
            for (var i = 0; i < list.Count; i++) list[i].Slot = (i + 0.5) / list.Count;
        }
    }

    private static string FreeTag(PanelDocument doc, string tag)
    {
        var prefix = new string(tag.TakeWhile(c => !char.IsDigit(c)).ToArray()).TrimEnd('-');
        if (prefix.Length == 0) prefix = "A";
        var n = 1;
        while (doc.FindTag($"{prefix}{n}") is not null || doc.Plan?.Find($"{prefix}{n}") is not null) n++;
        return $"{prefix}{n}";
    }
}

/// <summary>Armario en el que se monta lo leído del plano.</summary>
/// <param name="Auto">true = el programa elige el más pequeño en el que cabe todo.</param>
/// <param name="Catalog">Modelo de la librería de armarios (null = medida a mano).</param>
public sealed record EnclosureChoice(bool Auto, EnclosureModel? Catalog, double Width, double Height, double Depth, bool DoubleFront)
{
    /// <summary>Lo coloca todo en este armario, rehace los hilos y pone el ventilador si hace falta. false = no cabe todo.</summary>
    public bool ArrangeIn(PanelDocument doc)
    {
        var e = doc.Enclosure;
        e.DoubleFront = DoubleFront;
        bool fits;
        if (Auto)
        {
            e.ClearCatalog();
            fits = AutoLayout.Arrange(doc);
        }
        else
        {
            if (Catalog is { } m) m.ApplyTo(e);
            else
            {
                e.ClearCatalog();
                (e.Width, e.Height, e.Depth) = (Width, Height, Depth);
                e.Kind = Height >= 1800 ? EnclosureKind.ArmarioDePie : EnclosureKind.MuralMetalico;
                e.Plinth = Height >= 1800;
            }
            e.AgainstWall = !DoubleFront && e.Kind != EnclosureKind.ArmarioDePie;
            fits = AutoLayout.Arrange(doc, chooseEnclosure: false);
        }
        PlanLinker.Rewire(doc);
        PanelBuilder.SuggestFan(doc);
        return fits;
    }
}
