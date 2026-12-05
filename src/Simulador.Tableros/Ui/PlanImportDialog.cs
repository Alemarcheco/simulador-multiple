using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Simulador.Tableros.Import;
using Simulador.Tableros.Model;
using Simulador.Ui;

namespace Simulador.Tableros.Ui;

/// <summary>Qué hacer con el plano leído: montar el tablero en un armario, o enlazarlo con el tablero abierto.</summary>
internal sealed record PlanImportChoice(bool LinkToCurrent, EnclosureChoice Enclosure);

/// <summary>
/// Después de leer un plano PDF: las dos maneras de trabajar.
/// <list type="number">
/// <item>Montar el tablero desde el plano, en el armario que se diga (o el que elija el programa); después se acomoda a mano.</item>
/// <item>Enlazar el plano con el tablero que ya está armado: se dice, aparato por aparato, cuál es cada uno en el plano.</item>
/// </list>
/// </summary>
internal sealed class PlanImportDialog : Window
{
    private readonly RadioButton _build = new() { GroupName = "modo", IsChecked = true };
    private readonly RadioButton _link = new() { GroupName = "modo" };
    private readonly RadioButton _auto = new() { GroupName = "armario", Content = "Que lo elija el programa (el más pequeño en el que cabe todo)", IsChecked = true };
    private readonly RadioButton _current = new() { GroupName = "armario" };
    private readonly RadioButton _catalog = new() { GroupName = "armario", Content = "De la librería:" };
    private readonly RadioButton _custom = new() { GroupName = "armario", Content = "A medida (ancho × alto × fondo, mm):" };
    private readonly ComboBox _brand = new() { Width = 200 };
    private readonly ComboBox _model = new() { Width = 330, MaxDropDownHeight = 360 };
    private readonly NumericUpDown _w = Size(800), _h = Size(2000), _d = Size(600);
    private readonly CheckBox _double = new() { Content = "Doble frente: placa de montaje frontal y trasera, cada una con su puerta" };
    private List<EnclosureModel> _models = [];
    private readonly Enclosure _now;
    private bool _ready;

    private static NumericUpDown Size(double v) => new CampoNumerico { Value = (decimal)v, Minimum = 150, Maximum = 3200, Increment = 50, FormatString = "0", Width = 110 };

    public PlanImportDialog(PlanImportResult read, PanelDocument current)
    {
        var doc = read.Document;
        _now = current.Enclosure;
        Title = "Plano leído: ¿cómo lo monto?";
        Width = 720;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var plate = doc.OnPlate.Count(d => d.Kind != "barra_pe");
        var summary = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold,
            Text = $"{doc.Plan?.FileName}: {read.Pages} páginas, {doc.Devices.Count(d => d.Kind != "barra_pe")} aparatos ({plate} de placa, {doc.OnDoor.Count()} de puerta, {doc.InField.Count()} en campo) y {doc.Wires.Count} hilos.",
        };

        _build.Content = Bold("Montar el tablero con el plano", "El programa pone todos los aparatos en el armario que digas, con carriles, canaletas e hilos. Después los mueves a tu gusto.");
        var mine = current.Devices.Count(d => d.Location is DeviceLocation.Plate or DeviceLocation.Door && !DeviceLibrary.IsEnclosureAccessory(d.Kind));
        _link.Content = Bold($"Enlazar con el tablero que tengo abierto («{current.Name}», {mine} aparatos)",
            "Ya armaste el panel a tu manera: no se mueve nada. Después dices, uno a uno, qué aparato del plano es cada tarjeta o módulo, y le llegan sus hilos.");
        _link.IsEnabled = mine > 0;

        // Armario.
        var e = current.Enclosure;
        _current.Content = $"El de mi tablero actual: {(e.Reference is not null ? $"{e.Brand} {e.Reference} · " : "")}{e.Width:0} × {e.Height:0} × {e.Depth:0} mm{(e.DoubleFront ? " · doble frente" : "")}";
        _brand.ItemsSource = EnclosureCatalog.Brands;
        _brand.SelectionChanged += (_, _) => FillModels();
        _brand.SelectedIndex = Math.Max(0, EnclosureCatalog.Brands.ToList().IndexOf(e.Brand ?? ""));
        _model.SelectionChanged += (_, _) => { if (_ready && _model.SelectedIndex >= 0) _catalog.IsChecked = true; };
        _brand.DropDownOpened += (_, _) => _catalog.IsChecked = true;
        foreach (var n in new[] { _w, _h, _d }) n.ValueChanged += (_, _) => { if (_ready) _custom.IsChecked = true; };
        _double.IsChecked = doc.Enclosure.DoubleFront;
        _double.IsCheckedChanged += (_, _) => FillModels();
        if (doc.Enclosure.DoubleFront)
            ToolTip.SetTip(_double, "El programa lo propone porque a una sola cara sale de más de 1200 mm de ancho o porque el plano lo pide.");

        var enclosure = new StackPanel
        {
            Spacing = 6, Margin = new Thickness(28, 0, 0, 0),
            Children =
            {
                new TextBlock { Text = "¿En qué armario?", FontWeight = FontWeight.SemiBold },
                _auto, _current,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _catalog, _brand, _model } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _custom, _w, _h, _d } },
                _double,
            },
        };
        _build.IsCheckedChanged += (_, _) => enclosure.IsEnabled = _build.IsChecked == true;

        var ok = new Button { Content = "Continuar", IsDefault = true };
        ok.Click += (_, _) => Close(new PlanImportChoice(_link.IsChecked == true, Choice()));
        var cancel = new Button { Content = "Cancelar", IsCancel = true };
        cancel.Click += (_, _) => Close(null);

        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 10,
            Children =
            {
                summary,
                _build, enclosure,
                _link,
                new TextBlock { Text = "Lo leído del plano se guarda con el tablero: puedes volver a enlazar cuando quieras con «🔗 Enlazar con el plano».", Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } },
            },
        };
        _ready = true;
    }

    private static Control Bold(string title, string sub) => new StackPanel
    {
        Children =
        {
            new TextBlock { Text = title, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = sub, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, MaxWidth = 620 },
        },
    };

    private void FillModels()
    {
        if (_brand.SelectedItem is not string brand) return;
        var keep = _model.SelectedItem;
        _models = EnclosureCatalog.Candidates(brand, _double.IsChecked == true).ToList();
        _model.ItemsSource = _models.Select(m => m.Display).ToList();
        _model.SelectedIndex = keep is string k && _models.FindIndex(m => m.Display == k) is var i and >= 0 ? i
            : Math.Max(0, _models.FindIndex(m => m.Reference == _now.Reference));
    }

    private EnclosureChoice Choice()
    {
        var df = _double.IsChecked == true;
        if (_current.IsChecked == true)
            return new EnclosureChoice(false, _now.CatalogModel, _now.Width, _now.Height, _now.Depth, df);
        if (_catalog.IsChecked == true && _model.SelectedIndex >= 0)
        {
            var m = _models[_model.SelectedIndex];
            return new EnclosureChoice(false, m, m.Width, m.Height, m.Depth, df);
        }
        if (_custom.IsChecked == true)
            return new EnclosureChoice(false, null, (double)(_w.Value ?? 800), (double)(_h.Value ?? 2000), (double)(_d.Value ?? 600), df);
        return new EnclosureChoice(true, null, 0, 0, 0, df);
    }
}
