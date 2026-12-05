using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Simulador.Core.Editing;

namespace Simulador.Shared;

/// <summary>
/// Lo común de «Bloquear posición / tamaño» en los editores: las opciones del menú de clic derecho y el candado
/// que se dibuja sobre lo bloqueado. Archivo compartido (enlazado en cada módulo con interfaz).
/// </summary>
internal static class LockUi
{
    /// <summary>
    /// Opciones de bloqueo para el menú de clic derecho de <paramref name="items"/>.
    /// <paramref name="applied"/> recibe el texto del cambio (para deshacer y la barra de estado).
    /// Sin <paramref name="hasSize"/> (símbolos de tamaño fijo) solo se ofrece bloquear la posición.
    /// <paramref name="before"/> se llama justo antes del cambio (para guardar el punto de deshacer).
    /// </summary>
    public static IEnumerable<Control> MenuItems(IReadOnlyCollection<ILockable> items, Action<string> applied, bool hasSize = true, Action? before = null)
    {
        if (items.Count == 0) yield break;
        MenuItem Item(string header, LockCommand command, bool? check = null, string? tip = null)
        {
            var mi = new MenuItem { Header = header };
            if (check is { } c)
            {
                mi.ToggleType = MenuItemToggleType.CheckBox;
                mi.IsChecked = c;
            }
            if (tip is not null) ToolTip.SetTip(mi, tip);
            mi.Click += (_, _) =>
            {
                before?.Invoke();
                applied(ObjectLock.Apply(items, command));
            };
            return mi;
        }
        var pos = items.All(i => i.LockPosition);
        var size = items.All(i => i.LockSize);
        yield return Item("Bloquear posición", LockCommand.TogglePosition, pos,
            hasSize ? "No se puede mover: ni arrastrando, ni con las flechas, ni cambiando X/Y. Su tamaño sí se puede cambiar."
                    : "No se puede mover ni girar.");
        if (hasSize)
        {
            yield return Item("Bloquear tamaño", LockCommand.ToggleSize, size,
                "No se puede cambiar su ancho, alto ni largo. Se puede seguir moviendo.");
            if (!(pos && size))
                yield return Item("🔒 Bloquear todo", LockCommand.LockAll, tip: "Ni se mueve ni cambia de tamaño.");
        }
        if (items.Any(i => i.IsLocked()))
            yield return Item("🔓 Desbloquear", LockCommand.UnlockAll);
    }

    /// <summary>Submenú «🔒 Bloquear» con las opciones, para menús que ya tienen otras.</summary>
    public static MenuItem SubMenu(IReadOnlyCollection<ILockable> items, Action<string> applied, bool hasSize = true, Action? before = null)
    {
        var sub = new MenuItem { Header = items.Any(i => i.IsLocked()) ? "🔒 Bloqueo" : "🔒 Bloquear" };
        foreach (var c in MenuItems(items, applied, hasSize, before)) sub.Items.Add(c);
        return sub;
    }

    /// <summary>Menú de clic derecho con un título (no se puede pulsar) y las opciones de bloqueo.</summary>
    public static ContextMenu Menu(string title, IReadOnlyCollection<ILockable> items, Action<string> applied, bool hasSize = true, IEnumerable<Control>? more = null, Action? before = null)
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = title, IsEnabled = false });
        menu.Items.Add(new Separator());
        foreach (var c in MenuItems(items, applied, hasSize, before)) menu.Items.Add(c);
        if (more is not null)
        {
            var list = more.ToList();
            if (list.Count > 0) menu.Items.Add(new Separator());
            foreach (var c in list) menu.Items.Add(c);
        }
        return menu;
    }

    private static readonly IBrush BadgeBack = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255));
    private static readonly IBrush AllBrush = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
    private static readonly IBrush PosBrush = new SolidColorBrush(Color.FromRgb(0x1F, 0x5F, 0xBF));
    private static readonly IBrush SizeBrush = new SolidColorBrush(Color.FromRgb(0x7B, 0x3F, 0xA0));

    /// <summary>
    /// Dibuja un candado pequeño con su esquina superior derecha en <paramref name="topRight"/> (en píxeles).
    /// Rojo = todo bloqueado; azul con «P» = solo la posición; morado con «T» = solo el tamaño.
    /// </summary>
    public static void DrawBadge(DrawingContext ctx, Point topRight, ILockable o, double size = 13)
    {
        if (!o.IsLocked()) return;
        var brush = o.LockPosition && o.LockSize ? AllBrush : o.LockPosition ? PosBrush : SizeBrush;
        var w = size;
        var h = size * 1.15;
        var x = topRight.X - w - 1;
        var y = topRight.Y + 1;
        ctx.DrawRectangle(BadgeBack, new Pen(brush, 1), new Rect(x - 2, y - 2, w + 4, h + 4), 3, 3);
        // Arco (asa) y cuerpo.
        var pen = new Pen(brush, Math.Max(1.4, size / 8));
        var sx = x + w * 0.22;
        var ex = x + w * 0.78;
        var bodyTop = y + h * 0.45;
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(sx, bodyTop), false);
            g.LineTo(new Point(sx, y + h * 0.28));
            g.ArcTo(new Point(ex, y + h * 0.28), new Size((ex - sx) / 2, (ex - sx) / 2), 0, false, SweepDirection.Clockwise);
            g.LineTo(new Point(ex, bodyTop));
            g.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, geo);
        var body = new Rect(x, bodyTop, w, h - (bodyTop - y));
        ctx.DrawRectangle(brush, null, body, 1.5, 1.5);
        var letter = o.LockPosition && o.LockSize ? "" : o.LockPosition ? "P" : "T";
        if (letter.Length > 0)
        {
            var ft = new FormattedText(letter, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), body.Height * 0.85, Brushes.White);
            ctx.DrawText(ft, new Point(body.Center.X - ft.Width / 2, body.Center.Y - ft.Height / 2));
        }
        else ctx.DrawEllipse(Brushes.White, null, new Point(body.Center.X, body.Center.Y), size * 0.1, size * 0.1);
    }
}
