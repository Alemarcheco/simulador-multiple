using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Simulador.Tableros.Import;

namespace Simulador.Tableros.Ui;

/// <summary>
/// «Descargar modelos 3D de fabricantes»: abre en el navegador la página de descargas CAD de cada fabricante y, mientras
/// tanto, vigila la carpeta de descargas para pasar a la librería cada modelo (STEP, EDZ…) en cuanto termina de bajar.
/// La ventana no es modal: se puede dejar abierta mientras se navega y se trabaja en el tablero.
/// </summary>
internal sealed class ManufacturersDialog : Window
{
    private readonly DownloadWatcher _watcher;
    private readonly ManufacturerPortals.Settings _settings;
    private readonly Func<IReadOnlyList<string>, Task> _import;
    private readonly TextBox _reference = new() { Watermark = "Referencia (opcional), p. ej. LC1D09, 3RT2015-1BB41, 1492-J4", Width = 440 };
    private readonly WrapPanel _cards = new();
    private readonly CheckBox _watch = new() { Content = "Importar solo a la librería lo que descargue en:" };
    private readonly TextBlock _folder = new() { VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Consolas, monospace"), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 460 };
    private readonly TextBlock _state = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly ListBox _log = new() { Height = 84 };
    private readonly List<string> _logLines = [];
    private readonly TextBox _newName = new() { Watermark = "Nombre (p. ej. Finder)", Width = 180 };
    private readonly TextBox _newUrl = new() { Watermark = "Dirección (p. ej. https://www.findernet.com)", Width = 330 };

    /// <param name="import">Importa a la librería los archivos dados (el resultado llega por <see cref="AddLog"/>).</param>
    public ManufacturersDialog(DownloadWatcher watcher, ManufacturerPortals.Settings settings, Func<IReadOnlyList<string>, Task> import)
    {
        _watcher = watcher;
        _settings = settings;
        _import = import;
        Title = "Descargar modelos 3D de fabricantes";
        Width = 900;
        Height = 860;
        MinWidth = 720;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var steps = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = "1. Abre la página del fabricante: se abre en tu navegador, donde ya tienes tus sesiones iniciadas.\n"
                 + "2. Busca el aparato y descarga su modelo 3D en STEP (.stp/.step) o el paquete EPLAN (.edz). Un .zip con el STEP dentro también vale.\n"
                 + "3. Al terminar la descarga, el simulador lo pasa a la librería: en los STEP te pregunta marca, referencia y frente.",
        };
        var note = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
            Text = "🔑 = la página pide una cuenta (casi siempre gratuita). Las descargas las haces tú en cada web, con sus condiciones de uso; el programa no baja nada por su cuenta.",
        };

        var refRow = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Buscar:", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold },
                _reference,
                new TextBlock { Text = "Si la escribes, «Abrir» va directo a esa referencia.", VerticalAlignment = VerticalAlignment.Center, FontSize = 11, Opacity = 0.7 },
            },
        };

        var addBtn = new Button { Content = "＋ Añadir" };
        addBtn.Click += (_, _) => AddCustom();
        var addRow = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0),
            Children = { new TextBlock { Text = "Otra página:", VerticalAlignment = VerticalAlignment.Center }, _newName, _newUrl, addBtn },
        };

        _watch.IsChecked = settings.Watch;
        _watch.IsCheckedChanged += (_, _) =>
        {
            _settings.Watch = _watch.IsChecked == true;
            Save();
            ApplyWatch();
        };
        var change = new Button { Content = "Cambiar carpeta…" };
        change.Click += async (_, _) => await ChangeFolderAsync();
        var today = new Button { Content = "Importar lo descargado hoy" };
        ToolTip.SetTip(today, "Busca en la carpeta los modelos 3D (.stp, .step, .edz, .zip) de las últimas 24 horas y los pasa a la librería.");
        today.Click += async (_, _) => await ImportRecentAsync();
        var openFolder = new Button { Content = "Abrir carpeta" };
        openFolder.Click += async (_, _) =>
        {
            if (Launcher is { } l && Directory.Exists(CurrentFolderSetting)) await l.LaunchDirectoryInfoAsync(new DirectoryInfo(CurrentFolderSetting));
        };

        var watchBox = new Border
        {
            BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10),
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _watch, _folder } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { change, openFolder, today } },
                    _state,
                    new TextBlock { Text = "Importado:", FontSize = 11, Opacity = 0.7 },
                    _log,
                },
            },
        };

        var close = new Button { Content = "Cerrar", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();

        var top = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(16, 16, 16, 8),
            Children = { new TextBlock { Text = "🌐 Descargar modelos 3D de fabricantes", FontSize = 18, FontWeight = FontWeight.Bold }, steps, refRow },
        };
        var bottom = new StackPanel { Spacing = 8, Margin = new Thickness(16, 8, 16, 16), Children = { note, addRow, watchBox, close } };
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(top);
        dock.Children.Add(bottom);
        dock.Children.Add(new ScrollViewer { Content = _cards, Margin = new Thickness(12, 0) });
        Content = dock;

        FillCards();
        _watcher.FileReady += OnReady;
        _watcher.FileIgnored += OnIgnored;
        Closed += (_, _) =>
        {
            _watcher.FileReady -= OnReady;
            _watcher.FileIgnored -= OnIgnored;
        };
        // Abrir esta ventana con la casilla marcada (lo normal) ya empieza a vigilar las descargas, y sigue haciéndolo
        // aunque se cierre, hasta salir del programa o desmarcarla.
        if (_watch.IsChecked == true) ApplyWatch();
        else ShowState();
    }

    /// <summary>Lo que ya se importó en esta sesión (también con la ventana cerrada), para enseñarlo al abrirla.</summary>
    public void SetLog(IEnumerable<string> lines)
    {
        _logLines.Clear();
        _logLines.AddRange(lines);
        _log.ItemsSource = _logLines.AsEnumerable().Reverse().ToList();
    }

    public void AddLog(string line)
    {
        ShowState();
        _logLines.Add(line);
        _log.ItemsSource = _logLines.AsEnumerable().Reverse().ToList();
    }

    private void FillCards()
    {
        _cards.Children.Clear();
        foreach (var p in ManufacturerPortals.All(_settings))
        {
            var portal = p;
            var open = new Button { Content = "🌐 Abrir", HorizontalAlignment = HorizontalAlignment.Left };
            ToolTip.SetTip(open, portal.Url);
            open.Click += (_, _) => Open(portal);
            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 4,
                Children = { new TextBlock { Text = portal.Name, FontWeight = FontWeight.Bold, FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxWidth = 225 } },
            };
            if (portal.NeedsAccount) header.Children.Add(new TextBlock { Text = "🔑", FontSize = 12 });
            var body = new StackPanel { Spacing = 3, Children = { header } };
            if (portal.Formats.Length > 0) body.Children.Add(new TextBlock { Text = portal.Formats, FontSize = 11, Foreground = Brushes.SteelBlue });
            body.Children.Add(new TextBlock { Text = portal.Tip, FontSize = 11, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 4, 0, 0), Children = { open } };
            if (portal.Custom)
            {
                var remove = new Button { Content = "Quitar", FontSize = 11 };
                remove.Click += (_, _) =>
                {
                    _settings.Custom.RemoveAll(c => c.Url.Trim() == portal.Url);
                    Save();
                    FillCards();
                };
                buttons.Children.Add(remove);
            }
            body.Children.Add(buttons);
            _cards.Children.Add(new Border
            {
                Width = 270, Height = 128, Margin = new Thickness(4), Padding = new Thickness(10),
                BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Background = Brushes.White,
                Child = body,
            });
        }
    }

    private async void Open(ManufacturerPortal portal)
    {
        var url = portal.UrlFor(_reference.Text);
        _watcher.BrandHint = portal.MultiBrand ? null : portal.Name.Split(" (")[0];
        // Al abrir una página se empieza a vigilar, para no tener que acordarse de marcar la casilla.
        if (!_watcher.IsRunning && _watch.IsChecked != true) _watch.IsChecked = true;
        else ApplyWatch();
        try
        {
            if (Launcher is { } l && await l.LaunchUriAsync(new Uri(url))) _state.Text = $"Abierto {portal.Name} en el navegador. Descarga el modelo 3D y aparecerá aquí al terminar.";
            else _state.Text = $"No se pudo abrir el navegador. Copia la dirección: {url}";
        }
        catch (Exception ex) { _state.Text = $"No se pudo abrir {url}: {ex.Message}"; }
    }

    private void AddCustom()
    {
        var url = ManufacturerPortals.NormalizeUrl(_newUrl.Text ?? "");
        if (!ManufacturerPortals.IsWebAddress(url))
        {
            _state.Text = "Escribe una dirección web, p. ej. https://www.findernet.com";
            return;
        }
        _settings.Custom.Add(new ManufacturerPortals.CustomPortal { Name = _newName.Text?.Trim() ?? "", Url = url });
        Save();
        _newName.Text = _newUrl.Text = "";
        FillCards();
    }

    private async Task ChangeFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Carpeta donde el navegador guarda las descargas", AllowMultiple = false });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path) return;
        _settings.DownloadFolder = path;
        Save();
        if (_watcher.IsRunning) _watcher.Stop();
        ApplyWatch();
    }

    private void ApplyWatch()
    {
        try
        {
            if (_watch.IsChecked == true)
            {
                if (!_watcher.IsRunning || !string.Equals(_watcher.Folder, CurrentFolderSetting, StringComparison.OrdinalIgnoreCase))
                    _watcher.Start(CurrentFolderSetting);
            }
            else _watcher.Stop();
        }
        catch (Exception ex) { _state.Text = $"No se puede vigilar la carpeta: {ex.Message}"; return; }
        ShowState();
    }

    private string CurrentFolderSetting => _settings.DownloadFolder ?? DownloadWatcher.DefaultFolder();

    private void ShowState()
    {
        _folder.Text = CurrentFolderSetting;
        ToolTip.SetTip(_folder, CurrentFolderSetting);
        _state.Text = _watcher.IsRunning
            ? "👀 Vigilando: cada modelo 3D que termine de bajar se añade a la librería de Tableros."
            : "Sin vigilar. Marca la casilla (o abre una página) para importar las descargas solas, o usa «Importar lo descargado hoy».";
    }

    private void OnReady(string path) => Dispatcher.UIThread.Post(() =>
        _state.Text = $"Descargado {Path.GetFileName(path)}: pasándolo a la librería…");

    private void OnIgnored(string path, string why) => Dispatcher.UIThread.Post(() =>
        _state.Text = $"{Path.GetFileName(path)} no se importa: {why}.");

    private async Task ImportRecentAsync()
    {
        var files = DownloadWatcher.Recent(CurrentFolderSetting, TimeSpan.FromHours(24));
        if (files.Count == 0)
        {
            _state.Text = "No hay modelos 3D (.stp, .step, .edz, .zip con STEP) descargados en las últimas 24 horas en esa carpeta.";
            return;
        }
        foreach (var f in files) _watcher.MarkSeen(f);
        _state.Text = $"Importando {files.Count} archivo(s) descargados hoy…";
        await _import(files);
        ShowState();
    }

    private void Save() => ManufacturerPortals.Save(_settings);
}
