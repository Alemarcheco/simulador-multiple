using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Simulador.Cad3D.Geometry;
using Simulador.Cad3D.Geometry.Export;
using Simulador.Cad3D.Geometry.Model;
using Simulador.Cad3D.Geometry.Scan;
using Simulador.Cad3D.Geometry.Templates;
using Simulador.Cad3D.Rendering;
using Simulador.Core.Model3D;
using Simulador.Core.Modules;
using Simulador.Ui;

namespace Simulador.Cad3D.Views;

/// <summary>Vista principal del módulo: barra de herramientas, árbol de piezas y operaciones, visor 3D y propiedades.</summary>
internal sealed class Cad3DView : DockPanel, IMenuSource
{
    private readonly IModuleHost _host;
    private IGeometryKernel _kernel;
    private DocumentEvaluator _evaluator;
    private readonly ViewportHost _viewport = new();
    private readonly Button _planeButton = new() { Margin = new Thickness(0, 0, 6, 6) };
    private bool _pendingFit;
    private readonly PropertyEditor _properties = new();
    private readonly ListBox _parts = new() { MinHeight = 80 };
    private readonly ListBox _features = new();
    private readonly TextBlock _info = new() { Opacity = 0.8, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4) };
    private readonly DispatcherTimer _rebuildTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Dictionary<Part, Mesh?> _meshes = new();
    private readonly Dictionary<Part, IReadOnlyList<uint>?> _colors = new();
    private CadDocument _doc = new();
    private string? _path;
    private int _version;
    private bool _refreshing;

    public Cad3DView(IModuleHost host)
    {
        _host = host;
        _kernel = KernelFactory.CreateBest(msg => host.SetStatus($"Diseño 3D: {msg}"));
        _evaluator = new DocumentEvaluator(_kernel);
        _rebuildTimer.Tick += (_, _) => { _rebuildTimer.Stop(); _ = RebuildAsync(); };
        _properties.Changed += ScheduleRebuild;
        _properties.Renamed += RefreshLists;
        _properties.Refresh += OnFeatureSelected;

        ToolTip.SetTip(_planeButton, "Medida del plano de trabajo (el tablero de fondo) y lado de cada cuadro de la rejilla. Las piezas se miden en mm: un cuadro de 10 mm es 1 cm.");
        _planeButton.Flyout = new Flyout { Content = BuildWorkplaneEditor(), Placement = PlacementMode.BottomEdgeAlignedLeft };
        var toolbar = BuildToolbar();
        SetDock(toolbar, Dock.Top);
        Children.Add(toolbar);

        var left = BuildLeftPanel();
        SetDock(left, Dock.Left);
        Children.Add(left);

        var right = new Border { Width = 280, Child = _properties, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1, 0, 0, 0) };
        SetDock(right, Dock.Right);
        Children.Add(right);

        var status = new Border { Child = _info, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 1, 0, 0) };
        SetDock(status, Dock.Bottom);
        Children.Add(status);

        Children.Add(_viewport);

        _parts.SelectionChanged += (_, _) => { if (!_refreshing) OnPartSelected(); };
        _features.SelectionChanged += (_, _) => { if (!_refreshing) OnFeatureSelected(); };

        _viewport.RendererChanged += name => { _ = RebuildAsync(); };
        LoadDocument(Examples.ElectronicsBox(_kernel is IExactKernel), null);

        // Arrastrar archivos (o carpetas) desde el Explorador de Windows a la ventana los abre.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
        });
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            var paths = e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() ?? [];
            if (paths.Count == 0) return;
            e.Handled = true;
            try { await OpenPathsAsync(paths, newDocument: false); }
            catch (Exception ex) { _host.SetStatus($"Diseño 3D: {ex.Message}"); }
        });
    }

    // ---------- Construcción de la interfaz ----------

    private Control BuildToolbar()
    {
        Button B(string text, Func<Task> action, string? tip = null)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6) };
            if (tip is not null) ToolTip.SetTip(b, tip);
            b.Click += async (_, _) =>
            {
                try { await action(); }
                catch (Exception ex) { _host.SetStatus($"Diseño 3D: {ex.Message}"); }
            };
            return b;
        }
        Button S(string text, Action action, string? tip = null) => B(text, () => { action(); return Task.CompletedTask; }, tip);

        return new WrapPanel
        {
            Margin = new Thickness(8),
            Orientation = Orientation.Horizontal,
            Children =
            {
                B("Caja con tapa…", NewEnclosureAsync, "Encapsulado para electrónica: caja, tapa con reborde, postes y ventilación"),
                B("Caja para placa…", BoxForBoardAsync, "Abre una placa (.placa) del módulo de circuitos y crea una caja a su medida"),
                B("Abrir modelo 3D…", () => OpenEdzAsync(newDocument: false), "Añade modelos 3D: paquetes .edz (EPLAN o Tableros), STEP (.stp, .step), .zip del fabricante, macros de EPLAN (.ema), OBJ, STL, PLY, GLB o USDZ. También puedes arrastrar los archivos a esta ventana."),
                B("Importar escaneo…", ImportScanAsync, "Pieza escaneada con el móvil (LiDAR o fotos): OBJ, STL, PLY, GLB o USDZ"),
                B("Guardar como aparato…", SaveAsDeviceAsync, "Guarda la pieza seleccionada en la librería de Tableros eléctricos para usarla en el panel"),
                new Border { Width = 1, Height = 22, Background = Brushes.Gray, Opacity = 0.4, Margin = new Thickness(4, 0, 10, 6) },
                _planeButton,
                S("Encuadrar", _viewport.FitAll, "Ver el plano de trabajo y las piezas en primer plano"),
                S("Acercar a la pieza", _viewport.FitModel, "Llenar la vista con las piezas (para ver de cerca una pieza pequeña)"),
                S("Iso", () => _viewport.SetView(-55, 30)),
                S("Frente", () => _viewport.SetView(-90, 0)),
                S("Arriba", () => _viewport.SetView(-90, 89)),
                S("Lado", () => _viewport.SetView(0, 0)),
            },
        };
    }

    private Control BuildLeftPanel()
    {
        Button Small(string text, Action action, string tip)
        {
            var b = new Button { Content = text, Padding = new Thickness(8, 2), MinWidth = 30, Margin = new Thickness(0, 0, 4, 4) };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => action();
            return b;
        }

        var addPart = Small("+", AddPart, "Añadir pieza");
        var delPart = Small("−", DeletePart, "Eliminar pieza");

        var addMenu = new WrapPanel
        {
            Children =
            {
                Small("Caja", () => AddFeature(new BoxFeature { Name = "Caja" }), "Añadir caja"),
                Small("Redondeada", () => AddFeature(new RoundedBoxFeature { Name = "Caja redondeada" }), "Caja con esquinas verticales redondeadas"),
                Small("Cilindro", () => AddFeature(new CylinderFeature { Name = "Cilindro" }), "Cilindro o cono"),
                Small("Esfera", () => AddFeature(new SphereFeature { Name = "Esfera" }), "Añadir esfera"),
                Small("Extrusión", () => AddFeature(new ExtrudeFeature { Name = "Extrusión" }), "Perfil 2D libre extruido"),
                Small("Agujero", () => AddFeature(new CylinderFeature { Name = "Agujero", Mode = CombineMode.Hueco, Diameter = 3, Height = 30, Position = new Vec3(0, 0, -5), Segments = 32 }), "Cilindro que resta material"),
                Small("Revolución", () => AddFeature(new RevolveFeature { Name = "Revolución" }), "Perfil girado alrededor de Z (necesita OpenCASCADE)"),
                Small("Redondeo", () => AddFeature(new FilletFeature { Name = "Redondeo" }), "Redondea aristas de lo anterior (necesita OpenCASCADE)"),
                Small("Chaflán", () => AddFeature(new ChamferFeature { Name = "Chaflán" }), "Achaflana aristas de lo anterior (necesita OpenCASCADE)"),
                Small("Vaciado", () => AddFeature(new ShellFeature { Name = "Vaciado" }), "Vacía lo anterior dejando la parte de arriba abierta (necesita OpenCASCADE)"),
                Small("Repetir", () => AddFeature(new PatternFeature { Name = "Repetición" }), "Repite la operación anterior en fila, en rejilla o en círculo"),
                Small("Simetría", () => AddFeature(new MirrorFeature { Name = "Simetría" }), "Añade la imagen en espejo de lo anterior"),
                Small("Texto", () => AddFeature(new TextFeature { Name = "Texto" }), "Letras en relieve o grabadas (modo Hueco)"),
            },
        };

        var featureButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                Small("↑", () => MoveFeature(-1), "Subir en el historial"),
                Small("↓", () => MoveFeature(1), "Bajar en el historial"),
                Small("⧉", DuplicateFeature, "Duplicar"),
                Small("🗑", DeleteFeature, "Eliminar"),
            },
        };

        var stack = new DockPanel { Margin = new Thickness(8, 0, 8, 8) };
        var top = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new DockPanel
                {
                    Children = { Docked(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { addPart, delPart } }, Dock.Right), new TextBlock { Text = "Piezas", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center } },
                },
                _parts,
                new TextBlock { Text = "Operaciones (en orden)", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) },
                addMenu,
                featureButtons,
            },
        };
        SetDock(top, Dock.Top);
        stack.Children.Add(top);
        stack.Children.Add(_features);
        return new Border { Width = 260, Child = stack, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 0, 1, 0) };
    }

    private bool _loadingPlane;
    private readonly ComboBox _planePreset = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly NumericUpDown _planeWidth = new CampoNumerico { Minimum = 10, Maximum = 10000, Increment = 10, FormatString = "0.#", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly NumericUpDown _planeDepth = new CampoNumerico { Minimum = 10, Maximum = 10000, Increment = 10, FormatString = "0.#", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _planeStep = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _planeGrow = new() { Content = "Agrandar el plano si la pieza no cabe" };

    /// <summary>Medida del plano de trabajo y paso de la rejilla (se guardan en el archivo .cad3d).</summary>
    private Control BuildWorkplaneEditor()
    {
        const string Custom = "A medida";
        _planePreset.ItemsSource = Workplane.Presets.Select(p => p.Name).Append(Custom).ToList();
        _planeStep.ItemsSource = Workplane.GridSteps.Select(s => s >= 10 && s % 10 == 0 ? $"{Workplane.Format(s)} ({s:0} mm)" : Workplane.Format(s)).ToList();

        void Apply(bool fit)
        {
            if (_loadingPlane) return;
            var wp = _doc.Workplane;
            wp.Width = (double)(_planeWidth.Value ?? 220);
            wp.Depth = (double)(_planeDepth.Value ?? 220);
            if (_planeStep.SelectedIndex >= 0) wp.GridStep = Workplane.GridSteps[_planeStep.SelectedIndex];
            wp.AutoGrow = _planeGrow.IsChecked == true;
            var preset = Workplane.Presets.FirstOrDefault(p => Math.Abs(p.Width - wp.Width) < 1e-6 && Math.Abs(p.Depth - wp.Depth) < 1e-6);
            wp.Preset = preset.Name ?? "";
            _loadingPlane = true;
            _planePreset.SelectedIndex = preset.Name is null ? Workplane.Presets.Count : Workplane.Presets.ToList().IndexOf(preset);
            _loadingPlane = false;
            UpdateWorkplane();
            if (fit) _viewport.FitAll();
        }
        _planePreset.SelectionChanged += (_, _) =>
        {
            if (_loadingPlane || _planePreset.SelectedIndex < 0 || _planePreset.SelectedIndex >= Workplane.Presets.Count) return;
            var p = Workplane.Presets[_planePreset.SelectedIndex];
            _loadingPlane = true;
            _planeWidth.Value = (decimal)p.Width;
            _planeDepth.Value = (decimal)p.Depth;
            _loadingPlane = false;
            Apply(fit: true);
        };
        _planeWidth.ValueChanged += (_, _) => Apply(fit: true);
        _planeDepth.ValueChanged += (_, _) => Apply(fit: true);
        _planeStep.SelectionChanged += (_, _) => Apply(fit: false);
        _planeGrow.IsCheckedChanged += (_, _) => Apply(fit: true);

        TextBlock L(string t) => new() { Text = t, FontSize = 12, Opacity = 0.8, Margin = new Thickness(0, 6, 0, 0) };
        return new StackPanel
        {
            Width = 300,
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = "Plano de trabajo y escala", FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    Text = "Es el tablero de fondo, centrado en el origen. Las piezas se miden siempre en milímetros (10 mm = 1 cm); el plano solo sirve de referencia y no se exporta.",
                    TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
                },
                L("Medida"),
                _planePreset,
                L("Ancho X (mm)"),
                _planeWidth,
                L("Fondo Y (mm)"),
                _planeDepth,
                L("Cada cuadro de la rejilla mide"),
                _planeStep,
                new TextBlock
                {
                    Text = "También es el paso de las flechas de posición de las operaciones.",
                    TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
                },
                _planeGrow,
            },
        };
    }

    /// <summary>Pone en el editor del plano los valores del documento abierto.</summary>
    private void LoadWorkplaneEditor()
    {
        var wp = _doc.Workplane;
        _loadingPlane = true;
        _planeWidth.Value = (decimal)wp.Width;
        _planeDepth.Value = (decimal)wp.Depth;
        var i = Workplane.Presets.ToList().FindIndex(p => Math.Abs(p.Width - wp.Width) < 1e-6 && Math.Abs(p.Depth - wp.Depth) < 1e-6);
        _planePreset.SelectedIndex = i >= 0 ? i : Workplane.Presets.Count;
        var si = Workplane.GridSteps.ToList().FindIndex(s => Math.Abs(s - wp.GridStep) < 1e-9);
        _planeStep.SelectedIndex = si >= 0 ? si : Workplane.GridSteps.ToList().IndexOf(10);
        _planeGrow.IsChecked = wp.AutoGrow;
        _loadingPlane = false;
    }

    private static Control Docked(Control c, Dock dock) { SetDock(c, dock); return c; }

    /// <summary>Órdenes de la barra de menús de arriba.</summary>
    public IEnumerable<MenuCommand> GetMenuCommands()
    {
        Action Safe(Func<Task> action) => async () =>
        {
            try { await action(); }
            catch (Exception ex) { _host.SetStatus($"Diseño 3D: {ex.Message}"); }
        };

        yield return new MenuCommand("Nuevo", () => LoadDocument(new CadDocument { Parts = { new Part { Name = "Pieza 1" } } }, null)) { Quick = QuickAction.New };
        yield return new MenuCommand("Abrir…", Safe(OpenAsync)) { Quick = QuickAction.Open };
        yield return new MenuCommand("Guardar…", Safe(SaveAsync)) { Quick = QuickAction.Save };
        yield return new MenuCommand("Importar modelos 3D (EDZ, STEP, ZIP, OBJ…)…", Safe(() => OpenEdzAsync(newDocument: false)))
        {
            ToolTip = "Añade al diseño el modelo 3D de uno o varios archivos: .edz (EPLAN Data Portal o librería de Tableros), .stp/.step, .zip del fabricante, .ema, OBJ, STL, PLY, GLB o USDZ. También se pueden arrastrar a la ventana.",
        };
        yield return MenuCommand.Submenu("Ejemplos", Examples.All.Select(ex => new MenuCommand(ex.Name, () =>
        {
            LoadDocument(ex.Create(_kernel is IExactKernel), null);
            _host.SetStatus($"Ejemplo: {ex.Name}. {ex.Description}");
        }) { ToolTip = ex.Description })) with { SeparatorBefore = true };
        yield return new MenuCommand("Exportar STL…", Safe(ExportStlAsync)) { SeparatorBefore = true, ToolTip = "Todas las piezas visibles en un único STL" };
        yield return new MenuCommand("Exportar 3MF…", Safe(Export3mfAsync)) { ToolTip = "Una pieza por objeto, con nombre y color" };
        yield return new MenuCommand("Exportar STEP…", Safe(ExportStepAsync)) { ToolTip = "Geometría exacta para otros programas CAD (necesita OpenCASCADE)" };
        yield return new MenuCommand("Importar STEP…", Safe(ImportStepAsync)) { ToolTip = "Añade un modelo STEP a la pieza seleccionada (p. ej. modelos 3D de KiCad)" };
        yield return new MenuCommand("Importar escaneo 3D…", Safe(ImportScanAsync)) { ToolTip = "Pieza escaneada con el móvil (LiDAR o fotos): OBJ, STL, PLY, GLB o USDZ, en metros o en mm" };
        yield return new MenuCommand("Guardar como aparato de tablero…", Safe(SaveAsDeviceAsync)) { ToolTip = "Guarda la pieza seleccionada en la librería de Tableros eléctricos" };
        yield return new MenuCommand("Cortar", CutSelection) { Quick = QuickAction.Cut, Menu = MenuNames.Edit, IsEnabled = () => CanCopy };
        yield return new MenuCommand("Copiar", CopySelection) { Quick = QuickAction.Copy, Menu = MenuNames.Edit, IsEnabled = () => CanCopy };
        yield return new MenuCommand("Pegar", Paste) { Quick = QuickAction.Paste, Menu = MenuNames.Edit, IsEnabled = () => _clip is not null };
        yield return new MenuCommand("Encuadrar", _viewport.FitAll) { Menu = MenuNames.View };
        yield return new MenuCommand("Acercar a la pieza", _viewport.FitModel) { Menu = MenuNames.View };
        yield return new MenuCommand("Plano de trabajo y escala…", () => _planeButton.Flyout?.ShowAt(_planeButton)) { Menu = MenuNames.View };
        yield return new MenuCommand("Vista isométrica", () => _viewport.SetView(-55, 30)) { Menu = MenuNames.View, SeparatorBefore = true };
        yield return new MenuCommand("Vista de frente", () => _viewport.SetView(-90, 0)) { Menu = MenuNames.View };
        yield return new MenuCommand("Vista desde arriba", () => _viewport.SetView(-90, 89)) { Menu = MenuNames.View };
        yield return new MenuCommand("Vista lateral", () => _viewport.SetView(0, 0)) { Menu = MenuNames.View };
    }

    // ---------- Documento ----------

    private void LoadDocument(CadDocument doc, string? path)
    {
        _doc = doc;
        _path = path;
        _meshes.Clear();
        LoadWorkplaneEditor();
        RefreshLists();
        if (_doc.Parts.Count > 0) _parts.SelectedIndex = 0;
        OnPartSelected();
        _ = RebuildAsync(fit: true);
    }

    private Part? CurrentPart => _parts.SelectedIndex >= 0 && _parts.SelectedIndex < _doc.Parts.Count ? _doc.Parts[_parts.SelectedIndex] : null;

    private Feature? CurrentFeature =>
        CurrentPart is { } p && _features.SelectedIndex >= 0 && _features.SelectedIndex < p.Features.Count ? p.Features[_features.SelectedIndex] : null;

    private void RefreshLists()
    {
        _refreshing = true;
        int partIdx = _parts.SelectedIndex, featIdx = _features.SelectedIndex;
        _parts.ItemsSource = _doc.Parts.Select(p => (p.Visible ? "● " : "○ ") + p.Name).ToList();
        _parts.SelectedIndex = Math.Min(Math.Max(partIdx, _doc.Parts.Count > 0 ? 0 : -1), _doc.Parts.Count - 1);
        var part = CurrentPart;
        _features.ItemsSource = part?.Features.Select(Describe).ToList() ?? new List<string>();
        _features.SelectedIndex = part is null ? -1 : Math.Min(featIdx, part.Features.Count - 1);
        _refreshing = false;
    }

    private static string Describe(Feature f)
    {
        string mode = f is ModifierFeature ? "◇" : f is PatternFeature ? "⁂" : f.Mode switch { CombineMode.Hueco => "−", CombineMode.Interseccion => "∩", _ => "+" };
        string name = string.IsNullOrWhiteSpace(f.Name) ? f.KindName : f.Name;
        return f.Enabled ? $"{mode} {name}" : $"{mode} {name} (desactivada)";
    }

    private void OnPartSelected()
    {
        _refreshing = true;
        _features.ItemsSource = CurrentPart?.Features.Select(Describe).ToList() ?? new List<string>();
        _features.SelectedIndex = -1;
        _refreshing = false;
        if (CurrentPart is { } p) _properties.ShowPart(p); else _properties.ShowNothing();
        UpdateViewport();
    }

    private void OnFeatureSelected()
    {
        if (CurrentFeature is { } f) _properties.ShowFeature(f);
        else if (CurrentPart is { } p) _properties.ShowPart(p);
        UpdateViewport();
    }

    private void AddPart()
    {
        _doc.Parts.Add(new Part { Name = $"Pieza {_doc.Parts.Count + 1}", Color = Palette[_doc.Parts.Count % Palette.Length] });
        RefreshLists();
        _parts.SelectedIndex = _doc.Parts.Count - 1;
        ScheduleRebuild();
    }

    private static readonly string[] Palette = { "#4A90D9", "#E8A33D", "#5BBF6A", "#C9534F", "#9B6FD0", "#3FB6B2" };

    private void DeletePart()
    {
        if (CurrentPart is not { } p) return;
        _doc.Parts.Remove(p);
        _meshes.Remove(p);
        RefreshLists();
        OnPartSelected();
        ScheduleRebuild();
    }

    private void AddFeature(Feature f)
    {
        if (CurrentPart is not { } p)
        {
            p = new Part { Name = "Pieza 1" };
            _doc.Parts.Add(p);
            RefreshLists();
            _parts.SelectedIndex = 0;
        }
        p.Features.Add(f);
        RefreshLists();
        _features.SelectedIndex = p.Features.Count - 1;
        ScheduleRebuild();
    }

    private void MoveFeature(int delta)
    {
        if (CurrentPart is not { } p || CurrentFeature is not { } f) return;
        int i = p.Features.IndexOf(f), j = i + delta;
        if (j < 0 || j >= p.Features.Count) return;
        (p.Features[i], p.Features[j]) = (p.Features[j], p.Features[i]);
        RefreshLists();
        _features.SelectedIndex = j;
        ScheduleRebuild();
    }

    private void DuplicateFeature()
    {
        if (CurrentPart is not { } p || CurrentFeature is not { } f) return;
        var copy = f is ExtrudeFeature ex ? ex.Clone() : f.Clone();
        copy.Name = f.Name + " (copia)";
        copy.Position += new Vec3(5, 5, 0);
        p.Features.Insert(p.Features.IndexOf(f) + 1, copy);
        RefreshLists();
        _features.SelectedIndex = p.Features.IndexOf(copy);
        ScheduleRebuild();
    }

    // ---------- Copiar y pegar: la operación seleccionada (caja, cilindro…) o, si no hay, la pieza entera ----------
    private static object? _clip;

    private bool CanCopy => CurrentFeature is not null || CurrentPart is not null;

    private void CopySelection()
    {
        if (CurrentFeature is { } f) _clip = f is ExtrudeFeature ex ? ex.Clone() : f.Clone();
        else if (CurrentPart is { } p) _clip = p.DeepClone();
        else return;
        _host.SetStatus(_clip is Part ? "Pieza copiada. Pegar (Ctrl+V) añade otra igual." : "Operación copiada. Pegar (Ctrl+V) la añade a la pieza seleccionada, un poco desplazada.");
    }

    private void Paste()
    {
        switch (_clip)
        {
            case Feature f:
                var copy = f is ExtrudeFeature ex ? ex.Clone() : f.Clone();
                copy.Position += new Vec3(5, 5, 0);
                _clip = f is ExtrudeFeature ex2 ? ex2.Clone() : f.Clone();
                ((Feature)_clip).Position = copy.Position; // el siguiente pegado sale 5 mm más allá
                AddFeature(copy);
                break;
            case Part p:
                var part = p.DeepClone();
                part.Name = p.Name + " (copia)";
                _doc.Parts.Add(part);
                RefreshLists();
                _parts.SelectedIndex = _doc.Parts.Count - 1;
                OnPartSelected();
                ScheduleRebuild();
                break;
        }
    }

    private void CutSelection()
    {
        if (!CanCopy) return;
        bool feature = CurrentFeature is not null;
        CopySelection();
        if (feature) DeleteFeature(); else DeletePart();
    }

    private void DeleteFeature()
    {
        if (CurrentPart is not { } p || CurrentFeature is not { } f) return;
        p.Features.Remove(f);
        RefreshLists();
        OnFeatureSelected();
        ScheduleRebuild();
    }

    // ---------- Reconstrucción y visor ----------

    private void ScheduleRebuild()
    {
        _rebuildTimer.Stop();
        _rebuildTimer.Start();
    }

    /// <summary>Tiempo máximo para calcular una pieza con OpenCASCADE antes de pasar al motor de mallas.</summary>
    private static readonly TimeSpan ExactKernelTimeout = TimeSpan.FromSeconds(25);

    private async Task RebuildAsync(bool fit = false)
    {
        int version = ++_version;
        // Si otro cálculo reemplaza a este, el encuadre pendiente se hace en el siguiente.
        _pendingFit |= fit;
        _info.Text = "Calculando…";
        try
        {
            await RebuildCoreAsync(version);
        }
        catch (Exception ex)
        {
            // Nunca dejar la vista en «Calculando…»: se dice qué ha fallado.
            if (version == _version) _info.Text = $"No se pudo calcular el modelo: {ex.Message}";
        }
    }

    private async Task RebuildCoreAsync(int version)
    {
        var errors = new List<string>();
        var results = new Dictionary<Part, Mesh?>();
        var colors = new Dictionary<Part, IReadOnlyList<uint>?>();
        foreach (var part in _doc.Parts.ToList())
        {
            var r = await EvaluateWithFallbackAsync(part);
            if (version != _version) return; // hubo otro cambio mientras calculaba
            results[part] = r.Mesh;
            colors[part] = r.TriangleColors;
            errors.AddRange(r.Errors.Select(e => $"{part.Name}: {e}"));
        }
        _meshes.Clear();
        foreach (var (k, v) in results) _meshes[k] = v;
        _colors.Clear();
        foreach (var (k, v) in colors) _colors[k] = v;
        UpdateViewport();
        if (_pendingFit) { _viewport.FitAll(); _pendingFit = false; }

        var visible = _doc.Parts.Where(p => p.Visible && _meshes.GetValueOrDefault(p) is not null).ToList();
        int tris = visible.Sum(p => _meshes[p]!.TriangleCount);
        double vol = visible.Sum(p => _meshes[p]!.Volume()) / 1000.0;
        bool watertight = visible.All(p => _meshes[p]!.CountOpenEdges() == 0);
        var scanReports = CurrentPart?.Features.OfType<ScanFeature>().Select(f => f.CachedReport()).OfType<string>().ToList() ?? new List<string>();
        _info.Text = (scanReports.Count > 0 ? "Escaneo: " + string.Join(" | ", scanReports) + "\n" : "") + $"Motor: {_kernel.Name} · Visor: {_viewport.RendererName} · {visible.Count} pieza(s) · {tris:N0} triángulos · volumen {vol:0.##} cm³ · " +
                     (watertight ? "malla cerrada, lista para imprimir" : "atención: la malla tiene aberturas") +
                     (errors.Count > 0 ? " · Errores: " + string.Join(" | ", errors) : "");
    }

    /// <summary>
    /// Calcula una pieza. Si OpenCASCADE se queda colgado o falla (en algunos equipos le falta alguna DLL del sistema),
    /// se cambia al motor de mallas, que no necesita nada externo, y se vuelve a calcular.
    /// </summary>
    private async Task<PartResult> EvaluateWithFallbackAsync(Part part)
    {
        if (_kernel is not IExactKernel) return await _evaluator.EvaluateAsync(part.DeepClone());
        string why;
        try
        {
            var task = _evaluator.EvaluateAsync(part.DeepClone());
            if (await Task.WhenAny(task, Task.Delay(ExactKernelTimeout)) == task) return await task;
            why = "no respondió";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or System.Runtime.InteropServices.SEHException or AccessViolationException)
        {
            why = ex.Message;
        }
        _kernel = new Simulador.Cad3D.Geometry.Csg.MeshKernel();
        _evaluator = new DocumentEvaluator(_kernel);
        _host.SetStatus($"Diseño 3D: OpenCASCADE {why}; se usa el motor de mallas (los STEP no se pueden abrir así).");
        return await _evaluator.EvaluateAsync(part.DeepClone());
    }

    private void UpdateViewport()
    {
        var items = new List<RenderItem>();
        foreach (var part in _doc.Parts)
        {
            if (!part.Visible || _meshes.GetValueOrDefault(part) is not { } mesh) continue;
            var color = Color.TryParse(part.Color, out var c) ? c : Colors.SteelBlue;
            items.Add(new RenderItem(mesh, color, TriangleColors: part.ShowScanColors ? _colors.GetValueOrDefault(part) : null));
        }
        // La operación seleccionada se resalta en transparente (así se ven también los huecos).
        if (CurrentFeature is PatternFeature pattern && CurrentPart is { } part0)
        {
            // Muestra dónde caen las copias.
            try
            {
                var before = part0.Features.TakeWhile(x => x != pattern)
                    .Where(x => x.Enabled && x is not ModifierFeature and not PatternFeature).ToList();
                foreach (var g in before.Skip(Math.Max(0, before.Count - pattern.Operations)))
                {
                    var local = g.Build(_kernel);
                    var col = g.Mode == CombineMode.Hueco ? Color.FromArgb(90, 255, 80, 60) : Color.FromArgb(90, 255, 200, 0);
                    foreach (var t in pattern.CopyTransforms().Take(500))
                        items.Add(new RenderItem(_kernel.ToMesh(_kernel.Transform(local, t)), col, Overlay: true));
                }
            }
            catch { /* medidas no válidas mientras se escribe */ }
        }
        else if (CurrentFeature is { } f and not ModifierFeature and not PatternFeature and not ScanFeature)
        {
            try
            {
                var m = _kernel.ToMesh(f.Build(_kernel));
                var col = f.Mode == CombineMode.Hueco ? Color.FromArgb(90, 255, 80, 60) : Color.FromArgb(90, 255, 200, 0);
                items.Add(new RenderItem(m, col, Overlay: true));
            }
            catch { /* medidas no válidas mientras se escribe */ }
        }
        _viewport.SetItems(items);
        UpdateWorkplane(items);
    }

    /// <summary>Plano de fondo con la medida del documento (agrandado si la pieza no cabe) y su escala.</summary>
    private void UpdateWorkplane(IReadOnlyList<RenderItem>? items = null)
    {
        var meshes = (items ?? Array.Empty<RenderItem>()).Where(i => !i.Overlay && i.Mesh.Vertices.Count > 0).Select(i => i.Mesh.Bounds()).ToList();
        if (items is null)
            meshes = _doc.Parts.Where(p => p.Visible).Select(p => _meshes.GetValueOrDefault(p)).OfType<Mesh>()
                .Where(m => m.Vertices.Count > 0).Select(m => m.Bounds()).ToList();
        var min = meshes.Count > 0 ? meshes.Select(b => b.Min).Aggregate(Vec3.Min) : Vec3.Zero;
        var max = meshes.Count > 0 ? meshes.Select(b => b.Max).Aggregate(Vec3.Max) : Vec3.Zero;
        var wp = _doc.Workplane;
        var (w, d) = wp.Effective(min, max, meshes.Count > 0);
        _viewport.SetWorkplane(w, d, wp.GridStep);
        _properties.PositionStep = wp.GridStep;
        bool grown = w > wp.Width + 1e-6 || d > wp.Depth + 1e-6;
        _planeButton.Content = $"📐 Plano {Workplane.Format(w)} × {Workplane.Format(d)} · cuadro {Workplane.Format(wp.GridStep)}" + (grown ? " (agrandado)" : "");
    }

    // ---------- Archivos ----------

    private IStorageProvider? Storage => TopLevel.GetTopLevel(this)?.StorageProvider;

    /// <summary>Todo lo que se puede abrir en Diseño 3D.</summary>
    private static readonly string[] StepExtensions = [".stp", ".step"];
    private static IEnumerable<string> ModelExtensions =>
        new[] { EdzReader.Extension, ".zip", EplanMacro3D.Extension }.Concat(StepExtensions).Concat(ScanReader.Extensions);

    /// <summary>Formatos nativos de otros programas, que no se pueden leer sin ellos.</summary>
    private static readonly Dictionary<string, string> ClosedFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        [".sldprt"] = "SolidWorks", [".sldasm"] = "SolidWorks", [".slddrw"] = "SolidWorks",
        [".ipt"] = "Inventor", [".iam"] = "Inventor", [".catpart"] = "CATIA", [".catproduct"] = "CATIA",
        [".prt"] = "Creo o NX", [".asm"] = "Creo", [".par"] = "Solid Edge", [".psm"] = "Solid Edge",
        [".x_t"] = "Parasolid", [".x_b"] = "Parasolid", [".sat"] = "ACIS", [".dwg"] = "AutoCAD", [".dxf"] = "AutoCAD (2D)",
        [".3dm"] = "Rhino", [".skp"] = "SketchUp", [".f3d"] = "Fusion 360", [".fcstd"] = "FreeCAD",
        [".igs"] = "IGES", [".iges"] = "IGES", [".fbx"] = "FBX", [".dae"] = "Collada", [".3ds"] = "3ds Max",
        [".ems"] = "EPLAN (símbolo del esquema)",
    };

    private static List<FilePickerFileType> ModelFileTypes() =>
    [
        new FilePickerFileType("Modelos 3D (EDZ, STEP, ZIP, EMA, OBJ, STL, PLY, GLB, USDZ)") { Patterns = ModelExtensions.Select(e => "*" + e).ToList() },
        new FilePickerFileType("Paquete EDZ (EPLAN)") { Patterns = ["*" + EdzReader.Extension] },
        new FilePickerFileType("STEP del fabricante (.stp, .step, .zip)") { Patterns = ["*.stp", "*.step", "*.zip"] },
        new FilePickerFileType("Malla (OBJ, STL, PLY, GLB, USDZ)") { Patterns = ScanReader.Extensions.Select(e => "*" + e).ToList() },
        FilePickerFileTypes.All,
    ];

    private async Task OpenAsync()
    {
        if (Storage is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir diseño 3D o modelo 3D",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Diseño 3D y modelos 3D") { Patterns = ModelExtensions.Prepend(CadDocument.FileExtension).Select(e => "*" + e).ToList() },
                new FilePickerFileType("Diseño 3D") { Patterns = ["*" + CadDocument.FileExtension] },
                .. ModelFileTypes(),
            ],
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await OpenPathsAsync(paths, newDocument: true);
    }

    /// <summary>
    /// Abre lo elegido o lo arrastrado a la ventana: un diseño (.cad3d) se abre tal cual; los modelos 3D se añaden
    /// como piezas (en un diseño nuevo si <paramref name="newDocument"/>).
    /// </summary>
    public async Task OpenPathsAsync(IReadOnlyList<string> paths, bool newDocument)
    {
        var doc = paths.FirstOrDefault(p => p.EndsWith(CadDocument.FileExtension, StringComparison.OrdinalIgnoreCase));
        if (doc is not null)
        {
            LoadDocument(CadDocument.Load(doc), doc);
            _host.SetStatus($"Abierto {Path.GetFileName(doc)}");
            paths = paths.Where(p => p != doc).ToList();
            newDocument = false;
            if (paths.Count == 0) return;
        }
        await ImportEdzAsync(paths, newDocument);
    }

    private async Task SaveAsync()
    {
        if (Storage is not { } sp) return;
        var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar diseño 3D",
            SuggestedFileName = Path.GetFileName(_path) ?? _doc.Name + CadDocument.FileExtension,
            DefaultExtension = CadDocument.FileExtension,
            FileTypeChoices = [new FilePickerFileType("Diseño 3D") { Patterns = ["*" + CadDocument.FileExtension] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        _doc.Save(path);
        _path = path;
        _host.SetStatus($"Guardado {Path.GetFileName(path)}");
    }

    private async Task NewEnclosureAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var p = await new EnclosureDialog().ShowDialog<EnclosureParameters?>(owner);
        if (p is null) return;
        LoadDocument(EnclosureTemplate.Create(p), null);
    }

    private async Task BoxForBoardAsync()
    {
        if (Storage is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir placa para crear su caja",
            FileTypeFilter = [new FilePickerFileType("Placa") { Patterns = ["*" + Simulador.Circuitos.Pcb.PcbDocument.FileExtension] }],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        var (doc, missing) = BoardEnclosure.FromPlacaFile(path, _host.GetDataDirectory("circuitos"));
        LoadDocument(doc, null);
        _host.SetStatus(missing.Count == 0
            ? $"Caja creada para {Path.GetFileName(path)}. Revisa los huecos de los conectores antes de imprimir."
            : $"Caja creada, pero faltan huellas en las librerías ({string.Join(", ", missing)}): sus taladros no se han tenido en cuenta.");
    }

    private List<Part> ExportableParts()
    {
        var parts = _doc.Parts.Where(p => p.Visible && _meshes.GetValueOrDefault(p) is not null).ToList();
        if (parts.Count == 0) throw new InvalidOperationException("No hay piezas visibles con geometría para exportar.");
        return parts;
    }

    private async Task ExportStlAsync()
    {
        var parts = ExportableParts();
        if (Storage is not { } sp) return;
        var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar STL",
            SuggestedFileName = _doc.Name + ".stl",
            DefaultExtension = ".stl",
            FileTypeChoices = [new FilePickerFileType("STL") { Patterns = ["*.stl"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        StlWriter.Save(path, parts.Select(p => _meshes[p]!));
        _host.SetStatus($"Exportado {Path.GetFileName(path)}");
    }

    private async Task ExportStepAsync()
    {
        if (_kernel is not IExactKernel exact) throw new InvalidOperationException("Exportar STEP necesita el motor OpenCASCADE.");
        var parts = ExportableParts();
        if (Storage is not { } sp) return;
        var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar STEP",
            SuggestedFileName = _doc.Name + ".step",
            DefaultExtension = ".step",
            FileTypeChoices = [new FilePickerFileType("STEP") { Patterns = ["*.step", "*.stp"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        var solids = new List<(string, ISolid)>();
        foreach (var p in parts)
            if (_evaluator.BuildSolid(p.DeepClone()) is { } s) solids.Add((p.Name, s));
        exact.ExportStep(path, solids);
        _host.SetStatus($"Exportado {Path.GetFileName(path)}");
    }

    private async Task ImportStepAsync()
    {
        if (_kernel is not IExactKernel) throw new InvalidOperationException("Importar STEP necesita el motor OpenCASCADE.");
        if (Storage is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar modelo STEP",
            FileTypeFilter = [new FilePickerFileType("STEP") { Patterns = ["*.step", "*.stp"] }],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        AddFeature(new StepImportFeature { Name = Path.GetFileNameWithoutExtension(path), FilePath = path });
    }

    private async Task OpenEdzAsync(bool newDocument)
    {
        if (Storage is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar modelos 3D",
            AllowMultiple = true,
            FileTypeFilter = ModelFileTypes(),
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await ImportEdzAsync(paths, newDocument);
    }

    /// <summary>
    /// Pone el modelo 3D de cada paquete .edz como una pieza (en fila a lo largo de X): las mallas como «Pieza
    /// escaneada» (se pueden escalar, recortar, combinar y exportar a STL/3MF) y los STEP con OpenCASCADE.
    /// </summary>
    private async Task ImportEdzAsync(IReadOnlyList<string> paths, bool newDocument)
    {
        if (newDocument)
        {
            LoadDocument(new CadDocument { Name = paths.Count == 1 ? Path.GetFileNameWithoutExtension(paths[0]) : "Paquetes EDZ" }, null);
        }
        var added = new List<string>();
        var problems = new List<string>();
        double x = _doc.Parts.Count == 0 ? 0 : double.NaN;
        if (double.IsNaN(x))
        {
            // Se colocan a la derecha de lo que ya haya.
            x = 0;
            foreach (var m in _meshes.Values)
                if (m is { Vertices.Count: > 0 }) x = Math.Max(x, m.Bounds().Max.X + 20);
        }
        int first = _doc.Parts.Count;
        var expanded = new List<string>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                // Una carpeta arrastrada: todos los modelos que haya dentro.
                expanded.AddRange(Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                    .Where(f => ModelExtensions.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase))).Take(60));
                continue;
            }
            if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { expanded.Add(path); continue; }
            try
            {
                var inside = await Task.Run(() => ExtractZip(path));
                if (inside.Count == 0) problems.Add($"{Path.GetFileName(path)}: el .zip no trae ningún modelo 3D (STEP, EDZ, OBJ, STL…).");
                expanded.AddRange(inside);
            }
            catch (Exception ex) { problems.Add($"{Path.GetFileName(path)}: {ex.Message}"); }
        }
        foreach (var path in expanded)
        {
            var name = Path.GetFileName(path);
            _host.SetStatus($"Abriendo {name}…");
            var ext = Path.GetExtension(path);
            if (ClosedFormats.TryGetValue(ext, out var program))
            {
                problems.Add($"{name}: es un archivo de {program} (formato cerrado) y no se puede abrir aquí. Expórtalo desde ese programa en STEP (.stp) o pide al fabricante el modelo en STEP.");
                continue;
            }
            if (StepExtensions.Any(e => e.Equals(ext, StringComparison.OrdinalIgnoreCase)))
            {
                if (_kernel is not IExactKernel)
                {
                    problems.Add($"{name}: abrir STEP necesita el motor OpenCASCADE, que no está disponible en este equipo.");
                    continue;
                }
                var stepName = Path.GetFileNameWithoutExtension(path);
                _doc.Parts.Add(new Part
                {
                    Name = stepName,
                    Color = "#B9C0C7",
                    Features = { new StepImportFeature { Name = stepName, FilePath = path, Position = new Vec3(x, 0, 0) } },
                });
                x += 200;
                added.Add(stepName);
                continue;
            }
            if (!EdzReader.IsEdz(path))
            {
                if (!ScanReader.Extensions.Concat([EplanMacro3D.Extension]).Any(e => e.Equals(ext, StringComparison.OrdinalIgnoreCase)))
                {
                    problems.Add($"{name}: no es un formato 3D que se pueda abrir (usa EDZ, STEP, ZIP, EMA, OBJ, STL, PLY, GLB o USDZ).");
                    continue;
                }
                var macro = EplanMacro3D.IsMacro(path);
                var loose = new ScanFeature
                {
                    Name = Path.GetFileNameWithoutExtension(path),
                    FilePath = path,
                    Units = macro ? ScanUnits.Milimetros : ScanUnits.Automatico,
                    Holes = ScanHoles.Ninguno,
                    RemovePiecesPercent = 0,
                    MaxTriangles = 200_000,
                };
                ScanMesh looseMesh;
                try { looseMesh = await Task.Run(loose.Process); }
                catch (Exception ex) { problems.Add($"{name}: {ex.Message}"); continue; }
                loose.Position = new Vec3(x + looseMesh.Size.X / 2, 0, 0);
                x += looseMesh.Size.X + 20;
                _doc.Parts.Add(new Part
                {
                    Name = loose.Name,
                    Color = looseMesh.AverageColor() is { } lc ? $"#{lc & 0xFFFFFF:X6}" : "#B9C0C7",
                    Features = { loose },
                });
                added.Add(loose.Name);
                continue;
            }
            EdzReader.Contents c;
            try { c = await Task.Run(() => EdzReader.Inspect(path)); }
            catch (Exception ex) { problems.Add($"{name}: {ex.Message}"); continue; }
            var title = c.Title(name);
            var models = c.Meshes.Count > 0 ? c.Meshes : c.Steps.Count == 0 ? c.Macros3D : [];
            if (models.Count > MaxModelsPerPackage)
                problems.Add($"{name} trae {models.Count} modelos 3D: se abren los {MaxModelsPerPackage} primeros. Para usarlos todos, impórtalo en Tableros eléctricos (librería con buscador).");
            if (models.Count > 0)
            {
                foreach (var entry in models.Take(MaxModelsPerPackage))
                {
                    var feature = new ScanFeature
                    {
                        Name = models.Count == 1 ? title : $"{title} · {Path.GetFileNameWithoutExtension(entry)}",
                        FilePath = path,
                        PackageEntry = entry,
                        Units = ScanUnits.Milimetros,
                        // Son modelos de fabricante, no escaneos: no se quitan piezas sueltas (tornillos, bornes) ni se tapan agujeros.
                        Holes = ScanHoles.Ninguno,
                        RemovePiecesPercent = 0,
                        MaxTriangles = 200_000,
                    };
                    ScanMesh mesh;
                    try { mesh = await Task.Run(feature.Process); }
                    catch (Exception ex) { problems.Add($"{name}: {ex.Message}"); continue; }
                    var size = mesh.Size;
                    feature.Position = new Vec3(x + size.X / 2, 0, 0);
                    x += size.X + 20;
                    _doc.Parts.Add(new Part
                    {
                        Name = feature.Name,
                        Color = mesh.AverageColor() is { } col ? $"#{col & 0xFFFFFF:X6}" : "#B9C0C7",
                        Features = { feature },
                    });
                    added.Add(feature.Name);
                }
            }
            else if (c.Steps.Count > 0)
            {
                if (_kernel is not IExactKernel)
                {
                    problems.Add($"{name}: trae el modelo en STEP y abrirlo necesita el motor OpenCASCADE.");
                    continue;
                }
                foreach (var entry in c.Steps)
                {
                    string step;
                    try { step = await Task.Run(() => EdzReader.Extract(path, entry, EdzReader.ExtractFolder(path))); }
                    catch (Exception ex) { problems.Add($"{name}: {ex.Message}"); continue; }
                    var featName = c.Steps.Count == 1 ? title : $"{title} · {Path.GetFileName(entry)}";
                    _doc.Parts.Add(new Part
                    {
                        Name = featName,
                        Color = "#B9C0C7",
                        Features = { new StepImportFeature { Name = featName, FilePath = step, Position = new Vec3(x, 0, 0) } },
                    });
                    x += 200;
                    added.Add(featName);
                }
            }
            else problems.Add(EdzReader.NoMeshMessage(c, name));
        }

        RefreshLists();
        if (_doc.Parts.Count > first)
        {
            _parts.SelectedIndex = first;
            _features.SelectedIndex = 0;
            OnFeatureSelected();
        }
        await RebuildAsync(fit: true);
        var msg = added.Count switch
        {
            0 => "No se abrió ningún modelo 3D.",
            1 => $"Abierto {added[0]}.",
            _ => $"Abiertos {added.Count} modelos: {string.Join(", ", added.Take(4))}{(added.Count > 4 ? "…" : "")}.",
        };
        if (problems.Count > 0) msg += " " + string.Join(" ", problems);
        _host.SetStatus(msg);
    }

    /// <summary>Más modelos de un mismo paquete llenan la vista y tardan mucho: se abren los primeros.</summary>
    private const int MaxModelsPerPackage = 24;

    /// <summary>
    /// Saca de un .zip (como los que dan las webs de los fabricantes) los modelos 3D que trae, también los de los .zip
    /// que haya dentro, a %AppData%\SimuladorMultiple\ZipAbiertos\&lt;nombre&gt;.
    /// </summary>
    private static List<string> ExtractZip(string zipPath, int depth = 0)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SimuladorMultiple", "ZipAbiertos",
            new string(Path.GetFileNameWithoutExtension(zipPath).Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray()));
        var found = new List<string>();
        using var zip = System.IO.Compression.ZipFile.OpenRead(zipPath);
        foreach (var e in zip.Entries)
        {
            if (string.IsNullOrEmpty(e.Name) || e.Length > 512L * 1024 * 1024) continue;
            var isZip = e.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            if (!isZip && !ModelExtensions.Any(x => e.Name.EndsWith(x, StringComparison.OrdinalIgnoreCase))
                && !ClosedFormats.ContainsKey(Path.GetExtension(e.Name))
                && !e.Name.EndsWith(".mtl", StringComparison.OrdinalIgnoreCase) && !e.Name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)
                && !e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && !e.Name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                continue;
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, e.Name);
            System.IO.Compression.ZipFileExtensions.ExtractToFile(e, target, overwrite: true);
            if (isZip) { if (depth < 3) found.AddRange(ExtractZip(target, depth + 1)); }
            else if (ModelExtensions.Any(x => e.Name.EndsWith(x, StringComparison.OrdinalIgnoreCase)) || ClosedFormats.ContainsKey(Path.GetExtension(e.Name)))
                found.Add(target);
        }
        return found;
    }

    private async Task ImportScanAsync()
    {
        if (Storage is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar pieza escaneada",
            FileTypeFilter =
            [
                new FilePickerFileType("Escaneo 3D (OBJ, STL, PLY, GLB, USDZ)") { Patterns = ScanReader.Extensions.Select(e => "*" + e).ToList() },
                FilePickerFileTypes.All,
            ],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        var feature = new ScanFeature { Name = "Escaneo " + Path.GetFileNameWithoutExtension(path), FilePath = path };
        _host.SetStatus($"Leyendo y arreglando {Path.GetFileName(path)}…");
        // Se lee aquí en segundo plano (queda en caché) para avisar enseguida si el archivo no vale.
        var mesh = await Task.Run(feature.Process);
        var part = new Part
        {
            Name = Path.GetFileNameWithoutExtension(path),
            Color = mesh.AverageColor() is { } c ? $"#{c & 0xFFFFFF:X6}" : "#B9C0C7",
            Features = { feature },
        };
        _doc.Parts.Add(part);
        RefreshLists();
        _parts.SelectedIndex = _doc.Parts.Count - 1;
        _features.SelectedIndex = 0;
        OnFeatureSelected();
        await RebuildAsync(fit: true);
        _host.SetStatus($"Escaneo importado: {feature.CachedReport()}. Arréglalo en el panel de la derecha.");
    }

    private async Task SaveAsDeviceAsync()
    {
        if (CurrentPart is not { } part) throw new InvalidOperationException("Selecciona la pieza que quieres guardar como aparato.");
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        // Con colores si es un escaneo; si no, la malla calculada con el color de la pieza.
        var scan = await Task.Run(() => DocumentEvaluator.ScanOnlyMesh(part.DeepClone()));
        if (scan is null)
        {
            if (_meshes.GetValueOrDefault(part) is not { } mesh) throw new InvalidOperationException("La pieza no tiene geometría todavía.");
            scan = new ScanMesh();
            scan.Vertices.AddRange(mesh.Vertices);
            scan.Indices.AddRange(mesh.Indices);
        }
        var s = scan.Size;
        var req = await new SaveDeviceDialog(part.Name, FormattableString.Invariant($"{s.X:0.#} × {s.Y:0.#} × {s.Z:0.#} mm")).ShowDialog<SaveDeviceRequest?>(owner);
        if (req is null) return;
        var color = Color.TryParse(part.Color, out var pc) ? 0xFF000000 | ((uint)pc.R << 16) | ((uint)pc.G << 8) | pc.B : 0xFFB9C0C7;
        var o = req.Options with { DefaultColor = color };
        var path = Path.Combine(EdzWriter.UserLibraryFolder, EdzWriter.FileName(string.IsNullOrWhiteSpace(o.Brand) ? "Mis piezas" : o.Brand, o.Reference));
        var r = await Task.Run(() => EdzWriter.Write(path, scan, o));
        ModuleExchange.Notify(ModuleExchange.LibraryPackageSaved, path);
        _host.SetStatus(FormattableString.Invariant(
            $"Guardado como aparato ({r.Width:0.#} × {r.Height:0.#} mm, fondo {r.Depth:0.#} mm, {r.Triangles:N0} triángulos). En Tableros eléctricos: Añadir aparato › Librería {(string.IsNullOrWhiteSpace(o.Brand) ? "Mis piezas" : o.Brand.Trim())}. Archivo: {path}"));
    }

    private async Task Export3mfAsync()
    {
        var parts = ExportableParts();
        if (Storage is not { } sp) return;
        var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar 3MF",
            SuggestedFileName = _doc.Name + ".3mf",
            DefaultExtension = ".3mf",
            FileTypeChoices = [new FilePickerFileType("3MF") { Patterns = ["*.3mf"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        ThreeMfWriter.Save(path, parts.Select(p => new ThreeMfWriter.Item(p.Name, _meshes[p]!, p.Color)).ToList());
        _host.SetStatus($"Exportado {Path.GetFileName(path)}");
    }
}
