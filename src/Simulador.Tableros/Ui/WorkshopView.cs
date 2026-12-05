using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Ui;

/// <summary>Dibuja una hoja del plano de taller (A3) ajustada al control.</summary>
internal sealed class WorkshopSheetView : Control
{
    private WorkshopSheet? _sheet;

    public WorkshopSheet? Sheet
    {
        get => _sheet;
        set { _sheet = value; InvalidateVisual(); }
    }

    private static readonly Dictionary<DrawLayer, IBrush> Colors = new()
    {
        [DrawLayer.Contorno] = new SolidColorBrush(Color.Parse("#1B1F24")),
        [DrawLayer.Taladros] = new SolidColorBrush(Color.Parse("#C62828")),
        [DrawLayer.Aparatos] = new SolidColorBrush(Color.Parse("#5F6B7A")),
        [DrawLayer.Cotas] = new SolidColorBrush(Color.Parse("#1565C0")),
        [DrawLayer.Texto] = new SolidColorBrush(Color.Parse("#1B1F24")),
        [DrawLayer.Marco] = new SolidColorBrush(Color.Parse("#1B1F24")),
    };

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(new SolidColorBrush(Color.Parse("#E9EDF2")), new Rect(Bounds.Size));
        if (_sheet is null) return;
        var k = Math.Min((Bounds.Width - 20) / WorkshopSheet.Width, (Bounds.Height - 20) / WorkshopSheet.Height);
        if (k <= 0) return;
        var ox = (Bounds.Width - WorkshopSheet.Width * k) / 2;
        var oy = (Bounds.Height - WorkshopSheet.Height * k) / 2;
        Point P(double x, double y) => new(ox + x * k, oy + y * k);
        dc.FillRectangle(Brushes.White, new Rect(P(0, 0), P(WorkshopSheet.Width, WorkshopSheet.Height)));
        foreach (var item in _sheet.Items)
        {
            var brush = Colors[item.Layer];
            switch (item)
            {
                case DrawLine l:
                    var pen = new Pen(brush, Math.Max(0.6, l.Weight * k * 1.2), l.Dashed ? new DashStyle([4, 3], 0) : null);
                    dc.DrawLine(pen, P(l.X1, l.Y1), P(l.X2, l.Y2));
                    break;
                case DrawCircle c:
                    dc.DrawEllipse(null, new Pen(brush, Math.Max(0.8, c.Weight * k)), P(c.Cx, c.Cy), c.R * k, c.R * k);
                    break;
                case DrawText t:
                    var ft = new FormattedText(t.Text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                        new Typeface(FontFamily.Default, FontStyle.Normal, t.Bold ? FontWeight.SemiBold : FontWeight.Normal), Math.Max(4, t.Size * k * 1.05), brush);
                    var x = t.Align switch { TextAlign.Center => -ft.Width / 2, TextAlign.Right => -ft.Width, _ => 0 };
                    dc.DrawText(ft, P(t.X, t.Y) + new Point(x, -ft.Baseline));
                    break;
            }
        }
    }
}

/// <summary>Ventana «Plano de taller»: vista previa de las hojas y guardar en PDF o DXF.</summary>
internal sealed class WorkshopWindow : Window
{
    private readonly List<WorkshopSheet> _sheets;
    private readonly WorkshopSheetView _view = new();
    private readonly ListBox _list = new() { Width = 340 };
    private readonly TextBlock _status = new() { Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly string _name;

    public WorkshopWindow(PanelDocument doc)
    {
        Title = "Plano de taller";
        Width = 1280;
        Height = 860;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _name = string.IsNullOrWhiteSpace(doc.Name) ? "tablero" : doc.Name;
        _sheets = WorkshopDrawing.Build(doc);
        for (var i = 0; i < _sheets.Count; i++) _list.Items.Add(new ListBoxItem { Content = $"{i + 1}. {_sheets[i].Title}", Tag = i });
        _list.SelectionChanged += (_, _) => { if (_list.SelectedItem is ListBoxItem { Tag: int i }) _view.Sheet = _sheets[i]; };
        _list.SelectedIndex = 0;

        var pdf = new Button { Content = "💾 Guardar PDF…" };
        var dxf = new Button { Content = "💾 Guardar DXF…" };
        ToolTip.SetTip(pdf, "Todas las hojas en un PDF A3 para imprimir o mandar al taller");
        ToolTip.SetTip(dxf, "Todas las hojas en un DXF (mm), una al lado de otra, con capas: contorno, taladros, cotas…");
        pdf.Click += async (_, _) => await SaveAsync("pdf");
        dxf.Click += async (_, _) => await SaveAsync("dxf");
        var cuts = _sheets.Sum(s => s.Cutouts.Count);
        _status.Text = $"{_sheets.Count} hojas · {cuts} taladros y recortes. Las medidas con * son las habituales del tipo de aparato: confírmalas en la ficha.";

        var bar = new DockPanel { Margin = new Thickness(10, 8), LastChildFill = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { pdf, dxf } };
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        bar.Children.Add(_status);

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        var left = new Border { Child = _list, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 1, 1, 0) };
        DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(left);
        root.Children.Add(_view);
        Content = root;
    }

    private async Task SaveAsync(string ext)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = ext == "pdf" ? "Guardar plano de taller en PDF" : "Guardar plano de taller en DXF",
            DefaultExtension = ext,
            SuggestedFileName = $"{_name} - plano de taller",
            FileTypeChoices = [new FilePickerFileType(ext.ToUpperInvariant()) { Patterns = [$"*.{ext}"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            if (ext == "pdf") await File.WriteAllBytesAsync(path, WorkshopExport.ToPdf(_sheets));
            else await File.WriteAllTextAsync(path, WorkshopExport.ToDxf(_sheets));
            _status.Text = $"Guardado: {path}";
        }
        catch (Exception ex)
        {
            _status.Text = $"No se pudo guardar: {ex.Message}";
        }
    }
}
