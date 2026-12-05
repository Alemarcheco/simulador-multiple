using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Simulador.Electrico.Engine.Catalog;
using Simulador.Electrico.Engine.Model;

namespace Simulador.Electrico.Editor;

/// <summary>
/// Informes del proyecto (índice, aparatos, materiales, bornes y conductores) sacados del esquema, con CSV de cada
/// uno y el PDF del proyecto completo (hojas + informes).
/// </summary>
internal sealed class ReportsWindow : Window
{
    private readonly ElementCatalog _catalog;
    private readonly Schematic _schematic;
    private readonly IReadOnlyList<ProjectReport> _tables;
    private readonly ListBox _list = new() { Width = 230 };
    private readonly ContentControl _view = new();
    private readonly TextBlock _status = new() { Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly CheckBox _withSheets = new() { Content = "Hojas del esquema", IsChecked = true };
    private readonly CheckBox _withReports = new() { Content = "Informes", IsChecked = true };
    private readonly string _name;

    public ReportsWindow(ElementCatalog catalog, Schematic schematic, int initial = 0)
    {
        Title = "Informes del proyecto";
        Width = 1180;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _catalog = catalog;
        _schematic = schematic;
        _name = string.IsNullOrWhiteSpace(schematic.Name) ? "esquema" : schematic.Name;
        _tables = ProjectReports.All(schematic, catalog);
        foreach (var t in _tables) _list.Items.Add(new ListBoxItem { Content = $"{t.Title} ({t.Rows.Count})" });
        _list.SelectionChanged += (_, _) => ShowTable();
        _list.SelectedIndex = Math.Clamp(initial, 0, _tables.Count - 1);

        var csv = new Button { Content = "💾 Guardar CSV…" };
        ToolTip.SetTip(csv, "El informe que estás viendo, para abrirlo en Excel");
        csv.Click += async (_, _) => await SaveCsvAsync();
        var pdf = new Button { Content = "📄 PDF del proyecto…" };
        ToolTip.SetTip(pdf, "Portada, todas las hojas del esquema y los informes en un PDF A3 apaisado");
        pdf.Click += async (_, _) => await SavePdfAsync();

        var bar = new DockPanel { Margin = new Thickness(10, 8), LastChildFill = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { csv, _withSheets, _withReports, pdf } };
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        bar.Children.Add(_status);
        _status.Text = "Se rehacen desde el esquema cada vez que abres esta ventana.";

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        var left = new Border { Child = _list, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 1, 1, 0) };
        DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(left);
        root.Children.Add(new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 1, 0, 0), Child = _view });
        Content = root;
    }

    private ProjectReport Current => _tables[Math.Max(0, _list.SelectedIndex)];

    private void ShowTable()
    {
        var t = Current;
        var grid = new Grid { Margin = new Thickness(12, 6) };
        var total = t.Widths.Sum();
        foreach (var w in t.Widths) grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(w / total * 900 + 40, GridUnitType.Pixel)));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var c = 0; c < t.Columns.Count; c++)
            Add(grid, new TextBlock { Text = t.Columns[c], FontWeight = FontWeight.SemiBold, Margin = new Thickness(4, 4) }, 0, c, "#E1E8F0");
        var r = 1;
        foreach (var row in t.Rows)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var c = 0; c < t.Columns.Count && c < row.Length; c++)
                Add(grid, new TextBlock { Text = row[c], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 2) }, r, c, r % 2 == 0 ? "#F5F7FA" : null);
            r++;
        }
        var body = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = t.Title, FontSize = 18, FontWeight = FontWeight.SemiBold, Margin = new Thickness(12, 10, 12, 0) },
                new TextBlock { Text = t.Description, Opacity = 0.75, Margin = new Thickness(12, 2, 12, 4), TextWrapping = TextWrapping.Wrap },
                t.Rows.Count == 0 ? new TextBlock { Text = "No hay nada que listar todavía en el esquema.", Margin = new Thickness(12, 8), FontStyle = FontStyle.Italic } : grid,
            },
        };
        _view.Content = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    }

    private static void Add(Grid grid, Control child, int row, int col, string? background)
    {
        var cell = new Border { Child = child, Background = background is null ? null : new SolidColorBrush(Color.Parse(background)) };
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, col);
        grid.Children.Add(cell);
    }

    private async Task SaveCsvAsync()
    {
        var t = Current;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Guardar {t.Title.ToLowerInvariant()} en CSV",
            DefaultExtension = "csv",
            SuggestedFileName = $"{_name} - {t.Title.ToLowerInvariant()}",
            FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            // Con BOM para que Excel lea bien los acentos.
            await File.WriteAllTextAsync(path, t.ToCsv(), new System.Text.UTF8Encoding(true));
            _status.Text = $"Guardado: {path}";
        }
        catch (Exception ex) { _status.Text = $"No se pudo guardar: {ex.Message}"; }
    }

    /// <summary>Abre directamente el diálogo de guardar el PDF (desde Archivo › Exportar PDF del proyecto).</summary>
    public void StartPdf() => _ = SavePdfAsync();

    private async Task SavePdfAsync()
    {
        var sheets = _withSheets.IsChecked == true;
        var reports = _withReports.IsChecked == true;
        if (!sheets && !reports) { _status.Text = "Marca las hojas, los informes o las dos cosas."; return; }
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar el proyecto en PDF",
            DefaultExtension = "pdf",
            SuggestedFileName = _name,
            FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            _status.Text = "Preparando el PDF…";
            var bytes = ProjectPdf.Build(_catalog, _schematic, sheets, reports ? _tables : null);
            await File.WriteAllBytesAsync(path, bytes);
            _status.Text = $"Guardado: {path}";
        }
        catch (Exception ex) { _status.Text = $"No se pudo guardar: {ex.Message}"; }
    }
}
