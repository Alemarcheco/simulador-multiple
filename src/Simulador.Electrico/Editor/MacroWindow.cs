using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Simulador.Electrico.Engine.Catalog;
using Simulador.Electrico.Engine.Model;

namespace Simulador.Electrico.Editor;

/// <summary>
/// Librería de macros de esquema: las de serie y las guardadas por el usuario (carpeta de datos «macros»), con vista
/// previa. «Poner en la hoja» devuelve la elegida; luego se coloca con un clic.
/// </summary>
internal sealed class MacroWindow : Window
{
    private readonly ElementCatalog _catalog;
    private readonly string _dir;
    private readonly ListBox _list = new();
    private readonly Image _preview = new() { Stretch = Stretch.Uniform, Margin = new Thickness(8) };
    private readonly TextBlock _title = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _desc = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
    private readonly TextBlock _status = new() { Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
    private readonly Button _delete = new() { Content = "🗑 Borrar" };
    private List<(SchematicMacro Macro, string? Path)> _items = [];

    public MacroWindow(ElementCatalog catalog, string dir)
    {
        _catalog = catalog;
        _dir = dir;
        Title = "Macros de esquema";
        Width = 980;
        Height = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var place = new Button { Content = "➕ Poner en la hoja", IsDefault = true };
        ToolTip.SetTip(place, "Cierra esta ventana; la macro sigue al ratón y se pone con un clic. Los aparatos toman el siguiente nombre libre.");
        place.Click += (_, _) => Choose();
        _list.DoubleTapped += (_, _) => Choose();
        var import = new Button { Content = "📂 Importar .smacro…" };
        import.Click += async (_, _) => await ImportAsync();
        _delete.Click += (_, _) => Delete();
        _list.SelectionChanged += (_, _) => ShowCurrent();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Right, Children = { import, _delete, place } };
        var right = new DockPanel { Margin = new Thickness(12, 8) };
        var head = new StackPanel { Spacing = 4, Children = { _title, _desc } };
        DockPanel.SetDock(head, Dock.Top);
        right.Children.Add(head);
        right.Children.Add(new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Background = Brushes.White, Margin = new Thickness(0, 8, 0, 0), Child = _preview });

        var root = new DockPanel();
        var bottom = new DockPanel { Children = { buttons } };
        DockPanel.SetDock(buttons, Dock.Right);
        bottom.Children.Add(new Border { Padding = new Thickness(10, 0), VerticalAlignment = VerticalAlignment.Center, Child = _status });
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        var left = new Border { Width = 300, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 1, 0), Child = _list };
        DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(left);
        root.Children.Add(right);
        Content = root;
        _status.Text = "Para crear una: selecciona un trozo del esquema (Ctrl + arrastrar) y Editar › Guardar selección como macro….";
        Reload(null);
    }

    public static IEnumerable<(SchematicMacro Macro, string Path)> UserMacros(string dir)
    {
        if (!Directory.Exists(dir)) yield break;
        foreach (var f in Directory.EnumerateFiles(dir, "*" + SchematicMacro.Extension).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            SchematicMacro? m = null;
            try { m = SchematicMacro.FromJson(File.ReadAllText(f)); } catch { /* archivo dañado: se ignora */ }
            if (m is not null) yield return (m, f);
        }
    }

    private void Reload(string? select)
    {
        _items = [.. BuiltInMacros.All.Select(m => (m, (string?)null)), .. UserMacros(_dir).Select(u => (u.Macro, (string?)u.Path))];
        _list.Items.Clear();
        foreach (var (m, path) in _items)
            _list.Items.Add(new ListBoxItem { Content = (path is null ? "★ " : "") + m.Name });
        var i = select is null ? 0 : Math.Max(0, _items.FindIndex(x => x.Path == select));
        _list.SelectedIndex = _items.Count == 0 ? -1 : i;
    }

    private void ShowCurrent()
    {
        if (_list.SelectedIndex < 0) return;
        var (m, path) = _items[_list.SelectedIndex];
        _title.Text = m.Name;
        _desc.Text = (path is null ? "De serie. " : "") + (string.IsNullOrWhiteSpace(m.Description) ? "" : m.Description) +
                     $"  ({m.Elements.Count} símbolos, {m.Wires.Count} conductores)";
        _delete.IsEnabled = path is not null;
        _preview.Source = Preview(_catalog, m);
    }

    /// <summary>Imagen de la macro: se dibuja en una hoja vacía y se recorta lo que ocupa.</summary>
    public static Bitmap? Preview(ElementCatalog catalog, SchematicMacro m)
    {
        try
        {
            var s = new Schematic().EnsurePages();
            var page = s.Pages.First(p => p.Kind == PageKind.Schematic).Id;
            m.Insert(s, page, 4, 4, catalog);
            const double scale = 2;
            using var full = new Bitmap(new MemoryStream(SchematicCanvas.RenderPagePng(catalog, s, page, scale, frame: false)));
            var px = SchematicCanvas.GridPixel(2.5, 2.5) * scale;
            var px1 = SchematicCanvas.GridPixel(m.Width + 11, m.Height + 5.5) * scale; // a la derecha caben los nombres y textos
            var rect = new PixelRect((int)px.X, (int)px.Y, (int)Math.Min(full.PixelSize.Width - px.X, px1.X - px.X), (int)Math.Min(full.PixelSize.Height - px.Y, px1.Y - px.Y));
            var cropped = new CroppedBitmap(full, rect);
            var target = new RenderTargetBitmap(rect.Size);
            using (var dc = target.CreateDrawingContext())
                dc.DrawImage(cropped, new Rect(0, 0, rect.Width, rect.Height));
            return target;
        }
        catch
        {
            return null;
        }
    }

    private void Choose()
    {
        if (_list.SelectedIndex < 0) return;
        Close(_items[_list.SelectedIndex].Macro);
    }

    private void Delete()
    {
        if (_list.SelectedIndex < 0 || _items[_list.SelectedIndex].Path is not { } path) return;
        try
        {
            File.Delete(path);
            _status.Text = $"Borrada: {Path.GetFileName(path)}";
        }
        catch (Exception ex) { _status.Text = $"No se pudo borrar: {ex.Message}"; }
        Reload(null);
    }

    private async Task ImportAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar macros",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Macro de esquema") { Patterns = ["*" + SchematicMacro.Extension] }],
        });
        string? last = null;
        var n = 0;
        foreach (var f in files)
        {
            if (f.TryGetLocalPath() is not { } src) continue;
            try
            {
                SchematicMacro.FromJson(await File.ReadAllTextAsync(src)); // comprobar que se lee
                Directory.CreateDirectory(_dir);
                last = Path.Combine(_dir, Path.GetFileName(src));
                File.Copy(src, last, overwrite: true);
                n++;
            }
            catch (Exception ex) { _status.Text = $"{Path.GetFileName(src)}: {ex.Message}"; }
        }
        if (n > 0) _status.Text = $"Importadas {n} macros.";
        Reload(last);
    }
}
