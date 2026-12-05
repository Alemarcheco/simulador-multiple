using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Styling;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Ui;

/// <summary>
/// Árbol del armario a la izquierda: envolvente, placa con sus carriles y aparatos, canaletas, puerta y caras. Clic en
/// una rama la muestra y la selecciona en su pestaña.
/// </summary>
internal sealed class CabinetTreeView : DockPanel
{
    private readonly TreeView _tree = new();
    private readonly TextBox _filter = new() { Watermark = "Buscar (KM1, carril, canaleta…)", Margin = new Thickness(6) };
    private PanelDocument? _doc;
    private bool _loading;

    /// <summary>Se eligió un aparato, carril o canaleta en el árbol.</summary>
    public event Action<object>? ItemChosen;

    public CabinetTreeView()
    {
        SetDock(_filter, Dock.Top);
        Children.Add(_filter);
        _tree.ItemTemplate = new FuncTreeDataTemplate<CabinetNode>((n, _) => Label(n), n => n.Children);
        // Las ramas salen abiertas (se pueden cerrar con la flecha).
        _tree.Styles.Add(new Style(x => x.OfType<TreeViewItem>()) { Setters = { new Setter(TreeViewItem.IsExpandedProperty, true) } });
        _tree.SelectionChanged += (_, _) =>
        {
            if (_loading || _tree.SelectedItem is not CabinetNode { Item: { } item }) return;
            ItemChosen?.Invoke(item);
        };
        _filter.TextChanged += (_, _) => { if (_doc is not null) Load(_doc); };
        ScrollViewer.SetHorizontalScrollBarVisibility(_tree, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        Children.Add(_tree);
    }

    private static TextBlock Label(CabinetNode n)
    {
        var t = new TextBlock { Text = n.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(t, n.Text);
        return t;
    }

    public void Load(PanelDocument doc, object? selected = null)
    {
        _doc = doc;
        _loading = true;
        try
        {
            var root = CabinetTree.Build(doc);
            var q = _filter.Text?.Trim();
            if (!string.IsNullOrEmpty(q)) root = Filter(root, q) ?? root with { Children = [] };
            _tree.ItemsSource = new[] { root };
            if (selected is not null && Find(root, selected) is { } node) Dispatcher(() => _tree.SelectedItem = node);
        }
        finally { _loading = false; }
    }

    /// <summary>Marca en el árbol lo seleccionado en el dibujo.</summary>
    public void Select(object? item)
    {
        if (_tree.ItemsSource is not CabinetNode[] { Length: 1 } roots) return;
        _loading = true;
        try { _tree.SelectedItem = item is null ? null : Find(roots[0], item); }
        finally { _loading = false; }
    }

    private void Dispatcher(Action a) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        var was = _loading;
        _loading = true;
        try { a(); } finally { _loading = was; }
    }, Avalonia.Threading.DispatcherPriority.Loaded);

    private static CabinetNode? Find(CabinetNode n, object item)
    {
        if (ReferenceEquals(n.Item, item)) return n;
        foreach (var c in n.Children) if (Find(c, item) is { } f) return f;
        return null;
    }

    private static CabinetNode? Filter(CabinetNode n, string q)
    {
        if (n.Text.Contains(q, StringComparison.OrdinalIgnoreCase)) return n;
        var kids = n.Children.Select(c => Filter(c, q)).OfType<CabinetNode>().ToList();
        return kids.Count > 0 ? n with { Children = kids } : null;
    }
}
