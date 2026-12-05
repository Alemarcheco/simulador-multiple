using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Ui;

/// <summary>
/// Panel fijo a la izquierda de Tableros con toda la librería: aparatos genéricos, modelos de fabricante (de serie,
/// .edz, STEP y piezas escaneadas) y cajas y armarios. Se busca como en «Cambiar por otro de la librería», se ve en
/// 3D y se pone en el tablero con doble clic, con el botón o arrastrándolo a la placa, la puerta o la vista 3D.
/// </summary>
internal sealed class LibraryPanel : DockPanel
{
    /// <summary>Formato del arrastre: lleva la <see cref="LibraryEntry"/>.</summary>
    public const string DragFormat = "simulador/tableros-libreria";

    private const int PreviewW = 258, PreviewH = 150;

    /// <summary>Una fila de la lista: la entrada y, si es la primera de su grupo, la cabecera del grupo.</summary>
    private sealed record Row(LibraryEntry Entry, string? Header);

    private readonly TextBox _search = new() { Watermark = "Buscar: «contactor», «LC1D», «Rittal 800»…" };
    private readonly ComboBox _filter = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly WrapPanel _tabs = new();
    private readonly Dictionary<string, ToggleButton> _tabButtons = [];
    private string _category = LibraryCategory.Devices;
    private readonly ListBox _list = new();
    private readonly TextBlock _count = new() { FontSize = 11, Opacity = 0.7 };
    private readonly Image _preview = new() { Width = PreviewW, Height = PreviewH };
    private readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.85 };
    private readonly Button _add = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Button _replace = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly ModelPreview _render = new(PreviewW, PreviewH);
    private PanelDevice? _selectedDevice;
    private Point? _pressAt;
    private LibraryEntry? _pressEntry;
    private bool _filling;

    /// <summary>Poner la entrada en el tablero (aparato al primer hueco; armario: cambiar la caja).</summary>
    public event Action<LibraryEntry>? AddRequested;
    /// <summary>Cambiar el aparato seleccionado en el tablero por esta entrada.</summary>
    public event Action<PanelDevice, LibraryEntry>? ReplaceRequested;
    public event Action? ImportRequested;
    /// <summary>Abrir la ventana para descargar modelos 3D de las páginas de los fabricantes.</summary>
    public event Action? DownloadRequested;

    public LibraryPanel()
    {
        var title = new TextBlock { Text = "📚 Librería", FontWeight = FontWeight.Bold, FontSize = 14 };
        var tip = new TextBlock
        {
            Text = "Elige una pestaña. Doble clic o arrastra a la placa, la puerta, las caras o la vista 3D.", FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap,
        };
        var import = new Button { Content = "📥 Importar .edz o STEP…", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        ToolTip.SetTip(import, "Paquetes .edz o modelos STEP (.stp, .step, .zip) de la web del fabricante. Aparecen en esta lista al terminar.");
        import.Click += (_, _) => ImportRequested?.Invoke();
        var download = new Button { Content = "🌐 Descargar de fabricantes…", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        ToolTip.SetTip(download, "Abre las páginas de descargas 3D de Schneider, Siemens, ABB, Phoenix Contact, Rittal… Lo que descargues (STEP, EDZ) entra solo en esta librería.");
        download.Click += (_, _) => DownloadRequested?.Invoke();

        var top = new StackPanel { Spacing = 6, Margin = new Thickness(8, 8, 8, 4), Children = { title, tip, _tabs, _search, _filter, _count } };
        foreach (var c in LibraryCategory.All)
        {
            var b = new ToggleButton
            {
                Content = $"{LibraryCategory.Icon(c)} {c}", FontSize = 12, Padding = new Thickness(7, 3), Margin = new Thickness(0, 0, 4, 4),
                IsChecked = c == _category,
            };
            ToolTip.SetTip(b, c switch
            {
                LibraryCategory.Ducts => "Canaletas ranuradas y bandejas de Phoenix Contact, Legrand, Panduit… Arrástrala a la placa.",
                LibraryCategory.Glands => "Prensaestopas metálicos y de plástico (LAPP, Hager, Phoenix, PFLITSCH). Van al suelo, al techo o a los laterales.",
                LibraryCategory.Vents => "Ventiladores con filtro, filtros de salida y rejillas (Rittal, Pfannenberg, Schneider).",
                LibraryCategory.Enclosures => "Cajas y armarios de fabricante: cambian la envolvente del tablero.",
                _ => "Aparatos de la placa y de la puerta: genéricos y de fabricante.",
            });
            var cat = c;
            b.Click += (_, _) => SelectCategory(cat);
            _tabButtons[c] = b;
            _tabs.Children.Add(b);
        }
        SetDock(top, Dock.Top);
        Children.Add(top);

        var bottom = new StackPanel
        {
            Spacing = 6, Margin = new Thickness(8, 4, 8, 8),
            Children = { new Border { Child = _preview, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center }, _info, _add, _replace, import, download },
        };
        SetDock(bottom, Dock.Bottom);
        Children.Add(bottom);
        _list.Margin = new Thickness(4, 0);
        Children.Add(_list);

        _list.ItemTemplate = new FuncDataTemplate<Row>((row, _) =>
        {
            if (row is null) return new TextBlock();
            var e = row.Entry;
            var stack = new StackPanel { Margin = new Thickness(0, 1) };
            if (row.Header is not null)
                stack.Children.Add(new TextBlock
                {
                    Text = row.Header.ToUpperInvariant(), FontSize = 10, FontWeight = FontWeight.Bold, Opacity = 0.55, Margin = new Thickness(0, 6, 0, 2),
                });
            var icon = e.Kind switch
            {
                LibraryEntryKind.Enclosure => "🗄 ",
                LibraryEntryKind.Duct => "▤ ",
                _ when (e.Generic?.Kind ?? e.Item?.Kind) == "prensaestopas" => "⬣ ",
                _ when (e.Generic?.Kind ?? e.Item?.Kind) is "ventilador" or "filtro_salida" or "rejilla" => "🌀 ",
                _ when e.Location == DeviceLocation.Door => "🔘 ",
                _ when e.Item?.Mesh is not null => "🧊 ",
                _ => "▭ ",
            };
            stack.Children.Add(new TextBlock { Text = icon + e.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(new TextBlock { Text = e.Subtitle, FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            return stack;
        });

        _search.TextChanged += (_, _) => Fill();
        _filter.SelectionChanged += (_, _) => { if (!_filling) Fill(); };
        _list.SelectionChanged += (_, _) => ShowSelected();
        _list.DoubleTapped += (_, _) => { if (Current is { } e) AddRequested?.Invoke(e); };
        _add.Click += (_, _) => { if (Current is { } e) AddRequested?.Invoke(e); };
        _replace.Click += (_, _) => { if (Current is { Kind: LibraryEntryKind.Catalog } e && _selectedDevice is { } d) ReplaceRequested?.Invoke(d, e); };

        // Arrastrar una fila al tablero (a partir de unos píxeles, para no confundirlo con un clic).
        _list.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(_list).Properties.IsLeftButtonPressed) return;
            _pressAt = e.GetPosition(_list);
            _pressEntry = RowAt(e.Source)?.Entry;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _list.AddHandler(PointerMovedEvent, async (_, e) =>
        {
            if (_pressAt is not { } at || _pressEntry is not { } entry) return;
            var p = e.GetPosition(_list);
            if (Math.Abs(p.X - at.X) + Math.Abs(p.Y - at.Y) < 8) return;
            _pressAt = null;
            _pressEntry = null;
            var data = new DataObject();
            data.Set(DragFormat, entry);
            data.Set(DataFormats.Text, entry.Title);
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Copy);
        }, handledEventsToo: true);
        _list.AddHandler(PointerReleasedEvent, (_, _) => { _pressAt = null; _pressEntry = null; }, handledEventsToo: true);

        Reload();
    }

    /// <summary>Cambia de pestaña (aparatos, canaletas, prensaestopas, ventilación o armarios).</summary>
    public void SelectCategory(string category)
    {
        _category = category;
        foreach (var (c, b) in _tabButtons) b.IsChecked = c == category;
        Reload();
    }

    private LibraryEntry? Current => (_list.SelectedItem as Row)?.Entry;

    private static Row? RowAt(object? source)
    {
        for (var v = source as Visual; v is not null; v = v.GetVisualParent())
            if (v is ListBoxItem { DataContext: Row r }) return r;
        return null;
    }

    /// <summary>Vuelve a leer las librerías (tras importar un .edz o STEP o guardar una pieza escaneada).</summary>
    public void Reload()
    {
        _filling = true;
        var old = _filter.SelectedItem as string;
        var filters = LibraryIndex.Brands(_category);
        _filter.ItemsSource = filters;
        _filter.SelectedItem = old is not null && filters.Contains(old) ? old : filters[0];
        _filling = false;
        Fill();
    }

    /// <summary>El aparato seleccionado en el tablero: con él se activa «Cambiar … por este».</summary>
    public void SetSelectedDevice(PanelDevice? d)
    {
        _selectedDevice = d;
        UpdateButtons();
    }

    private void Fill()
    {
        var previous = Current;
        var entries = LibraryIndex.Browse(_search.Text, _category, _filter.SelectedItem as string);
        // Con texto en el buscador, cada pestaña dice cuántos encuentra (para ver si está en otra).
        var searching = !string.IsNullOrWhiteSpace(_search.Text);
        foreach (var (c, b) in _tabButtons)
            b.Content = $"{LibraryCategory.Icon(c)} {c}" + (searching ? $" ({(c == _category ? entries.Count : LibraryIndex.Browse(_search.Text, c).Count)})" : "");
        var rows = new List<Row>(entries.Count);
        string? group = null;
        foreach (var e in entries)
        {
            rows.Add(new Row(e, e.Group != group ? e.Group : null));
            group = e.Group;
        }
        _list.ItemsSource = rows;
        _count.Text = entries.Count == 1 ? "1 elemento" : $"{entries.Count} elementos";
        _list.SelectedItem = rows.FirstOrDefault(r => previous is not null && r.Entry == previous) ?? rows.FirstOrDefault();
        ShowSelected();
    }

    private void ShowSelected()
    {
        var e = Current;
        UpdateButtons();
        if (e is null)
        {
            _info.Text = "Nada coincide en esta pestaña. Prueba con menos palabras, otra marca u otra pestaña, o importa la librería del fabricante.";
            _render.Cancel();
            _preview.Source = null;
            return;
        }
        var (w, h, d) = e.Size;
        _info.Text = e.Kind switch
        {
            LibraryEntryKind.Catalog => $"{e.Item!.FullReference}\n{e.Item.Description}\n{w:0.#} × {h:0.#} × {d:0.#} mm (ancho × alto × fondo). "
                                        + (e.Item.Verified ? $"Fuente: {e.Item.Source}." : "Medidas típicas: compruébalas en el catálogo."),
            LibraryEntryKind.Duct => $"{e.Duct!.FullReference} ({e.Duct.Series})\n{DuctModel.StyleName(e.Duct.Style)}, {e.Duct.Width:0.#} mm de ancho × {e.Duct.Depth:0.#} mm de alto. "
                                     + (e.Duct.Verified ? $"Fuente: {e.Duct.Source}." : $"Medidas típicas: {e.Duct.Source}."),
            LibraryEntryKind.Generic => $"{e.Generic!.Name} genérico\n{w:0.#} × {h:0.#} × {d:0.#} mm (ancho × alto × fondo), medidas típicas. Escribe la referencia en sus propiedades.",
            _ => $"{e.Enclosure!.FullReference} ({e.Enclosure.Series})\n{e.Enclosure.Material}, {e.Enclosure.Ip}. Placa {e.Enclosure.PlateWidth:0} × {e.Enclosure.PlateHeight:0} mm.\n{e.Enclosure.Provenance}",
        };
        _ = _render.ShowAsync(_preview, e, () => ModelPreview.SceneOf(e));
    }

    private void UpdateButtons()
    {
        var e = Current;
        _add.IsEnabled = e is not null;
        _add.Content = e?.Kind == LibraryEntryKind.Enclosure ? "🗄 Usar este armario" : e?.Kind == LibraryEntryKind.Duct ? "▤ Poner en la placa" : "➕ Poner en el tablero";
        ToolTip.SetTip(_add, e?.Kind == LibraryEntryKind.Enclosure
            ? "La caja del tablero toma las medidas de este modelo (la placa y la puerta se ajustan solas). Los aparatos no se mueven: pulsa «Distribuir» si quieres recolocarlos."
            : "Lo pone en el primer hueco libre del carril (o de la puerta), en la cara que estás viendo.");
        // Cambiar el seleccionado solo por un modelo de fabricante (un genérico no tiene referencia que poner).
        var canReplace = e is { Kind: LibraryEntryKind.Catalog } && _selectedDevice is { LockSize: false };
        _replace.IsVisible = _selectedDevice is not null;
        _replace.IsEnabled = canReplace;
        _replace.Content = _selectedDevice is { } sd ? $"🔁 Cambiar {sd.Tag} por este" : "🔁 Cambiar el seleccionado";
        ToolTip.SetTip(_replace, _selectedDevice is { LockSize: true } ? "Tiene el tamaño bloqueado: desbloquéalo (clic derecho) para cambiarlo por otro modelo." : e is { Kind: not LibraryEntryKind.Catalog } ? "Elige un aparato de fabricante para cambiar el seleccionado por él." : "Conserva la designación, los bornes, los cables y el sitio; cambian la referencia, las medidas y el modelo 3D.");
    }
}
