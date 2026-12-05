using Simulador.Core.Editing;

namespace Simulador.Tableros.Model;

/// <summary>Punto del objeto que se coloca en la cota escrita: una esquina, el centro de un lado o el centro.</summary>
public enum Grip { TopLeft, Top, TopRight, Left, Center, Right, BottomLeft, Bottom, BottomRight }

/// <summary>Cómo alinear varios objetos (con el primero que se seleccionó).</summary>
public enum AlignKind { Left, CenterX, Right, Top, CenterY, Bottom }

/// <summary>
/// Colocación exacta de aparatos, carriles y canaletas: posición de un punto de agarre en mm, copias en fila a una
/// distancia dada, alinear y repartir. Lo bloqueado (clic derecho › Bloquear posición) no se mueve.
/// </summary>
public static class Placement
{
    public static readonly string[] GripNames =
        ["Arriba izquierda", "Arriba centro", "Arriba derecha", "Centro izquierda", "Centro", "Centro derecha", "Abajo izquierda", "Abajo centro", "Abajo derecha"];

    /// <summary>Esquina superior izquierda y medida (mm) en la vista de frente.</summary>
    public static (double X, double Y, double W, double H)? Box(object item) => item switch
    {
        PanelDevice d => (d.X, d.Y, d.Width, d.Height),
        DinRail r => (r.X, r.Y, r.Length, DinRail.RailHeight),
        Duct k => (k.X, k.Y, k.W, k.H),
        _ => null,
    };

    private static (double Fx, double Fy) Factor(Grip g) => ((int)g % 3 * 0.5, (int)g / 3 * 0.5);

    /// <summary>Posición del punto de agarre.</summary>
    public static (double X, double Y) Get(object item, Grip grip)
    {
        var (x, y, w, h) = Box(item) ?? (0, 0, 0, 0);
        var (fx, fy) = Factor(grip);
        return (x + w * fx, y + h * fy);
    }

    /// <summary>Lleva el punto de agarre a (x, y). false si está bloqueado.</summary>
    public static bool Set(object item, Grip grip, double x, double y)
    {
        if (item is ILockable { LockPosition: true } || Box(item) is not { } b) return false;
        var (fx, fy) = Factor(grip);
        MoveTo(item, Math.Round(x - b.W * fx, 1), Math.Round(y - b.H * fy, 1));
        return true;
    }

    private static void MoveTo(object item, double x, double y)
    {
        switch (item)
        {
            case PanelDevice d: d.X = x; d.Y = y; break;
            case DinRail r: r.X = x; r.Y = y; break;
            case Duct k: k.X = x; k.Y = y; break;
        }
    }

    private static void MoveBy(object item, double dx, double dy)
    {
        if (Box(item) is { } b) MoveTo(item, Math.Round(b.X + dx, 1), Math.Round(b.Y + dy, 1));
    }

    /// <summary>
    /// Copias en fila: <paramref name="count"/> copias más, cada una <paramref name="dx"/>, <paramref name="dy"/> mm
    /// más allá de la anterior. Los aparatos toman el siguiente nombre libre (KM1 → KM2…). Devuelve las copias.
    /// </summary>
    public static List<object> Repeat(PanelDocument doc, object item, int count, double dx, double dy)
    {
        var copies = new List<object>();
        for (var i = 1; i <= count; i++)
        {
            object copy;
            switch (Duplicar.Clonar(item))
            {
                case PanelDevice d:
                    d.Id = Guid.NewGuid();
                    d.Tag = Duplicar.SiguienteNombre(d.Tag, t => doc.Devices.Any(o => string.Equals(o.Tag, t, StringComparison.OrdinalIgnoreCase)));
                    d.PlanTag = null;
                    d.LockPosition = false;
                    doc.Devices.Add(d);
                    copy = d;
                    break;
                case DinRail r:
                    r.Id = Guid.NewGuid();
                    r.LockPosition = false;
                    doc.Rails.Add(r);
                    copy = r;
                    break;
                case Duct k:
                    k.Id = Guid.NewGuid();
                    k.LockPosition = false;
                    doc.Ducts.Add(k);
                    copy = k;
                    break;
                default:
                    return copies;
            }
            MoveBy(copy, dx * i, dy * i);
            copies.Add(copy);
        }
        return copies;
    }

    /// <summary>Alinea todos con el primero. Devuelve cuántos se movieron.</summary>
    public static int Align(IReadOnlyList<object> items, AlignKind kind)
    {
        if (items.Count < 2 || Box(items[0]) is not { } a) return 0;
        var moved = 0;
        foreach (var item in items.Skip(1))
        {
            if (item is ILockable { LockPosition: true } || Box(item) is not { } b) continue;
            var (x, y) = kind switch
            {
                AlignKind.Left => (a.X, b.Y),
                AlignKind.CenterX => (a.X + a.W / 2 - b.W / 2, b.Y),
                AlignKind.Right => (a.X + a.W - b.W, b.Y),
                AlignKind.Top => (b.X, a.Y),
                AlignKind.CenterY => (b.X, a.Y + a.H / 2 - b.H / 2),
                _ => (b.X, a.Y + a.H - b.H),
            };
            if (Math.Abs(x - b.X) < 0.01 && Math.Abs(y - b.Y) < 0.01) continue;
            MoveTo(item, Math.Round(x, 1), Math.Round(y, 1));
            moved++;
        }
        return moved;
    }

    /// <summary>
    /// Reparte con el mismo hueco entre uno y otro, dejando quietos el primero y el último (en el sentido elegido).
    /// Con <paramref name="gap"/> se fija el hueco en mm y solo queda quieto el primero.
    /// </summary>
    public static int Distribute(IReadOnlyList<object> items, bool horizontal, double? gap = null)
    {
        var list = items.Where(i => Box(i) is not null).OrderBy(i => horizontal ? Box(i)!.Value.X : Box(i)!.Value.Y).ToList();
        if (list.Count < (gap is null ? 3 : 2)) return 0;
        double Start(object o) => horizontal ? Box(o)!.Value.X : Box(o)!.Value.Y;
        double Size(object o) => horizontal ? Box(o)!.Value.W : Box(o)!.Value.H;
        var step = gap ?? (Start(list[^1]) + Size(list[^1]) - Start(list[0]) - list.Sum(Size)) / (list.Count - 1);
        var pos = Start(list[0]) + Size(list[0]) + step;
        var moved = 0;
        foreach (var item in list.Skip(1).Take(gap is null ? list.Count - 2 : list.Count - 1))
        {
            if (item is not ILockable { LockPosition: true })
            {
                var b = Box(item)!.Value;
                MoveTo(item, horizontal ? Math.Round(pos, 1) : b.X, horizontal ? b.Y : Math.Round(pos, 1));
                moved++;
            }
            pos = Start(item) + Size(item) + step;
        }
        return moved;
    }
}

/// <summary>Rama del árbol del armario: texto, el objeto que representa (null = carpeta) y sus hijos.</summary>
public sealed record CabinetNode(string Text, object? Item, IReadOnlyList<CabinetNode> Children);

/// <summary>
/// Árbol del armario: envolvente → placa (carriles con sus aparatos, aparatos fuera de carril, canaletas) → puerta →
/// techo, suelo y laterales → aparatos de campo. Así se encuentra cualquier cosa sin buscarla en el dibujo.
/// </summary>
public static class CabinetTree
{
    public static CabinetNode Build(PanelDocument doc)
    {
        var e = doc.Enclosure;
        var title = e.Reference is not null ? $"{e.Brand} {e.Reference}" : "Envolvente";
        var root = new List<CabinetNode>();
        foreach (var rear in doc.Enclosure.DoubleFront ? new[] { false, true } : [false])
        {
            var side = doc.Enclosure.DoubleFront ? (rear ? " trasera" : " frontal") : "";
            root.Add(Plate(doc, rear, "Placa de montaje" + side));
            var door = doc.DoorOf(rear).OrderBy(d => d.Y).ThenBy(d => d.X).Select(Leaf).ToList();
            root.Add(new CabinetNode($"Puerta{side} ({door.Count})", null, door));
        }
        var walls = new List<CabinetNode>();
        foreach (var face in new[] { DeviceLocation.Roof, DeviceLocation.Floor, DeviceLocation.LeftSide, DeviceLocation.RightSide })
        {
            var items = doc.OnWall(face).OrderBy(d => d.X).Select(Leaf).ToList();
            if (items.Count > 0) walls.Add(new CabinetNode($"{face.Name()} ({items.Count})", null, items));
        }
        root.Add(new CabinetNode($"Techo, suelo y laterales ({walls.Sum(w => w.Children.Count)})", null, walls));
        var field = doc.InField.OrderBy(d => d.Tag, StringComparer.OrdinalIgnoreCase).Select(Leaf).ToList();
        if (field.Count > 0) root.Add(new CabinetNode($"Fuera del tablero ({field.Count})", null, field));
        return new CabinetNode($"{title} · {e.Height:0} × {e.Width:0} × {e.Depth:0} mm", null, root);
    }

    private static CabinetNode Plate(PanelDocument doc, bool rear, string name)
    {
        var devices = doc.PlateOf(rear).ToList();
        var used = new HashSet<PanelDevice>();
        var children = new List<CabinetNode>();
        var n = 0;
        foreach (var r in doc.RailsOf(rear).OrderBy(r => r.Y).ThenBy(r => r.X))
        {
            n++;
            var on = devices.Where(d => !used.Contains(d) && d.OnRail && Math.Abs(d.Y + d.Height / 2 - r.CenterY) < 20 && d.X + d.Width > r.X && d.X < r.X + r.Length)
                .OrderBy(d => d.X).ToList();
            used.UnionWith(on);
            children.Add(new CabinetNode($"Carril {n} · {r.Length:0} mm · {on.Count} aparatos", r, on.Select(Leaf).ToList()));
        }
        var loose = devices.Where(d => !used.Contains(d)).OrderBy(d => d.Y).ThenBy(d => d.X).Select(Leaf).ToList();
        if (loose.Count > 0) children.Add(new CabinetNode($"Fuera de carril ({loose.Count})", null, loose));
        var ducts = doc.DuctsOf(rear).OrderBy(k => k.Vertical).ThenBy(k => k.Y).ThenBy(k => k.X)
            .Select(k => new CabinetNode($"{(k.Vertical ? "Vertical" : "Horizontal")} {k.Length:0} mm · {k.Model?.FullReference ?? k.SizeText}", k, [])).ToList();
        if (ducts.Count > 0) children.Add(new CabinetNode($"Canaletas ({ducts.Count})", null, ducts));
        return new CabinetNode($"{name} ({devices.Count})", null, children);
    }

    private static CabinetNode Leaf(PanelDevice d) =>
        new($"{(string.IsNullOrWhiteSpace(d.Tag) ? "?" : d.Tag)} · {(d.Reference is { Length: > 0 } r ? r : d.Description)}", d, []);
}
