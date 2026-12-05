using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Simulador.Core.Editing;
using Simulador.Core.Modules;
using Simulador.Electrico.Engine.Model;
using Simulador.Shared;
using Simulador.Tableros.Import;
using Simulador.Tableros.Model;
using Simulador.Tableros.Rendering;

namespace Simulador.Tableros.Ui;

/// <summary>
/// Pestaña completa: barra de herramientas, sub-pestañas (placa, puerta, 3D, cableado, bornes, materiales,
/// comprobaciones) y propiedades a la derecha.
/// </summary>
internal sealed class TablerosView : DockPanel, IMenuSource
{
    private readonly IModuleHost _host;
    private readonly PanelCanvas _plate = new(PanelCanvas.Mode.Plate);
    private readonly PanelCanvas _door = new(PanelCanvas.Mode.Door);
    private readonly PanelCanvas _faces = new(PanelCanvas.Mode.Faces);
    private readonly Panel3DView _view3d = new();
    private readonly PropertiesPanel _props = new();
    private readonly LibraryPanel _library = new();
    private readonly CabinetTreeView _cabinetTree = new();
    private readonly ToggleButton _showLibrary = new() { Content = "📚 Librería", IsChecked = true };
    private readonly TabControl _tabs = new();
    private readonly ContentControl _wireTab = new(), _terminalTab = new(), _bomTab = new(), _checksTab = new();
    private readonly TextBlock _summary = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ToggleButton _showWires = new() { Content = "〰 Hilos", IsChecked = true };
    /// <summary>Armario de doble frente: qué cara se ve y edita (false = la frontal).</summary>
    private bool _rearView;
    private bool Rear => _doc.Enclosure.DoubleFront && _rearView;
    /// <summary>Pestañas «Frontal / Trasera» encima de la placa de montaje y de la puerta.</summary>
    private readonly List<FaceTabs> _faceTabs = [];
    private readonly List<string> _history = [];
    private int _historyPos = -1;
    private PanelDocument _doc;
    private List<WireRoute> _routes = [];
    private string? _path;
    private bool _dirty;

    public TablerosView(IModuleHost host)
    {
        _host = host;
        // Paquetes .edz que trae el programa y los que importó el usuario: se leen en segundo plano (los de EPLAN pueden
        // ser grandes) y la pestaña se puede usar mientras tanto; al terminar aparecen en la librería y en los menús.
        _ = LoadLibrariesAsync();
        // Piezas escaneadas que guarda Diseño 3D como aparato: se cargan al momento y aparecen en «Añadir aparato».
        ModuleExchange.Subscribe(ModuleExchange.LibraryPackageSaved, path => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var r = LibraryStore.LoadFile(path);
                FillLibraryMenu();
                Refresh();
                if (r.Items.Count > 0)
                    _host.SetStatus($"Nueva pieza en la librería: {r.Items[0].Brand} {r.Items[0].Reference}. Está en «Añadir aparato › Librería {r.Items[0].Brand}».");
            }
            catch (Exception ex) { _host.SetStatus($"No se pudo cargar la pieza guardada: {ex.Message}"); }
        }));
        _doc = PanelBuilder.Examples[0].Create();

        foreach (var c in Canvases)
        {
            var canvas = c;
            canvas.SelectionChanged += () => OnSelection(canvas);
            canvas.Modified += Commit;
            canvas.Hint += t => _host.SetStatus(t);
        }
        _props.Changed += Commit;
        _props.PlaceRequested += d => AutoLayout.PlaceAccessory(_doc, d);
        _props.PlanLinkRequested += (d, tag) => LinkDevice(d, tag);
        _props.FaceRequested += (d, rear) => MoveToFace(d, rear);
        _props.ReplaceRequested += (d, item) => { if (item is null) _ = ReplaceAsync(d); else Replace(d, item); };
        foreach (var canvas in Canvases)
        {
            canvas.ItemMenuRequested += item => ItemMenu(canvas, item);
            canvas.DoubleTapped += (_, _) => { if (canvas.Selected is PanelDevice d) _ = ReplaceAsync(d); };
        }
        // Panel de la librería (izquierda): poner, cambiar el seleccionado, importar y arrastrar al tablero.
        _library.AddRequested += e => AddFromLibrary(e, null, null);
        _library.ReplaceRequested += (d, e) => { if (e.Item is { } item) Replace(d, item); };
        _library.ImportRequested += () => _ = ImportLibraryAsync();
        _library.DownloadRequested += ShowManufacturers;
        _plate.LibraryDropped += (e, loc, at) => AddFromLibrary(e, loc, at);
        _door.LibraryDropped += (e, loc, at) => AddFromLibrary(e, loc, at);
        _faces.LibraryDropped += (e, loc, at) => AddFromLibrary(e, loc, at);
        _view3d.LibraryDropped += e => AddFromLibrary(e, null, null);
        // Archivos arrastrados desde el Explorador: sobre la placa o la puerta se importan y se colocan; en el resto
        // de la ventana solo se añaden a la librería.
        _plate.FilesDropped += (paths, at) => _ = ImportLibraryFilesAsync(paths, DeviceLocation.Plate, at);
        _door.FilesDropped += (paths, at) => _ = ImportLibraryFilesAsync(paths, DeviceLocation.Door, at);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (e.Data.Contains(DataFormats.Files)) e.DragEffects = DragDropEffects.Copy;
        });
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.Handled || e.Data.GetFiles() is not { } files) return;
            var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
            if (paths.Count == 0) return;
            e.Handled = true;
            _ = ImportLibraryFilesAsync(paths, null, null);
        });
        _props.ArrangeRequested += () => { AutoLayout.Arrange(_doc, chooseEnclosure: false); Commit("Redistribuir"); };
        _props.SmallestOfBrandRequested += () =>
        {
            var fits = AutoLayout.Arrange(_doc);
            PanelBuilder.SuggestFan(_doc);
            _plate.Fit();
            _door.Fit();
            _faces.Fit();
            var e = _doc.Enclosure;
            Commit(e.Reference is not null
                ? $"Armario elegido: {e.Brand} {e.Reference} ({e.Height:0} × {e.Width:0} × {e.Depth:0} mm){(fits ? "" : " — ni el más grande alcanza")}"
                : "Ningún modelo de la marca alcanza: se ha elegido una medida genérica");
        };
        _props.DoubleFrontChanged += () =>
        {
            AutoLayout.Arrange(_doc);
            PanelBuilder.SuggestFan(_doc);
            if (!_doc.Enclosure.DoubleFront) _rearView = false;
            _plate.Fit();
            _door.Fit();
            _faces.Fit();
            Commit(_doc.Enclosure.DoubleFront ? "Doble frente: aparatos repartidos entre la placa frontal y la trasera (pestañas «Frontal» y «Trasera» encima de la placa)" : "Una sola cara");
        };
        _showWires.IsCheckedChanged += (_, _) => { _plate.ShowWires = _showWires.IsChecked == true; _plate.InvalidateVisual(); };

        var toolbar = BuildToolbar();
        SetDock(toolbar, Dock.Top);
        Children.Add(toolbar);
        var status = new Border { Padding = new Thickness(8, 4), Child = _summary, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 1, 0, 0) };
        SetDock(status, Dock.Bottom);
        Children.Add(status);
        var right = new Border { Width = 270, Child = _props, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1, 0, 0, 0) };
        SetDock(right, Dock.Right);
        Children.Add(right);
        var leftTabs = new TabControl
        {
            Padding = new Thickness(0),
            ItemsSource = new[]
            {
                new TabItem { Header = "Librería", FontSize = 14, Content = _library },
                new TabItem { Header = "Árbol del armario", FontSize = 14, Content = _cabinetTree },
            },
        };
        _cabinetTree.ItemChosen += ShowItem;
        var left = new Border { Width = 290, Child = leftTabs, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 1, 0) };
        SetDock(left, Dock.Left);
        Children.Add(left);
        _showLibrary.IsCheckedChanged += (_, _) => left.IsVisible = _showLibrary.IsChecked == true;

        _tabs.ItemsSource = new[]
        {
            new TabItem { Header = "Placa de montaje", Content = WithFaceTabs(_plate, "placa") },
            new TabItem { Header = "Puerta", Content = WithFaceTabs(_door, "puerta") },
            new TabItem { Header = "Techo, suelo y laterales", Content = _faces },
            new TabItem { Header = "Vista 3D", Content = Build3DTab() },
            new TabItem { Header = "Cableado", Content = _wireTab },
            new TabItem { Header = "Bornes y cables", Content = _terminalTab },
            new TabItem { Header = "Materiales", Content = _bomTab },
            new TabItem { Header = "Comprobaciones", Content = _checksTab },
        };
        _tabs.SelectionChanged += (_, _) => { if (_tabs.SelectedIndex == View3DTabIndex) _view3d.InvalidateVisual(); };
        Children.Add(_tabs);

        Refresh(resetHistory: true);
    }

    // ------------------------------------------------------------------ barra de herramientas

    private Control BuildToolbar()
    {
        var bar = new WrapPanel { Margin = new Thickness(6, 4) };
        Button B(string text, string tip, Action run)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 0, 4, 0) };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => run();
            bar.Children.Add(b);
            return b;
        }

        bar.Children.Add(_showLibrary);
        ToolTip.SetTip(_showLibrary, "Muestra u oculta la librería a la izquierda: aparatos genéricos, de fabricante, importados y escaneados, y cajas y armarios.");
        var add = new Button { Content = "🧩 Añadir aparato ▾", Margin = new Thickness(0, 0, 4, 0) };
        var flyout = new MenuFlyout();
        foreach (var group in DeviceLibrary.Placeable.Where(m => !DeviceLibrary.IsEnclosureAccessory(m.Kind)).GroupBy(m => m.Location))
            foreach (var m in group)
            {
                var item = new MenuItem { Header = (m.Location == DeviceLocation.Door ? "Puerta · " : "Placa · ") + m.Name };
                item.Click += (_, _) => AddDevice(m.Kind);
                flyout.Items.Add(item);
            }
        _libraryStart = flyout.Items.Count;
        _addFlyout = flyout;
        FillLibraryMenu();
        add.Flyout = flyout;
        ToolTip.SetTip(add, "Añade un aparato genérico en el primer hueco libre del carril (o de la puerta).");
        bar.Children.Add(add);
        bar.Children.Add(BuildAccessoryButton());
        B("➖ Carril DIN", "Añade un carril DIN de 35 mm", AddRail);
        B("▭ Canaleta H", "Añade una canaleta horizontal de 40×60", () => AddDuct(false));
        B("▯ Canaleta V", "Añade una canaleta vertical de 40×60", () => AddDuct(true));
        B("🗑 Borrar", "Borra lo seleccionado (Supr)", DeleteSelected);
        bar.Children.Add(new Separator { Width = 10 });
        B("⚙ Distribuir", "Elige la envolvente y coloca todos los aparatos en filas con canaletas", () =>
        {
            AutoLayout.Arrange(_doc);
            PanelBuilder.SuggestFan(_doc);
            _plate.Fit();
            _door.Fit();
            _faces.Fit();
            Commit("Distribuir automáticamente");
        });
        B("🔄 Actualizar desde el esquema", "Vuelve a leer el esquema abierto en Instalaciones eléctricas y añade o quita aparatos sin mover los que ya están", UpdateFromOpenSchematic);
        B("🔗 Enlazar con el plano", "Dice, uno a uno, qué aparato del plano PDF es cada uno del tablero (tarjetas, módulos, bornes…). Les llegan sus hilos sin moverlos. Si aún no hay plano, primero lo pide.", () => _ = OpenLinkDialogAsync(null));
        bar.Children.Add(_showWires);
        ToolTip.SetTip(_showWires, "Dibuja el recorrido de los hilos por las canaletas");
        B("⤢ Ajustar", "Encuadra la vista", () => { foreach (var c in Canvases) c.Fit(); _view3d.ResetView(); });
        AddMeasureTools(bar);
        return bar;
    }

    /// <summary>
    /// Reglas en mm o cm, rejilla con imán y selección por área: valen para la placa, la puerta y el desarrollo, y se
    /// recuerdan mientras el programa está abierto.
    /// </summary>
    private void AddMeasureTools(WrapPanel bar)
    {
        bar.Children.Add(new Separator { Width = 10 });
        var area = new ToggleButton { Content = "⬚ Selección por área", Margin = new Thickness(0, 0, 4, 0) };
        ToolTip.SetTip(area, "Activado: arrastrar con el botón izquierdo en una zona vacía dibuja un rectángulo y selecciona lo que queda dentro (hacia la izquierda, también lo que toca).\n" +
            "Sin activarlo también puedes: Ctrl o Mayús + arrastrar en vacío, Ctrl o Mayús + clic para añadir o quitar uno, Ctrl+A para todo.\n" +
            "Con varios seleccionados: arrastra uno para mover el conjunto, flechas para moverlo 1 mm (Mayús, 10 mm), Supr para borrarlo.");
        var rulers = new ToggleButton { Content = "📏 Reglas", IsChecked = true, Margin = new Thickness(0, 0, 4, 0) };
        ToolTip.SetTip(rulers, "Reglas arriba y a la izquierda con el cero en la esquina de la placa (o de la puerta). Abajo a la derecha se ve dónde está el ratón en mm y cm.");
        var units = new ComboBox { ItemsSource = new[] { "mm", "cm" }, SelectedIndex = 0, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(units, "Unidad de los números de las reglas");
        var grid = new ToggleButton { Content = "▦ Rejilla", Margin = new Thickness(0, 0, 4, 0) };
        ToolTip.SetTip(grid, "Muestra u oculta la rejilla. Cada 10 cuadros la línea es más marcada.");
        (string Name, double Mm)[] steps = [("1 mm", 1), ("5 mm", 5), ("1 cm (10 mm)", 10), ("2,5 cm (25 mm)", 25), ("5 cm (50 mm)", 50), ("10 cm (100 mm)", 100)];
        var step = new ComboBox { ItemsSource = steps.Select(s => s.Name).ToArray(), SelectedIndex = 2, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(step, "Tamaño de los cuadros de la rejilla");
        var snap = new CheckBox { Content = "Imán a la rejilla", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(snap, "Con la rejilla visible, lo que arrastras se ajusta a sus líneas (los aparatos de carril siguen centrados en el carril).");
        void Apply()
        {
            foreach (var c in Canvases)
            {
                c.AreaSelectMode = area.IsChecked == true;
                c.ShowRulers = rulers.IsChecked == true;
                c.UnitsCm = units.SelectedIndex == 1;
                c.ShowGrid = grid.IsChecked == true;
                c.GridStep = steps[Math.Max(0, step.SelectedIndex)].Mm;
                c.SnapToGrid = snap.IsChecked == true;
                c.InvalidateVisual();
            }
            snap.IsEnabled = step.IsEnabled = grid.IsChecked == true;
        }
        area.IsCheckedChanged += (_, _) => Apply();
        rulers.IsCheckedChanged += (_, _) => Apply();
        units.SelectionChanged += (_, _) => Apply();
        grid.IsCheckedChanged += (_, _) => Apply();
        step.SelectionChanged += (_, _) => Apply();
        snap.IsCheckedChanged += (_, _) => Apply();
        bar.Children.Add(area);
        bar.Children.Add(rulers);
        bar.Children.Add(units);
        bar.Children.Add(grid);
        bar.Children.Add(step);
        bar.Children.Add(snap);
        Apply();
    }

    private Control Build3DTab()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(8, 4) };
        var door = new Slider { Minimum = 0, Maximum = 160, Value = 110, Width = 160 };
        var enclosure = new CheckBox { Content = "Envolvente", IsChecked = true };
        var wires = new CheckBox { Content = "Hilos", IsChecked = true };
        var showDoor = new CheckBox { Content = "Puerta", IsChecked = true };
        var covers = new CheckBox { Content = "Tapas de canaleta", IsChecked = true };
        ToolTip.SetTip(covers, "Quítalas para ver los hilos dentro de las canaletas, con la reserva de cable en U de cada conexión.");
        void Apply() => _view3d.SetOptions(new PanelSceneOptions(door.Value, enclosure.IsChecked == true, wires.IsChecked == true, showDoor.IsChecked == true, covers.IsChecked == true));
        covers.IsCheckedChanged += (_, _) => Apply();
        door.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) Apply(); };
        enclosure.IsCheckedChanged += (_, _) => Apply();
        wires.IsCheckedChanged += (_, _) => Apply();
        showDoor.IsCheckedChanged += (_, _) => Apply();
        bar.Children.Add(new TextBlock { Text = "Apertura de la puerta", VerticalAlignment = VerticalAlignment.Center });
        bar.Children.Add(door);
        bar.Children.Add(showDoor);
        bar.Children.Add(covers);
        bar.Children.Add(enclosure);
        bar.Children.Add(wires);
        bar.Children.Add(new TextBlock { Text = "Arrastra para girar · botón derecho para mover · rueda para acercar", Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
        var dock = new DockPanel();
        SetDock(bar, Dock.Top);
        dock.Children.Add(bar);
        dock.Children.Add(_view3d);
        return dock;
    }

    // ------------------------------------------------------------------ menús

    public IEnumerable<MenuCommand> GetMenuCommands()
    {
        yield return new MenuCommand("Nuevo tablero vacío", NewEmpty) { Quick = QuickAction.New, ToolTip = "Envolvente de 600×800 con canaletas y carriles, sin aparatos" };
        yield return new MenuCommand("Nuevo desde el esquema de Instalaciones eléctricas", FromOpenSchematic)
        { ToolTip = "Monta el tablero del esquema que tienes abierto en la pestaña Instalaciones eléctricas" };
        yield return new MenuCommand("Nuevo desde un esquema .selx…", () => _ = FromSelxAsync());
        yield return new MenuCommand("Importar plano PDF…", () => _ = ImportPdfAsync(null))
        {
            ToolTip = "Lee un plano eléctrico en PDF (de cualquier programa de CAD). Después eliges: montar el tablero con el plano en el armario que digas " +
                      "(aparatos, bornes, hilos y canaletas; luego los mueves a mano), o enlazarlo con el tablero que ya armaste, aparato por aparato",
        };
        yield return new MenuCommand("Importar plano PDF en armario de doble frente…", () => _ = ImportPdfAsync(true))
        { ToolTip = "Igual, pero reparte los aparatos entre la placa delantera y la trasera de un armario de doble frente" };
        yield return new MenuCommand("Importar librería de fabricante (.edz, .stp, .step)…", () => _ = ImportLibraryAsync())
        {
            ToolTip = "Añade a la librería los aparatos de paquetes .edz (EPLAN Data Portal o los del simulador) y los modelos 3D STEP tal como se descargan de las webs de los fabricantes (.stp, .step o dentro de un .zip)",
        };
        yield return new MenuCommand("Descargar modelos 3D de fabricantes…", ShowManufacturers)
        {
            ToolTip = "Abre las páginas de descargas CAD de Schneider, Siemens, ABB, Phoenix Contact, Rittal, Eaton, Woodward… y pasa solo a la librería cada modelo 3D (STEP, EDZ) que descargues",
        };
        yield return new MenuCommand("Abrir…", () => _ = OpenAsync()) { Quick = QuickAction.Open, ToolTip = "Abrir un tablero .tablero", SeparatorBefore = true };
        yield return new MenuCommand("Guardar", () => _ = SaveAsync(false)) { Quick = QuickAction.Save, Shortcut = "Ctrl+S" };
        yield return new MenuCommand("Guardar como…", () => _ = SaveAsync(true)) { Quick = QuickAction.SaveAs };
        yield return MenuCommand.Submenu("Ejemplos", PanelBuilder.Examples.Select(e => new MenuCommand(e.Name, () => Load(e.Create(), null))));
        yield return MenuCommand.Submenu("Exportar listas (CSV)", new[]
        {
            new MenuCommand("Lista de materiales…", () => _ = ExportAsync(Reports.BillOfMaterials(_doc), "materiales")),
            new MenuCommand("Lista de cableado…", () => _ = ExportAsync(Reports.WireList(_doc), "cableado")),
            new MenuCommand("Cable por calibre…", () => _ = ExportAsync(Reports.WireByGauge(_doc), "cable-por-calibre")),
            new MenuCommand("Plano de bornes…", () => _ = ExportAsync(Reports.TerminalPlan(_doc), "bornes")),
            new MenuCommand("Cables de campo…", () => _ = ExportAsync(Reports.CableList(_doc), "cables")),
        }) with { SeparatorBefore = true };
        yield return new MenuCommand("Plano de taller (PDF y DXF)…", ShowWorkshop)
        {
            ToolTip = "Vistas acotadas de la envolvente, la placa (corte de carriles y canaletas), la puerta y las caras con todos los taladros y recortes, en hojas A3 con cajetín",
        };
        yield return new MenuCommand("Deshacer", Undo) { Quick = QuickAction.Undo, Menu = MenuNames.Edit, Shortcut = "Ctrl+Z", IsEnabled = () => _historyPos > 0 };
        yield return new MenuCommand("Rehacer", Redo) { Quick = QuickAction.Redo, Menu = MenuNames.Edit, Shortcut = "Ctrl+Y", IsEnabled = () => _historyPos < _history.Count - 1 };
        yield return new MenuCommand("Cortar", () => { ActiveCanvas.CopySelection(); ActiveCanvas.Select(ActiveCanvas.Selected); DeleteSelected(); }) { Quick = QuickAction.Cut, Menu = MenuNames.Edit, SeparatorBefore = true, IsEnabled = () => ActiveCanvas.CanCopy };
        yield return new MenuCommand("Copiar", () => ActiveCanvas.CopySelection()) { Quick = QuickAction.Copy, Menu = MenuNames.Edit, IsEnabled = () => ActiveCanvas.CanCopy };
        yield return new MenuCommand("Pegar", () => ActiveCanvas.Paste()) { Quick = QuickAction.Paste, Menu = MenuNames.Edit, IsEnabled = () => PanelCanvas.CanPaste && _tabs.SelectedIndex is 0 or 1 or FacesTabIndex };
        yield return new MenuCommand("Borrar", DeleteSelected) { Quick = QuickAction.Delete, Menu = MenuNames.Edit, Shortcut = "Supr", IsEnabled = () => ActiveCanvas.SelectedItems.Count > 0 };
        yield return new MenuCommand("Seleccionar todo", () => ActiveCanvas.SelectAll()) { Menu = MenuNames.Edit, Shortcut = "Ctrl+A", ToolTip = "Todo lo de la placa, la puerta o el desarrollo que estás viendo" };
        yield return new MenuCommand("Colocar con medidas…", () => _ = PlaceExactlyAsync())
        {
            Menu = MenuNames.Edit, SeparatorBefore = true,
            IsEnabled = () => ActiveCanvas.Selected is PanelDevice or DinRail or Duct,
            ToolTip = "Pon lo seleccionado en una cota exacta (esquina, centro de un lado o centro) y, si quieres, copias en fila a una distancia fija",
        };
        yield return MenuCommand.Submenu("Alinear", new[]
        {
            (AlignKind.Left, "Izquierda"), (AlignKind.CenterX, "Centro (vertical)"), (AlignKind.Right, "Derecha"),
            (AlignKind.Top, "Arriba"), (AlignKind.CenterY, "Centro (horizontal)"), (AlignKind.Bottom, "Abajo"),
        }.Select(a => new MenuCommand(a.Item2, () => AlignSelected(a.Item1)) { IsEnabled = () => ActiveCanvas.SelectedItems.Count > 1 }), MenuNames.Edit);
        yield return MenuCommand.Submenu("Repartir", new[]
        {
            new MenuCommand("En horizontal, mismo hueco", () => DistributeSelected(true)) { IsEnabled = () => ActiveCanvas.SelectedItems.Count > 2 },
            new MenuCommand("En vertical, mismo hueco", () => DistributeSelected(false)) { IsEnabled = () => ActiveCanvas.SelectedItems.Count > 2 },
        }, MenuNames.Edit);
        yield return MenuCommand.Submenu("Regletas", new[]
        {
            new MenuCommand("Un borne por cable, con puentes", () => SetStrips(bridges: true, null))
            {
                ToolTip = "Cada cable de fuera llega a su propio borne; los bornes vecinos del mismo hilo se unen con un puente enchufable (como se monta de verdad)",
            },
            new MenuCommand("Cables del mismo hilo en un solo borne", () => SetStrips(bridges: false, null))
            {
                ToolTip = "Como antes: los cables que comparten hilo van al mismo borne, sin puentes",
            },
            new MenuCommand("Sin bornes de reserva", () => SetStrips(null, 0)) { SeparatorBefore = true },
            new MenuCommand("2 bornes de reserva en X1", () => SetStrips(null, 2)),
            new MenuCommand("5 bornes de reserva en X1", () => SetStrips(null, 5)),
            new MenuCommand("10 bornes de reserva en X1", () => SetStrips(null, 10)),
        }, MenuNames.Edit);
        yield return new MenuCommand("Distribuir automáticamente", () => { AutoLayout.Arrange(_doc); PanelBuilder.SuggestFan(_doc); Commit("Distribuir"); }) { Menu = MenuNames.Edit };
        yield return new MenuCommand("Actualizar desde el esquema", UpdateFromOpenSchematic) { Menu = MenuNames.Edit };
        yield return new MenuCommand("Enlazar con el plano…", () => _ = OpenLinkDialogAsync(null))
        {
            Menu = MenuNames.Edit,
            ToolTip = "Dice, uno a uno, qué aparato del plano PDF es cada uno del tablero. Les llegan sus hilos sin moverlos.",
        };
        yield return new MenuCommand("Poner prensaestopas y ventilación", () => Commit(PanelBuilder.AddEnclosureAccessories(_doc)))
        {
            Menu = MenuNames.Edit,
            ToolTip = "Un prensaestopas metálico por cable de campo en el suelo, del tamaño del cable; y, si el cálculo de temperatura lo pide, ventilador con filtro abajo en la puerta y filtro de salida arriba",
        };
        yield return new MenuCommand("Ajustar a la ventana", () => { foreach (var c in Canvases) c.Fit(); _view3d.ResetView(); }) { Menu = MenuNames.View };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (e.Key == Key.Delete) { DeleteSelected(); e.Handled = true; }
        else if (ctrl && e.Key == Key.Z) { Undo(); e.Handled = true; }
        else if (ctrl && e.Key == Key.Y) { Redo(); e.Handled = true; }
        else if (ctrl && e.Key == Key.S) { _ = SaveAsync(false); e.Handled = true; }
    }

    // ------------------------------------------------------------------ cambios

    private PanelCanvas ActiveCanvas => _tabs.SelectedIndex switch { 1 => _door, FacesTabIndex => _faces, _ => _plate };
    private PanelCanvas[] Canvases => [_plate, _door, _faces];
    private const int FacesTabIndex = 2, View3DTabIndex = 3;

    /// <summary>Pestaña y lienzo donde se edita un aparato según dónde va.</summary>
    private (int Tab, PanelCanvas Canvas) PlaceOf(PanelDevice d) =>
        d.Location == DeviceLocation.Door ? (1, _door) : d.Location.IsWall() ? (FacesTabIndex, _faces) : (0, _plate);

    /// <summary>Muestra y selecciona lo elegido en el árbol del armario (cambia de pestaña y de cara si hace falta).</summary>
    private void ShowItem(object item)
    {
        var rear = item switch { PanelDevice d => d.Rear, DinRail r => r.Rear, Duct k => k.Rear, _ => false };
        if (_doc.Enclosure.DoubleFront && rear != _rearView)
        {
            _rearView = rear;
            Refresh();
        }
        if (item is PanelDevice dev) ShowDevice(dev);
        else
        {
            _tabs.SelectedIndex = 0;
            _plate.Select(item);
        }
    }

    private void ShowDevice(PanelDevice d)
    {
        var (tab, canvas) = PlaceOf(d);
        _tabs.SelectedIndex = tab;
        canvas.Select(d);
    }

    private void OnSelection(PanelCanvas source)
    {
        _props.Show(_doc, source.Selected);
        _cabinetTree.Select(source.Selected);
        _library.SetSelectedDevice(source.Selected as PanelDevice);
        foreach (var other in Canvases)
            if (other != source && other.Selected is not null) other.Select(null, notify: false);
    }

    /// <summary>Tras un cambio: rehace cableado y listas, y guarda el paso para deshacer.</summary>
    private void Commit(string what)
    {
        _dirty = true;
        Refresh();
        if (_historyPos < _history.Count - 1) _history.RemoveRange(_historyPos + 1, _history.Count - _historyPos - 1);
        _history.Add(_doc.ToJson());
        if (_history.Count > 60) _history.RemoveAt(0);
        _historyPos = _history.Count - 1;
        _host.SetStatus(what);
    }

    private void Refresh(bool resetHistory = false)
    {
        // Tablero enlazado con un plano: los hilos del plano entre los aparatos enlazados, según dónde están ahora.
        PlanLinker.Rewire(_doc);
        _routes = DuctRouter.Rebuild(_doc);
        var checks = PanelChecks.Run(_doc, _routes);
        var problems = checks.Where(c => c.Level != CheckLevel.Info && c.Tag is not null).Select(c => c.Tag!);
        foreach (var t in _faceTabs) t.Update(_doc, Rear);
        _plate.Rear = _door.Rear = Rear;
        foreach (var c in Canvases) c.Load(_doc, _routes, problems);
        _view3d.Load(_doc, _routes);
        _props.Show(_doc, ActiveCanvas.Selected);
        _library.SetSelectedDevice(ActiveCanvas.Selected as PanelDevice);
        _cabinetTree.Load(_doc, ActiveCanvas.Selected);
        _summary.Text = $"{_doc.Name}{(_dirty ? " •" : "")}  —  {Reports.Summary(_doc)}";

        _wireTab.Content = WireTabContent();
        _terminalTab.Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 16,
                Children = { TableView(Reports.TerminalPlan(_doc), "Por dentro, el hilo que llega a cada borne; por fuera, el cable hacia el campo.", scroll: false), TableView(Reports.CableList(_doc), null, scroll: false) },
            },
        };
        _bomTab.Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 16,
                Children =
                {
                    TableView(Reports.BillOfMaterials(_doc), "Aparatos agrupados, montaje, bornes, cableado por calibre (+10 % de recortes) y los terminales o punteras de cada calibre. Escribe la referencia del fabricante en las propiedades de cada aparato.", scroll: false),
                    TableView(Reports.WireByGauge(_doc), "Metros de cable de cada calibre, todos los colores juntos. El calibre se elige en las propiedades del armario (por tipo de hilo) o en la pestaña Cableado (por potencial).", scroll: false),
                },
            },
        };
        _checksTab.Content = ChecksView(checks);
        var errors = checks.Count(c => c.Level == CheckLevel.Error);
        var warnings = checks.Count(c => c.Level == CheckLevel.Aviso);
        if (_tabs.ItemsSource is TabItem[] items)
            items[ChecksTabIndex].Header = errors + warnings == 0 ? "Comprobaciones ✓" : $"Comprobaciones ({errors + warnings})";
        if (resetHistory)
        {
            _history.Clear();
            _history.Add(_doc.ToJson());
            _historyPos = 0;
        }
    }

    private void Load(PanelDocument doc, string? path)
    {
        _doc = doc;
        _path = path;
        _dirty = false;
        _plate.Select(null);
        foreach (var c in Canvases) c.Fit();
        _view3d.ResetView();
        Refresh(resetHistory: true);
        _host.SetStatus($"Abierto «{doc.Name}». Mira la Vista 3D y las listas de Cableado y Materiales.");
    }

    private void Undo()
    {
        if (_historyPos <= 0) return;
        _historyPos--;
        Restore();
    }

    private void Redo()
    {
        if (_historyPos >= _history.Count - 1) return;
        _historyPos++;
        Restore();
    }

    private void Restore()
    {
        _doc = PanelDocument.FromJson(_history[_historyPos]);
        _plate.Select(null);
        _dirty = true;
        Refresh();
    }

    private void AddDevice(string kind)
    {
        var model = DeviceLibrary.Get(kind);
        var n = 1;
        while (_doc.FindTag($"{model.TagPrefix}{n}") is not null) n++;
        var d = DeviceLibrary.Create(kind, $"{model.TagPrefix}{n}");
        d.Rear = Rear;
        _doc.Devices.Add(d);
        AutoLayout.PlaceInFreeSpot(_doc, d);
        Commit($"Añadido {d.Tag}");
        ShowDevice(d);
    }

    private MenuFlyout? _addFlyout;
    private int _libraryStart;

    /// <summary>Librerías por fabricante, en submenús por marca (se rehace al importar un .edz).</summary>
    private void FillLibraryMenu()
    {
        _library.Reload();
        if (_addFlyout is not { } flyout) return;
        while (flyout.Items.Count > _libraryStart) flyout.Items.RemoveAt(flyout.Items.Count - 1);
        foreach (var brand in ManufacturerCatalog.Brands.Where(b => ManufacturerCatalog.OfBrand(b).Any(i => !DeviceLibrary.IsEnclosureAccessory(i.Kind))))
        {
            var sub = new MenuItem { Header = $"Librería {brand}" };
            foreach (var it in ManufacturerCatalog.OfBrand(brand).Where(i => !DeviceLibrary.IsEnclosureAccessory(i.Kind)).OrderBy(i => i.Reference, StringComparer.OrdinalIgnoreCase))
            {
                var item = new MenuItem { Header = $"{it.Reference} · {it.Description}{(it.Mesh is null ? "" : "  [3D]")}" };
                item.Click += (_, _) => AddCatalogDevice(it);
                sub.Items.Add(item);
            }
            flyout.Items.Add(sub);
        }
    }

    private async Task ImportLibraryAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Librería o modelo 3D de fabricante", AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Librería o modelo 3D (.edz, .stp, .step, .zip, .ema)") { Patterns = ["*.edz", "*.stp", "*.step", "*.zip", "*.ema"] },
                new FilePickerFileType("Paquete de fabricante (.edz)") { Patterns = ["*.edz"] },
                new FilePickerFileType("Modelo STEP de la web del fabricante (.stp, .step, .zip)") { Patterns = ["*.stp", "*.step", "*.zip"] },
                FilePickerFileTypes.All,
            ],
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await ImportLibraryFilesAsync(paths, null, null);
    }

    /// <summary>Lo que se puede soltar en Tableros desde el Explorador.</summary>
    private static readonly string[] DroppableExtensions = [".edz", ".stp", ".step", ".zip", ".ema"];

    /// <summary>
    /// Importa a la librería los archivos elegidos o arrastrados a la ventana. Si se soltaron sobre la placa o la
    /// puerta, además pone allí los aparatos importados (hasta unos pocos; de un paquete grande solo van a la librería).
    /// </summary>
    /// <returns>El resumen que se enseña en la barra de estado.</returns>
    private async Task<string> ImportLibraryFilesAsync(IReadOnlyList<string> dropped, DeviceLocation? location, (double X, double Y)? at, string? brandHint = null)
    {
        var paths = new List<string>();
        foreach (var p in dropped)
            if (Directory.Exists(p))
                paths.AddRange(Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories)
                    .Where(f => DroppableExtensions.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase))));
            else paths.Add(p);
        var closed = paths.Where(p => !DroppableExtensions.Any(e => p.EndsWith(e, StringComparison.OrdinalIgnoreCase))).ToList();
        paths = paths.Except(closed).ToList();
        if (paths.Count == 0)
        {
            var none = closed.Count > 0
                ? $"{Path.GetFileName(closed[0])}: Tableros importa paquetes .edz, modelos STEP (.stp, .step), .zip del fabricante y macros de EPLAN (.ema). Los archivos nativos de SolidWorks, Inventor, etc. son de formato cerrado: expórtalos en STEP."
                : "No hay nada que importar.";
            _host.SetStatus(none);
            return none;
        }
        _host.SetStatus($"Leyendo {paths.Count} archivo(s)…");
        try
        {
            var (packages, steps, notes) = await Task.Run(() => LibraryStore.Split(paths));
            var r = await Task.Run(() => LibraryStore.ImportPackages(packages));
            r.Notes.InsertRange(0, notes);
            // Descargado desde la página de un fabricante: si el STEP no dice su marca, se propone la de esa página.
            if (!string.IsNullOrWhiteSpace(brandHint))
                foreach (var c in steps.Where(c => string.IsNullOrWhiteSpace(c.Brand))) c.Brand = brandHint;

            // Los STEP se revisan uno a uno (marca, referencia, tipo y frente) antes de guardarlos.
            var chosen = new List<StepImporter.Candidate>();
            var askAll = true;
            for (var i = 0; i < steps.Count; i++)
            {
                if (steps[i].Raw.Triangles.Count == 0) { r.Notes.Add($"{steps[i].FileName}: no se encontró geometría que dibujar."); continue; }
                if (!askAll || TopLevel.GetTopLevel(this) is not Window owner) { chosen.Add(steps[i]); continue; }
                var answer = await new StepImportDialog(steps[i], i, steps.Count).ShowDialog<StepDialogResult?>(owner) ?? StepDialogResult.Cancel;
                if (answer == StepDialogResult.Cancel) break;
                if (answer == StepDialogResult.Skip) continue;
                chosen.Add(steps[i]);
                if (answer == StepDialogResult.SaveAll) askAll = false;
            }
            if (chosen.Count > 0)
            {
                _host.SetStatus($"Guardando {chosen.Count} modelo(s) en la librería…");
                var s = await Task.Run(() => LibraryStore.SaveSteps(chosen));
                r.Items.AddRange(s.Items);
                r.Notes.AddRange(s.Notes);
            }
            FillLibraryMenu();
            Refresh();
            var withMesh = r.Items.Count(i => i.Mesh is not null);
            var msg = r.Items.Count == 0
                ? "No se importó nada. " + string.Join(" ", r.Notes.Take(2))
                : $"Importados {r.Items.Count} modelos ({withMesh} con 3D) de {string.Join(", ", r.Items.Select(i => i.Brand).Distinct())}. Están en «Añadir aparato › Librería …».";
            if (r.Items.Count > 0 && r.Notes.Count > 0) msg += $" Avisos: {string.Join(" ", r.Notes.Take(2))}";
            if (closed.Count > 0) msg += $" {closed.Count} archivo(s) no son de un formato que se pueda leer (p. ej. {Path.GetFileName(closed[0])}): expórtalos en STEP.";
            _library.Reload();
            // Soltados en el tablero: se ponen ahí mismo (uno junto a otro).
            if (location is not null && r.Items.Count is > 0 and <= 6)
            {
                double dx = 0;
                foreach (var it in r.Items)
                {
                    var entry = new LibraryEntry(LibraryEntryKind.Catalog, it.Brand, it.Reference, it.Description) { Item = it };
                    AddFromLibrary(entry, location, at is { } p ? (p.X + dx, p.Y) : null);
                    dx += it.Width + 5;
                }
                msg = $"Importados y colocados {r.Items.Count} aparato(s). " + msg;
            }
            _host.SetStatus(msg);
            return msg;
        }
        catch (Exception ex)
        {
            _host.SetStatus($"No se pudo importar: {ex.Message}");
            return $"No se pudo importar: {ex.Message}";
        }
    }

    // ---- Descargar modelos 3D de las páginas de los fabricantes ----

    private readonly DownloadWatcher _downloads = new();
    private ManufacturerPortals.Settings? _portalSettings;
    private ManufacturersDialog? _manufacturers;
    private readonly List<string> _downloadLog = [];
    private bool _downloadsHooked;

    /// <summary>Abre (o trae al frente) la ventana de fabricantes, que vigila las descargas mientras el programa sigue abierto.</summary>
    private void ShowManufacturers()
    {
        if (_manufacturers is { } open) { open.Activate(); return; }
        if (!_downloadsHooked)
        {
            _downloadsHooked = true;
            _downloads.FileReady += path => Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = ImportDownloadedAsync([path]));
            _downloads.FileIgnored += (path, why) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                _host.SetStatus($"Descarga {Path.GetFileName(path)}: no se importa ({why})."));
            DetachedFromVisualTree += (_, _) => _downloads.Stop();
        }
        _portalSettings ??= ManufacturerPortals.Load();
        var dlg = new ManufacturersDialog(_downloads, _portalSettings, files => ImportDownloadedAsync(files));
        dlg.SetLog(_downloadLog);
        dlg.Closed += (_, _) => _manufacturers = null;
        _manufacturers = dlg;
        if (TopLevel.GetTopLevel(this) is Window owner) dlg.Show(owner);
        else dlg.Show();
    }

    /// <summary>Pasa a la librería lo que se acaba de descargar (de uno en uno, para no abrir dos preguntas a la vez).</summary>
    private readonly SemaphoreSlim _downloadGate = new(1, 1);

    private async Task ImportDownloadedAsync(IReadOnlyList<string> files)
    {
        await _downloadGate.WaitAsync();
        try
        {
            var msg = await ImportLibraryFilesAsync(files, null, null, _downloads.BrandHint);
            var names = files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} archivos";
            var line = $"{DateTime.Now:HH:mm}  {names}: {msg}";
            _downloadLog.Add(line);
            _manufacturers?.AddLog(line);
            _library.SelectCategory(LibraryCategory.Devices);
        }
        finally { _downloadGate.Release(); }
    }

    private void AddCatalogDevice(CatalogItem it)
    {
        var model = DeviceLibrary.Get(it.Kind);
        var n = 1;
        while (_doc.FindTag($"{model.TagPrefix}{n}") is not null) n++;
        var d = DeviceLibrary.Create(it.Kind, $"{model.TagPrefix}{n}");
        ManufacturerCatalog.Apply(d, it);
        d.Rear = Rear;
        _doc.Devices.Add(d);
        AutoLayout.PlaceInFreeSpot(_doc, d);
        Commit($"Añadido {d.Tag} ({it.FullReference})");
        ShowDevice(d);
    }

    // ------------------------------------------------------------------ accesorios de envolvente

    /// <summary>Botón «Canaletas y accesorios»: canaletas y bandejas, prensaestopas y ventilación, por marca.</summary>
    private Button BuildAccessoryButton()
    {
        var button = new Button { Content = "🌀 Canaletas y accesorios ▾", Margin = new Thickness(0, 0, 4, 0) };
        ToolTip.SetTip(button, "Canaletas y bandejas de varias marcas para la placa; prensaestopas para el suelo o el techo; ventiladores con filtro, filtros de salida y rejillas para la puerta o los laterales.");
        var flyout = new MenuFlyout();

        var ducts = new MenuItem { Header = "Canaletas y bandejas (placa)" };
        foreach (var brand in DuctCatalog.Brands)
        {
            var sub = new MenuItem { Header = brand };
            foreach (var series in DuctCatalog.All.Where(m => m.Brand == brand).GroupBy(m => m.Series))
            {
                var target = series.Count() > 1 && DuctCatalog.All.Count(m => m.Brand == brand) > 8 ? new MenuItem { Header = series.Key } : sub;
                if (target != sub) sub.Items.Add(target);
                foreach (var m in series)
                {
                    var h = new MenuItem { Header = $"{m.Reference} · {DuctModel.StyleName(m.Style).ToLowerInvariant()} {m.Width:0.#}×{m.Depth:0.#} mm{(m.Verified ? "" : "  (medida típica)")}" };
                    var vertical = new MenuItem { Header = "Vertical" };
                    var horizontal = new MenuItem { Header = "Horizontal" };
                    horizontal.Click += (_, _) => AddDuct(false, m);
                    vertical.Click += (_, _) => AddDuct(true, m);
                    h.Items.Add(horizontal);
                    h.Items.Add(vertical);
                    target.Items.Add(h);
                }
            }
            ducts.Items.Add(sub);
        }
        flyout.Items.Add(ducts);

        MenuItem Group(string header, Func<string, bool> kinds, string[] generic)
        {
            var group = new MenuItem { Header = header };
            foreach (var brand in ManufacturerCatalog.Brands)
            {
                var items = ManufacturerCatalog.OfBrand(brand).Where(i => kinds(i.Kind)).ToList();
                if (items.Count == 0) continue;
                var sub = new MenuItem { Header = brand };
                foreach (var it in items)
                {
                    var mi = new MenuItem { Header = $"{it.Reference} · {it.Description}{(it.Verified ? "" : "  (medida típica)")}" };
                    mi.Click += (_, _) => AddCatalogDevice(it);
                    sub.Items.Add(mi);
                }
                group.Items.Add(sub);
            }
            foreach (var kind in generic)
            {
                var mi = new MenuItem { Header = $"Genérico · {DeviceLibrary.Get(kind).Name}" };
                mi.Click += (_, _) => AddDevice(kind);
                group.Items.Add(mi);
            }
            return group;
        }
        flyout.Items.Add(Group("Prensaestopas (suelo, techo o laterales)", k => k == "prensaestopas", ["prensaestopas"]));
        flyout.Items.Add(Group("Ventilación (puerta o laterales)", k => k is "ventilador" or "filtro_salida" or "rejilla", ["ventilador", "filtro_salida", "rejilla"]));
        var auto = new MenuItem { Header = "⚙ Poner prensaestopas y ventilación automáticamente" };
        auto.Click += (_, _) => Commit(PanelBuilder.AddEnclosureAccessories(_doc));
        flyout.Items.Add(new Separator());
        flyout.Items.Add(auto);
        button.Flyout = flyout;
        return button;
    }

    // ------------------------------------------------------------------ panel de la librería

    private async Task LoadLibrariesAsync()
    {
        _host.SetStatus("Cargando las librerías de fabricante…");
        try
        {
            var notes = await Task.Run(LibraryStore.EnsureLoaded);
            FillLibraryMenu();
            Refresh();
            _host.SetStatus(notes.Count == 0 ? "Librerías cargadas." : $"Librerías cargadas. Avisos: {string.Join(" ", notes.Take(2))}");
        }
        catch (Exception ex) { _host.SetStatus($"No se pudieron cargar las librerías de fabricante: {ex.Message}"); }
    }

    /// <summary>
    /// Pone en el tablero lo elegido en el panel de la librería. Un aparato va a <paramref name="at"/> (soltado en la
    /// placa o la puerta) o al primer hueco libre; un armario cambia la caja del tablero.
    /// </summary>
    private void AddFromLibrary(LibraryEntry entry, DeviceLocation? location, (double X, double Y)? at)
    {
        if (entry.Enclosure is { } model)
        {
            var e = _doc.Enclosure;
            model.ApplyTo(e);
            foreach (var c in Canvases) c.Fit();
            _view3d.ResetView();
            var warn = e.DoubleFront && !model.FloorStanding ? " Ojo: es mural y el doble frente pide un armario de pie." : "";
            Commit($"Armario: {model.FullReference} ({model.Height:0} × {model.Width:0} × {model.Depth:0} mm). Pulsa «⚙ Distribuir» si quieres recolocar los aparatos.{warn}");
            _plate.Select(null);
            return;
        }
        if (entry.Duct is { } duct)
        {
            var k = LibraryIndex.AddDuct(_doc, duct, Rear, at: at);
            if (_tabs.SelectedIndex != View3DTabIndex) _tabs.SelectedIndex = 0;
            Commit($"Añadida {DuctModel.StyleName(duct.Style).ToLowerInvariant()} {duct.FullReference}. El largo y si va vertical se cambian en sus propiedades, a la derecha.");
            _plate.Select(k);
            return;
        }
        var d = LibraryIndex.AddDevice(_doc, entry, Rear, location, at);
        // Desde la vista 3D se queda en la 3D, para verlo montado; si no, se va a la placa o a la puerta.
        if (_tabs.SelectedIndex != View3DTabIndex) _tabs.SelectedIndex = PlaceOf(d).Tab;
        var outside = d.Location == DeviceLocation.Plate && d.X >= _doc.Enclosure.PlateWidth;
        Commit($"Añadido {d.Tag} ({(d.Reference is { Length: > 0 } r ? r : entry.Title)})"
               + (outside ? ". No cabía en ningún carril: está a la derecha de la placa, arrástralo a su sitio." : ""));
        PlaceOf(d).Canvas.Select(d);
    }

    // ------------------------------------------------------------------ cambiar un aparato por otro de la librería

    /// <summary>Clic derecho sobre un aparato, carril o canaleta: bloquear, cambiar por otro de la librería y borrar.</summary>
    private void ItemMenu(PanelCanvas canvas, object item)
    {
        if (item is not ILockable lockable) return;
        var more = new List<Control>();
        string title;
        switch (item)
        {
            case PanelDevice d:
                title = $"{d.Tag} · {(d.Reference is { Length: > 0 } rf ? rf : d.Description)}";
                var swap = new MenuItem { Header = "🔍 Cambiar por otro de la librería…", IsEnabled = !d.LockSize };
                if (d.LockSize) ToolTip.SetTip(swap, "Tiene el tamaño bloqueado: desbloquéalo para cambiarlo por otro modelo.");
                swap.Click += (_, _) => _ = ReplaceAsync(d);
                more.Add(swap);
                if (_doc.Enclosure.DoubleFront && d.Location is DeviceLocation.Plate or DeviceLocation.Door)
                {
                    var face = new MenuItem { Header = d.Rear ? "↻ Pasar a la cara frontal" : "↻ Pasar a la cara trasera" };
                    face.Click += (_, _) => MoveToFace(d, !d.Rear);
                    more.Add(face);
                }
                var link = new MenuItem { Header = d.PlanTag is null ? "🔗 ¿Cuál es en el plano?…" : $"🔗 Enlazado con {d.PlanTag} del plano…" };
                ToolTip.SetTip(link, "Elige qué aparato del plano PDF es este. Si aún no hay plano, primero lo pide.");
                link.Click += (_, _) => _ = OpenLinkDialogAsync(d.PlanTag);
                more.Add(link);
                break;
            case DinRail rl:
                title = $"Carril DIN · {rl.Length:0} mm";
                break;
            case Duct k:
                title = $"{DuctModel.StyleName(k.Style)} · {(k.Model?.FullReference ?? k.SizeText)}";
                break;
            default:
                return;
        }
        var place = new MenuItem { Header = "📐 Colocar con medidas…" };
        place.Click += (_, _) => _ = PlaceExactlyAsync();
        more.Add(place);
        var delete = new MenuItem { Header = "🗑 Borrar" };
        delete.Click += (_, _) => DeleteSelected();
        more.Add(delete);
        LockUi.Menu(title, [lockable], what =>
        {
            Commit(what);
            canvas.Select(item, notify: false);
            _props.Show(_doc, item);
        }, more: more).Open(canvas);
    }

    /// <summary>Colocar con medidas (y repetir en fila) lo seleccionado.</summary>
    private async Task PlaceExactlyAsync()
    {
        var canvas = ActiveCanvas;
        if (canvas.Selected is not { } item || Placement.Box(item) is null || TopLevel.GetTopLevel(this) is not Window owner) return;
        if (item is Simulador.Core.Editing.ILockable { LockPosition: true } l)
        {
            _host.SetStatus(ObjectLock.Describe(l, NameOf(item)));
            return;
        }
        var origin = item is PanelDevice { Location: DeviceLocation.Door } ? "la esquina superior izquierda de la puerta"
            : item is PanelDevice pd && pd.Location.IsWall() ? $"la esquina superior izquierda de la cara ({pd.Location.Name().ToLowerInvariant()})"
            : "la esquina superior izquierda de la placa";
        var req = await new PlacementDialog(item, NameOf(item), origin).ShowDialog<PlacementRequest?>(owner);
        if (req is null) return;
        Placement.Set(item, req.Grip, req.X, req.Y);
        var copies = req.Copies > 0 ? Placement.Repeat(_doc, item, req.Copies, req.Dx, req.Dy) : [];
        Commit(copies.Count > 0
            ? $"{NameOf(item)} colocado en {req.X:0.#}, {req.Y:0.#} mm y {copies.Count} copias cada {req.Dx:0.#}, {req.Dy:0.#} mm"
            : $"{NameOf(item)} colocado en {req.X:0.#}, {req.Y:0.#} mm ({Placement.GripNames[(int)req.Grip].ToLowerInvariant()})");
        if (copies.Count > 0) canvas.SelectMany(copies.Prepend(item));
        else canvas.Select(item);
    }

    private static string NameOf(object item) => item switch
    {
        PanelDevice d => d.Tag,
        DinRail r => $"Carril DIN de {r.Length:0} mm",
        Duct k => $"Canaleta de {k.Length:0} mm",
        _ => "",
    };

    private void AlignSelected(AlignKind kind)
    {
        var items = ActiveCanvas.SelectedItems.ToList();
        var n = Placement.Align(items, kind);
        Commit(n > 0 ? $"Alineados {n} con {NameOf(items[0])}" : "Ya estaban alineados (o bloqueados)");
        ActiveCanvas.SelectMany(items);
    }

    private void DistributeSelected(bool horizontal)
    {
        var items = ActiveCanvas.SelectedItems.ToList();
        var n = Placement.Distribute(items, horizontal);
        Commit(n > 0 ? $"Repartidos {items.Count} con el mismo hueco" : "Nada que repartir");
        ActiveCanvas.SelectMany(items);
    }

    private void ShowWorkshop()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        _ = new WorkshopWindow(_doc).ShowDialog(owner);
    }

    /// <summary>Abre el buscador de librerías para el aparato y lo cambia por el modelo elegido.</summary>
    private async Task ReplaceAsync(PanelDevice d)
    {
        if (d.LockSize) { _host.SetStatus(ObjectLock.Describe(d, d.Tag)); return; }
        if (TopLevel.GetTopLevel(this) is not Window owner || !_doc.Devices.Contains(d)) return;
        while (true)
        {
            var choice = await new ReplaceDeviceDialog(d).ShowDialog<ReplaceChoice?>(owner);
            if (choice is null) return;
            if (choice.ImportFirst)
            {
                await ImportLibraryAsync();
                continue;
            }
            if (choice.Item is { } item) Replace(d, item);
            return;
        }
    }

    private void Replace(PanelDevice d, CatalogItem item)
    {
        if (d.LockSize)
        {
            _host.SetStatus(ObjectLock.Describe(d, d.Tag) + " Por eso no se cambia por otro modelo.");
            _props.Show(_doc, d);
            return;
        }
        var r = DeviceSwap.Replace(_doc, d, item);
        Commit(r.Warnings.Count == 0 ? r.Message : $"{r.Message}. {string.Join(" ", r.Warnings)}");
        PlaceOf(d).Canvas.Select(d, notify: false);
        _props.Show(_doc, d);
    }

    private void AddRail()
    {
        var y = _doc.RailsOf(Rear).Select(r => r.Y + 150).DefaultIfEmpty(100).Max();
        var rail = new DinRail { Rear = Rear, X = 45, Y = Math.Min(y, _doc.Enclosure.PlateHeight - 60), Length = Math.Max(100, _doc.Enclosure.PlateWidth - 90) };
        _doc.Rails.Add(rail);
        _tabs.SelectedIndex = 0;
        Commit("Añadido carril");
        _plate.Select(rail);
    }

    private void AddDuct(bool vertical, DuctModel? model = null)
    {
        var e = _doc.Enclosure;
        var k = vertical
            ? new Duct { Rear = Rear, Vertical = true, X = e.PlateWidth / 2 - 20, Y = 40, Length = e.PlateHeight - 40 }
            : new Duct { Rear = Rear, X = 40, Y = e.PlateHeight / 2, Length = e.PlateWidth - 80 };
        model?.ApplyTo(k);
        _doc.Ducts.Add(k);
        _tabs.SelectedIndex = 0;
        Commit(model is null ? "Añadida canaleta" : $"Añadida {DuctModel.StyleName(model.Style).ToLowerInvariant()} {model.FullReference}");
        _plate.Select(k);
    }

    private void DeleteSelected()
    {
        var canvas = ActiveCanvas;
        var items = canvas.SelectedItems.ToList();
        if (items.Count == 0) return;
        foreach (var o in items)
            switch (o)
            {
                case PanelDevice d: _doc.Devices.Remove(d); break;
                case DinRail r: _doc.Rails.Remove(r); break;
                case Duct k: _doc.Ducts.Remove(k); break;
            }
        canvas.Select(null);
        Commit(items.Count > 1 ? $"Borrados {items.Count} elementos" : "Borrado");
    }

    // ------------------------------------------------------------------ esquema

    private Schematic? OpenSchematic()
    {
        var json = ModuleExchange.TryGet(ModuleExchange.ElectricSchematic);
        if (json is null)
        {
            _host.SetStatus("Abre primero la pestaña «Instalaciones eléctricas» con el esquema que quieres montar (o usa «Nuevo desde un esquema .selx…»).");
            return null;
        }
        var s = Schematic.FromJson(json);
        if (s.Elements.Count == 0)
        {
            _host.SetStatus("El esquema de Instalaciones eléctricas está vacío.");
            return null;
        }
        return s;
    }

    private void FromOpenSchematic()
    {
        if (OpenSchematic() is { } s) Load(PanelBuilder.FromSchematic(s), null);
    }

    /// <summary>Cambia cómo se hacen las regletas y las rehace desde el esquema del tablero.</summary>
    private void SetStrips(bool? bridges, int? spares)
    {
        if (_doc.Schematic is null)
        {
            _host.SetStatus("Este tablero no viene de un esquema: las regletas se hacen al crearlo desde el esquema.");
            return;
        }
        if (bridges is { } b) _doc.Strips.Bridges = b;
        if (spares is { } n) _doc.Strips.Spares = n;
        PanelBuilder.UpdateFromSchematic(_doc, _doc.Schematic);
        var strips = string.Join(", ", _doc.Devices.Where(d => d.Kind == "regleta").Select(d => $"{d.Tag} ({d.Terminals.Count / 2})"));
        Commit($"Regletas rehechas: {(_doc.Strips.Bridges ? $"un borne por cable, {_doc.Bridges.Count} puentes" : "cables del mismo hilo en un borne")}" +
               $"{(_doc.Strips.Spares > 0 ? $", {_doc.Strips.Spares} de reserva en X1" : "")} · {strips}");
    }

    private void UpdateFromOpenSchematic()
    {
        var s = OpenSchematic();
        if (s is null) return;
        var msg = PanelBuilder.UpdateFromSchematic(_doc, s);
        Commit(msg);
    }

    private void NewEmpty()
    {
        var doc = new PanelDocument();
        AutoLayout.Arrange(doc, chooseEnclosure: false);
        doc.Rails.Add(new DinRail { X = 45, Y = 100, Length = doc.Enclosure.PlateWidth - 90 });
        Load(doc, null);
    }

    // ------------------------------------------------------------------ archivos

    private static readonly FilePickerFileType PanelType = new("Tablero (.tablero)") { Patterns = ["*.tablero"] };
    private static readonly FilePickerFileType SelxType = new("Esquema eléctrico (.selx)") { Patterns = ["*.selx"] };

    private async Task FromSelxAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Esquema del tablero", FileTypeFilter = [SelxType, FilePickerFileTypes.All] });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        try
        {
            Load(PanelBuilder.FromSchematic(Schematic.FromJson(await File.ReadAllTextAsync(path))), null);
        }
        catch (Exception ex)
        {
            _host.SetStatus($"No se pudo leer {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    private async Task ImportPdfAsync(bool? doubleFront)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Plano eléctrico en PDF", FileTypeFilter = [new FilePickerFileType("Plano PDF") { Patterns = ["*.pdf"] }, FilePickerFileTypes.All],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        _host.SetStatus($"Leyendo {Path.GetFileName(path)}…");
        try
        {
            // Un plano de cien páginas tarda unos segundos (varios minutos si hay que reconocer letras dibujadas):
            // se lee fuera de la interfaz y la barra de estado dice por qué página va.
            var progress = new Progress<string>(m => _host.SetStatus($"{Path.GetFileName(path)}: {m}"));
            var result = await Task.Run(() => PlanImporter.Import(path, PlanOcr.Default(), progress, doubleFront: doubleFront));
            var d = result.Document;
            if (d.Devices.Count == 0 || d.Plan is null || TopLevel.GetTopLevel(this) is not Window owner)
            {
                ShowImported(result, path);
                return;
            }
            // Las dos maneras de trabajar: montar el tablero con el plano, o enlazarlo con el tablero ya armado.
            var choice = await new PlanImportDialog(result, _doc).ShowDialog<PlanImportChoice?>(owner);
            if (choice is null) { _host.SetStatus("Importación cancelada."); return; }
            if (choice.LinkToCurrent)
            {
                var work = _doc.Clone();
                PlanLinker.Attach(work, d.Plan, linkAll: false);
                work.Schematic = null;
                var auto = PlanLinker.AutoLink(work);
                if (await new PlanLinkDialog(work, Rear).ShowDialog<bool>(owner))
                {
                    _doc = work;
                    var inside = d.Plan.Devices.Where(p => p.Location != DeviceLocation.Field).ToList();
                    var linked = inside.Count(p => PlanLinker.LinkedTo(_doc, p.Tag) is not null);
                    Commit($"Plano «{d.Plan.FileName}» enlazado con el tablero: {linked} de {inside.Count} aparatos enlazados{(auto > 0 ? $" ({auto} solos por coincidencia)" : "")}. Lo que falta se ve en Comprobaciones.");
                }
                else _host.SetStatus("No se ha cambiado el tablero.");
                return;
            }
            var sameAsRead = choice.Enclosure.Auto && choice.Enclosure.DoubleFront == d.Enclosure.DoubleFront;
            var fits = sameAsRead || choice.Enclosure.ArrangeIn(d);
            if (!sameAsRead)
            {
                var e = d.Enclosure;
                d.ImportNotes.Add($"Armario elegido: {(e.Reference is not null ? $"{e.Brand} {e.Reference} · " : "")}{e.Width:0}×{e.Height:0}×{e.Depth:0} mm{(e.DoubleFront ? ", doble frente" : "")}." +
                                  (fits ? "" : " No cabe todo: lo que sobra queda a la derecha de la placa; elige uno más grande o pásalo a la otra cara."));
            }
            ShowImported(result, path);
            if (!fits) _host.SetStatus("No cabe todo en ese armario: lo que sobra está a la derecha de la placa. Elige uno más grande o reparte entre la placa frontal y la trasera.");
        }
        catch (Exception ex)
        {
            _host.SetStatus($"No se pudo leer {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    private void ShowImported(PlanImportResult result, string path)
    {
        _rearView = false;
        Load(result.Document, null);
        _dirty = true;
        Refresh();
        _tabs.SelectedIndex = result.Document.Devices.Count > 0 ? 0 : ChecksTabIndex;
        var d = result.Document;
        _host.SetStatus(d.Devices.Count == 0
            ? $"{Path.GetFileName(path)}: no se encontraron aparatos. Mira el informe en Comprobaciones."
            : $"{Path.GetFileName(path)}: {result.Pages} páginas, {d.Devices.Count} aparatos y {d.Wires.Count} hilos. Mueve a mano lo que quieras; informe completo en Comprobaciones.");
    }

    // ------------------------------------------------------------------ enlazar con el plano

    /// <summary>Ventana para enlazar uno a uno. Sin plano todavía, primero se importa (y se elige «Enlazar»).</summary>
    private async Task OpenLinkDialogAsync(string? focusTag)
    {
        if (_doc.Plan is null)
        {
            _host.SetStatus("Elige el plano PDF y, en la ventana siguiente, «Enlazar con el tablero que tengo abierto».");
            await ImportPdfAsync(null);
            return;
        }
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var work = _doc.Clone();
        if (await new PlanLinkDialog(work, Rear, focusTag).ShowDialog<bool>(owner))
        {
            _doc = work;
            var inside = work.Plan!.Devices.Where(p => p.Location != DeviceLocation.Field).ToList();
            var linked = inside.Count(p => PlanLinker.LinkedTo(work, p.Tag) is not null);
            Commit($"Enlaces con el plano: {linked} de {inside.Count} aparatos enlazados.");
        }
    }

    /// <summary>Desde las propiedades: este aparato es <paramref name="planTag"/> en el plano (null = quitar el enlace).</summary>
    private void LinkDevice(PanelDevice d, string? planTag)
    {
        if (planTag is null)
        {
            PlanLinker.Unlink(_doc, d);
            Commit($"{d.Tag} ya no está enlazado con el plano");
        }
        else Commit(PlanLinker.Link(_doc, d, planTag));
        PlaceOf(d).Canvas.Select(d, notify: false);
        _props.Show(_doc, d);
    }

    /// <summary>Pasa un aparato a la placa (o puerta) frontal o trasera, al primer hueco libre, y muestra esa cara.</summary>
    private void MoveToFace(PanelDevice d, bool rear)
    {
        if (!_doc.Enclosure.DoubleFront || d.Rear == rear) return;
        d.Rear = rear;
        if (d.Location == DeviceLocation.Plate) AutoLayout.PlaceInFreeSpot(_doc, d);
        else if (d.Location == DeviceLocation.Door) AutoLayout.PlaceAccessory(_doc, d);
        _rearView = rear;
        Commit($"{d.Tag} pasado a la cara {(rear ? "trasera" : "frontal")}");
        ShowDevice(d);
    }

    private Control WithFaceTabs(PanelCanvas canvas, string what)
    {
        var tabs = new FaceTabs(what);
        tabs.FaceChosen += rear =>
        {
            if (_rearView == rear) return;
            _rearView = rear;
            _plate.Select(null, notify: false);
            _door.Select(null, notify: false);
            Refresh();
            _plate.Fit();
            _door.Fit();
        };
        tabs.AddRearRequested += AddRearFace;
        _faceTabs.Add(tabs);
        var dock = new DockPanel();
        SetDock(tabs, Dock.Top);
        dock.Children.Add(tabs);
        dock.Children.Add(canvas);
        return dock;
    }

    /// <summary>
    /// «＋ Trasera»: convierte el armario en doble frente sin mover nada de la cara frontal. La placa trasera empieza con
    /// sus canaletas laterales y un carril, para ir poniendo aparatos.
    /// </summary>
    private void AddRearFace()
    {
        var e = _doc.Enclosure;
        e.DoubleFront = true;
        e.AgainstWall = false;
        var pw = e.PlateWidth;
        var ph = e.PlateHeight;
        _doc.Ducts.Add(new Duct { Rear = true, Vertical = true, X = 0, Y = 0, Length = ph });
        _doc.Ducts.Add(new Duct { Rear = true, Vertical = true, X = pw - 40, Y = 0, Length = ph });
        _doc.Ducts.Add(new Duct { Rear = true, X = 40, Y = 0, Length = pw - 80 });
        _doc.Rails.Add(new DinRail { Rear = true, X = 45, Y = 100, Length = Math.Max(100, pw - 90) });
        _rearView = true;
        var deep = _doc.PlateOf(false).Select(d => d.Depth).DefaultIfEmpty(0).Max();
        var warn = e.Kind != EnclosureKind.ArmarioDePie ? " Ojo: el armario es mural; el doble frente suele ir en un armario de pie." : "";
        if (deep > e.UsableDepth) warn += $" Con {e.Depth:0} mm de fondo quedan {e.UsableDepth:0} mm por cara y hay aparatos de {deep:0} mm: sube el fondo en las propiedades del armario.";
        _plate.Fit();
        _door.Fit();
        Commit("Placa trasera añadida (vacía): pon aquí aparatos, carriles y canaletas. «⚙ Distribuir» reparte todo entre las dos caras." + warn);
    }

    private const int ChecksTabIndex = 7;

    private async Task OpenAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Abrir tablero", FileTypeFilter = [PanelType, FilePickerFileTypes.All] });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        try
        {
            Load(PanelDocument.FromJson(await File.ReadAllTextAsync(path)), path);
        }
        catch (Exception ex)
        {
            _host.SetStatus($"No se pudo abrir {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    private async Task SaveAsync(bool askName)
    {
        var path = _path;
        if (askName || path is null)
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } sp) return;
            var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Guardar tablero", DefaultExtension = "tablero", SuggestedFileName = _doc.Name, FileTypeChoices = [PanelType],
            });
            path = file?.TryGetLocalPath();
            if (path is null) return;
        }
        await File.WriteAllTextAsync(path, _doc.ToJson());
        _path = path;
        _dirty = false;
        Refresh();
        _host.SetStatus($"Guardado {Path.GetFileName(path)}");
    }

    private async Task ExportAsync(ReportTable table, string suffix)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } sp) return;
        var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Exportar {table.Title.ToLowerInvariant()}", DefaultExtension = "csv", SuggestedFileName = $"{_doc.Name} - {suffix}",
            FileTypeChoices = [new FilePickerFileType("CSV para Excel") { Patterns = ["*.csv"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        await File.WriteAllTextAsync(path, table.ToCsv(), new System.Text.UTF8Encoding(true));
        _host.SetStatus($"Exportado {Path.GetFileName(path)}");
    }

    // ------------------------------------------------------------------ tablas

    /// <summary>Pestaña Cableado: elegir el calibre de un potencial y la lista de hilos.</summary>
    private Control WireTabContent()
    {
        var unit = _doc.GaugeUnit;
        var numbers = _doc.Wires.Select(w => w.Number).Distinct()
            .OrderBy(n => int.TryParse(n, out var i) ? i : int.MaxValue).ThenBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        string Item(string n)
        {
            var w = _doc.Wires.First(x => x.Number == n);
            return $"Hilo {n} · {Reports.KindName(w.Kind)} · {WireGauge.Label(w.Section, unit)}{(_doc.SectionByWire.ContainsKey(n) ? " (fijado)" : "")}";
        }
        var potential = new ComboBox { ItemsSource = numbers.Select(Item).ToList(), SelectedIndex = numbers.Count > 0 ? 0 : -1, MinWidth = 260 };
        var gauge = new AutoCompleteBox
        {
            ItemsSource = WireGauge.For(unit).Select(g => g.Name).ToList(),
            FilterMode = AutoCompleteFilterMode.StartsWith,
            Watermark = unit == GaugeUnit.Awg ? "p. ej. 14 AWG" : "p. ej. 2,5 mm²",
            MinWidth = 140,
        };
        ToolTip.SetTip(gauge, "Escriba el calibre: 2,5 · 2,5 mm² · 14 AWG · #12 · 1/0 · 250 kcmil");
        var set = new Button { Content = "Fijar calibre" };
        var auto = new Button { Content = "Volver al calculado" };
        var allKind = new Button { Content = "A todos los de su tipo" };
        ToolTip.SetTip(allKind, "Pone este calibre a todos los hilos del mismo tipo (potencia, neutro, tierra, mando CA o mando CC).");
        var info = new TextBlock { Foreground = Brushes.Firebrick, VerticalAlignment = VerticalAlignment.Center };
        string? Selected() => potential.SelectedIndex >= 0 && potential.SelectedIndex < numbers.Count ? numbers[potential.SelectedIndex] : null;
        double? Read()
        {
            var v = WireGauge.Parse(gauge.Text, unit);
            info.Text = v is null ? "Calibre no reconocido." : "";
            return v;
        }
        set.Click += (_, _) =>
        {
            if (Selected() is not { } n || Read() is not { } v) return;
            _doc.SectionByWire[n] = v;
            Commit($"Hilo {n}: {WireGauge.Label(v, unit)}");
        };
        allKind.Click += (_, _) =>
        {
            if (Selected() is not { } n || Read() is not { } v) return;
            var kind = _doc.Wires.First(w => w.Number == n).Kind;
            _doc.SectionByKind[kind] = v;
            foreach (var k in _doc.Wires.Where(w => w.Kind == kind).Select(w => w.Number).Distinct()) _doc.SectionByWire.Remove(k);
            Commit($"Hilos de {Reports.KindName(kind)}: {WireGauge.Label(v, unit)}");
        };
        auto.Click += (_, _) =>
        {
            if (Selected() is not { } n) return;
            _doc.SectionByWire.Remove(n);
            Commit($"Hilo {n}: calibre calculado");
        };
        var bar = new WrapPanel
        {
            Margin = new Thickness(0, 0, 0, 6),
            Children = { new TextBlock { Text = "Calibre del potencial ", VerticalAlignment = VerticalAlignment.Center }, potential, gauge, set, allKind, auto, info },
        };
        foreach (var c in bar.Children) c.Margin = new Thickness(0, 2, 6, 2);
        var panel = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        panel.Children.Add(bar);
        panel.Children.Add(TableView(Reports.WireList(_doc), "Cada hilo de borne a borne, con el número de su potencial, calibre, color y largo por las canaletas. El largo incluye 60 mm por punta para pelar y peinar, y la reserva de cable de cada conexión (una U dentro de la canaleta; se cambia en las propiedades del armario). El calibre de cada tipo de hilo se elige en las propiedades del armario; aquí se fija el de un potencial concreto."));
        return panel;
    }

    private Control TableView(ReportTable table, string? note, bool scroll = true)
    {
        var grid = new Grid { Margin = new Thickness(0, 4) };
        for (var c = 0; c < table.Headers.Count; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var c = 0; c < table.Headers.Count; c++)
        {
            var h = new Border
            {
                Background = Application.Current?.FindResource("SimAccentSoftBrush") as IBrush ?? Brushes.AliceBlue,
                Padding = new Thickness(8, 4),
                Child = new TextBlock { Text = table.Headers[c], FontWeight = FontWeight.SemiBold },
            };
            Grid.SetColumn(h, c);
            grid.Children.Add(h);
        }
        for (var r = 0; r < table.Rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var c = 0; c < table.Rows[r].Count; c++)
            {
                var cell = new Border
                {
                    Padding = new Thickness(8, 3),
                    Background = r % 2 == 1 ? new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFA)) : Brushes.Transparent,
                    Child = new SelectableTextBlock { Text = table.Rows[r][c], MaxWidth = 460, TextWrapping = TextWrapping.Wrap },
                };
                Grid.SetRow(cell, r + 1);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.Add(new TextBlock { Text = table.Title, FontSize = 16, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(new TextBlock { Text = $"{table.Rows.Count} líneas", Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
        var copy = new Button { Content = "📋 Copiar para Excel" };
        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb) await cb.SetTextAsync(table.ToTabbed());
            _host.SetStatus($"{table.Title} copiada: pégala en Excel.");
        };
        var csv = new Button { Content = "💾 Guardar CSV…" };
        csv.Click += (_, _) => _ = ExportAsync(table, table.Title.ToLowerInvariant());
        header.Children.Add(copy);
        header.Children.Add(csv);

        var stack = new StackPanel { Margin = new Thickness(12), Spacing = 6 };
        stack.Children.Add(header);
        if (note is not null) stack.Children.Add(new TextBlock { Text = note, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(grid);
        return scroll ? new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto } : stack;
    }

    private Control ChecksView(List<PanelCheck> checks)
    {
        var stack = new StackPanel { Margin = new Thickness(12), Spacing = 6 };
        stack.Children.Add(new TextBlock { Text = "Comprobaciones", FontSize = 16, FontWeight = FontWeight.Bold });
        stack.Children.Add(new TextBlock
        {
            Text = "Se repasan solas con cada cambio. Haz clic en una línea con designación para seleccionar el aparato. " +
                   "El cálculo de temperatura es una estimación simplificada (método de superficie eficaz de IEC 60890).",
            Opacity = 0.7, TextWrapping = TextWrapping.Wrap,
        });
        foreach (var c in checks)
        {
            var (icon, color) = c.Level switch
            {
                CheckLevel.Error => ("⛔", Color.FromRgb(0xFD, 0xEC, 0xEA)),
                CheckLevel.Aviso => ("⚠", Color.FromRgb(0xFF, 0xF6, 0xE0)),
                _ => ("ℹ", Color.FromRgb(0xEE, 0xF4, 0xFB)),
            };
            var row = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(color),
                Content = new TextBlock { Text = $"{icon}  {c.Message}", TextWrapping = TextWrapping.Wrap },
            };
            row.Click += (_, _) =>
            {
                if (c.Tag is null || _doc.FindTag(c.Tag) is not { } d || d.Location == DeviceLocation.Field) return;
                ShowDevice(d);
            };
            stack.Children.Add(row);
        }
        return new ScrollViewer { Content = stack };
    }
}
