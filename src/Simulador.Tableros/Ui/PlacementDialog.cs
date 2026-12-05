using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Simulador.Tableros.Model;
using Simulador.Ui;

namespace Simulador.Tableros.Ui;

/// <summary>Lo que se pidió en la ventana de colocación.</summary>
internal sealed record PlacementRequest(Grip Grip, double X, double Y, int Copies, double Dx, double Dy);

/// <summary>
/// Colocar con medidas: se elige el punto de agarre (esquina, centro de un lado o centro), se escribe dónde va en
/// mm desde la esquina superior izquierda de la placa (o de la puerta o la cara), y si se quiere se hacen copias en
/// fila a una distancia fija.
/// </summary>
internal sealed class PlacementDialog : Window
{
    private static Grip _lastGrip = Grip.TopLeft;
    private static (int Copies, double Dx, double Dy) _lastRepeat = (0, 0, 0);

    private readonly object _item;
    private readonly Button[] _grips = new Button[9];
    private readonly CampoNumerico _x = Field(-5000, 5000);
    private readonly CampoNumerico _y = Field(-5000, 5000);
    private readonly CampoNumerico _copies = new() { Minimum = 0, Maximum = 200, Increment = 1, FormatString = "0", Width = 150 };
    private readonly CampoNumerico _dx = Field(-5000, 5000);
    private readonly CampoNumerico _dy = Field(-5000, 5000);
    private readonly TextBlock _size = new() { Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
    private Grip _grip;

    private static readonly IBrush GripOn = new SolidColorBrush(Color.Parse("#1976D2"));

    private static CampoNumerico Field(double min, double max) =>
        new() { Minimum = (decimal)min, Maximum = (decimal)max, Increment = 1, FormatString = "0.#", Width = 150 };

    public PlacementDialog(object item, string title, string origin)
    {
        _item = item;
        Title = "Colocar con medidas";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var box = Placement.Box(item) ?? (0, 0, 0, 0);
        _size.Text = $"Mide {box.W:0.#} × {box.H:0.#} mm. Las cotas se miden desde {origin}.";

        var gripName = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Width = 130 };
        // Punto de agarre: 3 × 3 botones sobre un rectángulo.
        var gripGrid = new Grid { ColumnDefinitions = new("Auto,*,Auto"), RowDefinitions = new("Auto,*,Auto"), Width = 130, Height = 90 };
        gripGrid.Children.Add(new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1.5), Margin = new Thickness(9), [Grid.ColumnSpanProperty] = 3, [Grid.RowSpanProperty] = 3 });
        for (var i = 0; i < 9; i++)
        {
            var g = (Grip)i;
            var rb = new Button
            {
                Width = 18, Height = 18, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), CornerRadius = new CornerRadius(9),
                BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1.5), Background = Brushes.White,
                HorizontalAlignment = (i % 3) switch { 0 => HorizontalAlignment.Left, 1 => HorizontalAlignment.Center, _ => HorizontalAlignment.Right },
                VerticalAlignment = (i / 3) switch { 0 => VerticalAlignment.Top, 1 => VerticalAlignment.Center, _ => VerticalAlignment.Bottom },
                [Grid.ColumnProperty] = i % 3, [Grid.RowProperty] = i / 3,
            };
            ToolTip.SetTip(rb, Placement.GripNames[i]);
            rb.Click += (_, _) => SetGrip(g);
            _grips[i] = rb;
            gripGrid.Children.Add(rb);
        }
        void SetGrip(Grip g)
        {
            _grip = g;
            for (var j = 0; j < 9; j++) _grips[j].Background = j == (int)g ? GripOn : Brushes.White;
            gripName.Text = Placement.GripNames[(int)g];
            var (gx, gy) = Placement.Get(_item, g);
            _x.Value = (decimal)Math.Round(gx, 1);
            _y.Value = (decimal)Math.Round(gy, 1);
        }

        _copies.Value = _lastRepeat.Copies;
        _dx.Value = (decimal)(_lastRepeat.Dx != 0 || _lastRepeat.Dy != 0 ? _lastRepeat.Dx : box.W);
        _dy.Value = (decimal)_lastRepeat.Dy;

        var ok = new Button { Content = "Aplicar", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) =>
        {
            var copies = (int)(_copies.Value ?? 0);
            _lastGrip = _grip;
            _lastRepeat = (copies, (double)(_dx.Value ?? 0), (double)(_dy.Value ?? 0));
            Close(new PlacementRequest(_grip, (double)(_x.Value ?? 0), (double)(_y.Value ?? 0), copies, _lastRepeat.Dx, _lastRepeat.Dy));
        };
        cancel.Click += (_, _) => Close(null);

        Control Row(string label, Control c, string? unit = "mm") => new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new TextBlock { Text = label, Width = 150, VerticalAlignment = VerticalAlignment.Center }, c, new TextBlock { Text = unit ?? "", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 } },
        };

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Width = 420,
            Children =
            {
                new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold },
                _size,
                new TextBlock { Text = "Punto de agarre", FontWeight = FontWeight.SemiBold },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { gripGrid, gripName } },
                Row("X (a la derecha)", _x),
                Row("Y (hacia abajo)", _y),
                new Separator(),
                new TextBlock { Text = "Repetir en fila", FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = "Copias que se añaden después de colocarlo, cada una a esta distancia de la anterior. Los aparatos toman el siguiente nombre libre (KM1 → KM2…).", TextWrapping = TextWrapping.Wrap, Opacity = 0.75 },
                Row("Copias", _copies, null),
                Row("Distancia en X", _dx),
                Row("Distancia en Y", _dy),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } },
            },
        };
        SetGrip(_lastGrip);
    }
}
