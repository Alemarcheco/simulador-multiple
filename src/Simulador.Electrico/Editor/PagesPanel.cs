using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Simulador.Electrico.Engine.Model;

namespace Simulador.Electrico.Editor;

/// <summary>
/// Árbol de páginas del proyecto eléctrico (portada, alimentación, potencia, mando…): cambiar de hoja, añadir,
/// renombrar, ordenar y borrar.
/// </summary>
internal sealed class PagesPanel : DockPanel
{
    private readonly SchematicCanvas _canvas;
    private readonly ListBox _list = new() { MaxHeight = 220, FontSize = 12 };
    private bool _filling;

    /// <summary>Se añadieron, borraron, renombraron u ordenaron páginas.</summary>
    public event Action? Changed;

    /// <summary>La vista no deja editar páginas mientras se simula.</summary>
    public Func<bool> CanEdit { get; set; } = () => true;

    public PagesPanel(SchematicCanvas canvas)
    {
        _canvas = canvas;
        Margin = new Thickness(8, 8, 8, 0);
        _canvas.PageChanged += Fill;
        _list.SelectionChanged += (_, _) =>
        {
            if (_filling || _list.SelectedItem is not ListBoxItem { Tag: Guid id }) return;
            _canvas.ShowPage(id);
        };
        _list.DoubleTapped += (_, _) => _ = EditPageAsync();

        Button B(string text, string tip, Action run)
        {
            var b = new Button { Content = text, Padding = new Thickness(6, 2), FontSize = 12 };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => { if (CanEdit()) run(); };
            return b;
        }

        var bar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                B("＋ Hoja", "Añade una hoja de esquema después de la actual", AddPage),
                B("✎", "Cambiar el nombre y la descripción de la hoja (también con doble clic)", () => _ = EditPageAsync()),
                B("↑", "Subir la hoja", () => Move(-1)),
                B("↓", "Bajar la hoja", () => Move(1)),
                B("🗑", "Borrar la hoja con todo lo que tiene dibujado", () => _ = DeletePageAsync()),
                B("Portada", "Añade una portada con los datos del proyecto y el índice de hojas", AddCover),
            },
        };
        foreach (var c in bar.Children.OfType<Control>()) c.Margin = new Thickness(0, 2, 4, 2);

        var title = new TextBlock { Text = "Páginas del proyecto", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        SetDock(title, Dock.Top);
        Children.Add(title);
        SetDock(bar, Dock.Bottom);
        Children.Add(bar);
        Children.Add(_list);
        Fill();
    }

    private Schematic S => _canvas.Schematic;

    private void Fill()
    {
        _filling = true;
        _list.Items.Clear();
        for (var i = 0; i < S.Pages.Count; i++)
        {
            var p = S.Pages[i];
            var count = S.Elements.Count(e => e.PageId == p.Id);
            var text = $"{i + 1}  {(p.Kind == PageKind.Cover ? "📄 " : "")}{p.Name}" + (p.Kind == PageKind.Schematic ? $"  ({count})" : "");
            var item = new ListBoxItem { Content = text, Tag = p.Id, Padding = new Thickness(6, 3) };
            ToolTip.SetTip(item, string.IsNullOrWhiteSpace(p.Description) ? p.Name : p.Description);
            _list.Items.Add(item);
            if (p.Id == _canvas.CurrentPage) _list.SelectedItem = item;
        }
        _filling = false;
    }

    private int CurrentIndex => S.Pages.FindIndex(p => p.Id == _canvas.CurrentPage);

    private void Done(Guid show)
    {
        _canvas.PagesEdited();
        _canvas.ShowPage(show);
        Fill();
        Changed?.Invoke();
    }

    private void AddPage()
    {
        var n = S.Pages.Count(p => p.Kind == PageKind.Schematic) + 1;
        var page = new SchematicPage { Name = $"Hoja {n}", Description = "" };
        S.Pages.Insert(Math.Max(0, CurrentIndex) + 1, page);
        Done(page.Id);
    }

    private void AddCover()
    {
        var cover = S.EnsureCover();
        Done(cover.Id);
    }

    private void Move(int delta)
    {
        var i = CurrentIndex;
        var j = i + delta;
        if (i < 0 || j < 0 || j >= S.Pages.Count) return;
        (S.Pages[i], S.Pages[j]) = (S.Pages[j], S.Pages[i]);
        Done(S.Pages[j].Id);
    }

    private async Task EditPageAsync()
    {
        if (!CanEdit() || S.Page(_canvas.CurrentPage) is not { } page || TopLevel.GetTopLevel(this) is not Window owner) return;
        var values = await FormDialog.ShowAsync(owner, "Hoja", [("Nombre", page.Name), ("Descripción (sale en el cajetín)", page.Description)]);
        if (values is null) return;
        page.Name = string.IsNullOrWhiteSpace(values[0]) ? page.Name : values[0].Trim();
        page.Description = values[1].Trim();
        Done(page.Id);
    }

    private async Task DeletePageAsync()
    {
        if (S.Page(_canvas.CurrentPage) is not { } page || TopLevel.GetTopLevel(this) is not Window owner) return;
        var schematicPages = S.Pages.Count(p => p.Kind == PageKind.Schematic);
        if (page.Kind == PageKind.Schematic && schematicPages <= 1)
        {
            await FormDialog.MessageAsync(owner, "Borrar hoja", "El proyecto necesita al menos una hoja de esquema.");
            return;
        }
        var ids = S.Elements.Where(e => e.PageId == page.Id).Select(e => e.Id).ToHashSet();
        if (ids.Count > 0 && !await FormDialog.ConfirmAsync(owner, "Borrar hoja",
                $"La hoja «{page.Name}» tiene {ids.Count} elementos. Se borrarán con sus conductores. ¿Seguir?"))
            return;
        var i = S.Pages.IndexOf(page);
        S.Elements.RemoveAll(e => ids.Contains(e.Id));
        S.Wires.RemoveAll(w => ids.Contains(w.A.Element) || ids.Contains(w.B.Element));
        S.Pages.Remove(page);
        Done(S.Pages[Math.Clamp(i, 0, S.Pages.Count - 1)].Id);
    }
}

/// <summary>Ventanas pequeñas de preguntas y formularios de texto.</summary>
internal static class FormDialog
{
    /// <summary>Formulario con un campo de texto por fila. Devuelve los valores o null si se cancela.</summary>
    public static async Task<string[]?> ShowAsync(Window owner, string title, IReadOnlyList<(string label, string value)> fields, bool multilineLast = false)
    {
        var boxes = new List<TextBox>();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(16) };
        for (var i = 0; i < fields.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = fields[i].label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 12, 4) };
            var multi = multilineLast && i == fields.Count - 1;
            var box = new TextBox { Text = fields[i].value, MinWidth = 320, Margin = new Thickness(0, 4), AcceptsReturn = multi, Height = multi ? 70 : double.NaN, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap };
            Grid.SetRow(label, i);
            Grid.SetRow(box, i);
            Grid.SetColumn(box, 1);
            grid.Children.Add(label);
            grid.Children.Add(box);
            boxes.Add(box);
        }
        var ok = new Button { Content = "Aceptar", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 90 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 0, 16, 16), Children = { ok, cancel } };
        var win = new Window
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Children = { grid, buttons } },
        };
        string[]? result = null;
        ok.Click += (_, _) => { result = boxes.Select(b => b.Text ?? "").ToArray(); win.Close(); };
        cancel.Click += (_, _) => win.Close();
        win.Opened += (_, _) => boxes.FirstOrDefault()?.Focus();
        await win.ShowDialog(owner);
        return result;
    }

    public static async Task<bool> ConfirmAsync(Window owner, string title, string text)
    {
        var yes = false;
        var ok = new Button { Content = "Sí", IsDefault = true, MinWidth = 90 };
        var no = new Button { Content = "No", IsCancel = true, MinWidth = 90 };
        var win = Simple(title, text, ok, no);
        ok.Click += (_, _) => { yes = true; win.Close(); };
        no.Click += (_, _) => win.Close();
        await win.ShowDialog(owner);
        return yes;
    }

    public static async Task MessageAsync(Window owner, string title, string text)
    {
        var ok = new Button { Content = "Aceptar", IsDefault = true, IsCancel = true, MinWidth = 90 };
        var win = Simple(title, text, ok);
        ok.Click += (_, _) => win.Close();
        await win.ShowDialog(owner);
    }

    private static Window Simple(string title, string text, params Button[] buttons) => new()
    {
        Title = title,
        SizeToContent = SizeToContent.WidthAndHeight,
        CanResize = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { buttons[0] } }
                    .Also(sp => { foreach (var b in buttons.Skip(1)) sp.Children.Add(b); }),
            },
        },
    };

    private static T Also<T>(this T x, Action<T> a) { a(x); return x; }
}
