using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Ui;

/// <summary>
/// Enlazar el tablero con el plano, uno a uno: para cada aparato del plano se elige cuál es en el tablero (o se pone
/// uno nuevo). Trabaja sobre una copia del tablero; «Aceptar» devuelve true y la copia queda con los enlaces.
/// </summary>
internal sealed class PlanLinkDialog : Window
{
    private const string None = "— Sin enlazar —", AddNew = "＋ Ponerlo en el tablero (nuevo)";
    private readonly PanelDocument _doc;
    private readonly bool _rear;
    private readonly StackPanel _rows = new() { Spacing = 2 };
    private readonly TextBox _filter = new() { Watermark = "Buscar designación o descripción…", Width = 260 };
    private readonly CheckBox _onlyUnlinked = new() { Content = "Solo los que faltan" };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
    private readonly List<Row> _all = [];
    private List<PanelDevice> _choices = [];
    private bool _loading;

    private sealed class Row
    {
        public required PanelDevice Plan;
        public required Grid Line;
        public required ComboBox Combo;
        public required TextBlock State;
    }

    /// <param name="doc">Copia del tablero con <see cref="PanelDocument.Plan"/>.</param>
    /// <param name="rear">Cara en la que se ponen los aparatos nuevos.</param>
    /// <param name="focusTag">Designación del plano que se muestra primero (o null).</param>
    public PlanLinkDialog(PanelDocument doc, bool rear, string? focusTag = null)
    {
        _doc = doc;
        _rear = rear;
        Title = $"Enlazar el tablero con el plano «{doc.Plan?.FileName}»";
        Width = 900;
        Height = 640;
        MinWidth = 700;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var intro = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = "A la izquierda, cada aparato (tarjeta, módulo, borne…) tal como está en el plano. A la derecha, elige cuál es en tu tablero. "
                   + "Al enlazarlo, el aparato del tablero toma la designación del plano y le llegan sus hilos; no se mueve ni cambia de modelo. "
                   + "Si falta en el tablero, elige «Ponerlo en el tablero» y se coloca en el primer hueco libre.",
        };
        var auto = new Button { Content = "✨ Enlazar los que coinciden" };
        ToolTip.SetTip(auto, "Enlaza solos los que tienen la misma designación, o la misma referencia de fabricante cuando solo hay uno de cada lado. Revisa el resultado.");
        auto.Click += (_, _) =>
        {
            var n = PlanLinker.AutoLink(_doc);
            _count.Text = n == 0 ? "No hay coincidencias claras: enlázalos a mano." : $"Enlazados {n} por coincidencia.";
            UpdateAll(keepCount: true);
        };
        var addAll = new Button { Content = "＋ Poner todos los que faltan" };
        ToolTip.SetTip(addAll, "Pone en el tablero, en los huecos libres, todos los aparatos del plano que no estén enlazados.");
        addAll.Click += (_, _) =>
        {
            var missing = PlanLinker.Unlinked(_doc).Where(p => p.Location != DeviceLocation.Field).Select(p => p.Tag).ToList();
            foreach (var t in missing) PlanLinker.AddFromPlan(_doc, t, _rear);
            UpdateAll();
        };
        _filter.TextChanged += (_, _) => ApplyFilter();
        _onlyUnlinked.IsCheckedChanged += (_, _) => ApplyFilter();
        var tools = new WrapPanel { Children = { auto, Spacer(), addAll, Spacer(), _filter, Spacer(), _onlyUnlinked } };

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*,330,90"), Margin = new Thickness(4, 8, 4, 2) };
        void H(string t, int c)
        {
            var tb = new TextBlock { Text = t, FontWeight = FontWeight.Bold };
            Grid.SetColumn(tb, c);
            header.Children.Add(tb);
        }
        H("En el plano", 0);
        H("Qué es", 1);
        H("En el tablero", 2);
        H("", 3);

        // Lo que va fuera del tablero (motores, captadores) no se enlaza: llega por su regleta y su cable de campo.
        foreach (var p in (doc.Plan?.Devices ?? []).Where(p => p.Location != DeviceLocation.Field)) _all.Add(MakeRow(p));
        foreach (var r in _all) _rows.Children.Add(r.Line);

        var ok = new Button { Content = "Aceptar", IsDefault = true };
        ok.Click += (_, _) => Close(true);
        var cancel = new Button { Content = "Cancelar", IsCancel = true };
        cancel.Click += (_, _) => Close(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { _count, ok, cancel } };

        var dock = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(intro, Dock.Top);
        DockPanel.SetDock(tools, Dock.Top);
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        tools.Margin = new Thickness(0, 8, 0, 0);
        buttons.Margin = new Thickness(0, 8, 0, 0);
        dock.Children.Add(intro);
        dock.Children.Add(tools);
        dock.Children.Add(header);
        dock.Children.Add(buttons);
        var scroll = new ScrollViewer { Content = _rows };
        dock.Children.Add(scroll);
        Content = dock;
        UpdateAll();

        if (focusTag is not null && _all.FirstOrDefault(r => string.Equals(r.Plan.Tag, focusTag, StringComparison.OrdinalIgnoreCase)) is { } focus)
            Opened += (_, _) => focus.Line.BringIntoView();
    }

    private static Control Spacer() => new Border { Width = 8 };

    private Row MakeRow(PanelDevice p)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*,330,90"), Margin = new Thickness(4, 1) };
        var tag = new TextBlock { Text = p.Tag, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var what = $"{(string.IsNullOrWhiteSpace(p.Description) ? DeviceLibrary.Get(p.Kind).Name : p.Description)}"
                   + (string.IsNullOrWhiteSpace(p.Reference) ? "" : $" · {p.Reference}")
                   + (p.Location == DeviceLocation.Door ? " · puerta" : p.Location == DeviceLocation.Field ? " · campo" : "");
        var desc = new TextBlock { Text = what, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
        ToolTip.SetTip(desc, what + (p.Terminals.Count > 0 ? $"\nBornes: {string.Join(" ", p.Terminals.Select(t => t.Label))}" : ""));
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 360 };
        var state = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), FontSize = 12 };
        Grid.SetColumn(desc, 1);
        Grid.SetColumn(combo, 2);
        Grid.SetColumn(state, 3);
        line.Children.Add(tag);
        line.Children.Add(desc);
        line.Children.Add(combo);
        line.Children.Add(state);
        var row = new Row { Plan = p, Line = line, Combo = combo, State = state };
        combo.SelectionChanged += (_, _) =>
        {
            if (_loading || combo.SelectedIndex < 0) return;
            var current = PlanLinker.LinkedTo(_doc, p.Tag);
            switch (combo.SelectedIndex)
            {
                case 0:
                    if (current is not null) PlanLinker.Unlink(_doc, current);
                    break;
                case 1:
                    PlanLinker.AddFromPlan(_doc, p.Tag, _rear);
                    break;
                default:
                    var d = _choices[combo.SelectedIndex - 2];
                    if (d != current)
                    {
                        if (d.PlanTag is not null) d.PlanTag = null;
                        PlanLinker.Link(_doc, d, p.Tag);
                    }
                    break;
            }
            UpdateAll();
        };
        return row;
    }

    /// <summary>Rehace las listas (las designaciones del tablero cambian al enlazar).</summary>
    private void UpdateAll(bool keepCount = false)
    {
        _loading = true;
        _choices = _doc.Devices.Where(d => d.Location != DeviceLocation.Field && !DeviceLibrary.IsEnclosureAccessory(d.Kind))
            .OrderBy(d => d.PlanTag is null ? 0 : 1).ThenBy(d => d.Tag, TagComparer.Instance).ToList();
        var options = _choices.Select(d =>
        {
            var what = d.Reference is { Length: > 0 } r ? r : DeviceLibrary.Get(d.Kind).Name;
            var face = _doc.Enclosure.DoubleFront ? (d.Rear ? " · trasera" : " · frontal") : "";
            return $"{d.Tag} · {what}{(d.Location == DeviceLocation.Door ? " · puerta" : "")}{face}{(d.PlanTag is null ? "" : "  ✓")}";
        }).Prepend(AddNew).Prepend(None).ToArray();
        foreach (var r in _all)
        {
            var linked = PlanLinker.LinkedTo(_doc, r.Plan.Tag);
            r.Combo.ItemsSource = options;
            r.Combo.SelectedIndex = linked is null ? 0 : _choices.IndexOf(linked) + 2;
            r.State.Text = linked is null ? "falta" : "✓ enlazado";
            r.State.Foreground = linked is null ? Brushes.DarkOrange : Brushes.SeaGreen;
        }
        _loading = false;
        if (!keepCount)
        {
            var total = _all.Count;
            var done = _all.Count(r => PlanLinker.LinkedTo(_doc, r.Plan.Tag) is not null);
            _count.Text = $"{done} de {total} enlazados";
        }
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = _filter.Text?.Trim() ?? "";
        var only = _onlyUnlinked.IsChecked == true;
        foreach (var r in _all)
            r.Line.IsVisible = (!only || PlanLinker.LinkedTo(_doc, r.Plan.Tag) is null)
                               && (q.Length == 0 || r.Plan.Tag.Contains(q, StringComparison.OrdinalIgnoreCase)
                                                 || r.Plan.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                                                 || r.Plan.Reference.Contains(q, StringComparison.OrdinalIgnoreCase));
    }
}
