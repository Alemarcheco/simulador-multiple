using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Ui;

/// <summary>
/// Pestañitas «Frontal / Trasera» encima de la placa de montaje (y de la puerta). Con una sola cara se ve «Frontal» y
/// un botón «＋ Trasera» para pasar a doble frente cuando haga falta.
/// </summary>
internal sealed class FaceTabs : Border
{
    private readonly ToggleButton _front = Tab();
    private readonly ToggleButton _rear = Tab();
    private readonly Button _addRear = new() { Content = "＋ Trasera", Padding = new Thickness(10, 3), FontSize = 12, Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBlock _hint = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Opacity = 0.65, Margin = new Thickness(12, 0, 0, 0) };
    private readonly string _what;
    private bool _updating;

    /// <summary>Se ha elegido una cara (true = trasera).</summary>
    public event Action<bool>? FaceChosen;
    /// <summary>Se pide añadir la cara trasera (pasar a doble frente).</summary>
    public event Action? AddRearRequested;

    private static ToggleButton Tab() => new() { Padding = new Thickness(14, 3), FontSize = 12, MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };

    /// <param name="what">«placa» o «puerta», para los textos.</param>
    public FaceTabs(string what)
    {
        _what = what;
        BorderBrush = Brushes.LightGray;
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(6, 4);
        _front.IsCheckedChanged += (_, _) => Chosen(_front, false);
        _rear.IsCheckedChanged += (_, _) => Chosen(_rear, true);
        _addRear.Click += (_, _) => AddRearRequested?.Invoke();
        ToolTip.SetTip(_front, $"La {what} de la cara frontal del armario.");
        ToolTip.SetTip(_rear, $"La {what} de la cara trasera (armario de doble frente, dos fondos espalda con espalda).");
        ToolTip.SetTip(_addRear, "Armario de doble frente: añade una placa de montaje trasera (y su puerta) sin mover nada de la frontal.");
        Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _front, _rear, _addRear, _hint } };
    }

    private void Chosen(ToggleButton b, bool rear)
    {
        if (_updating) return;
        if (b.IsChecked != true) { _updating = true; b.IsChecked = true; _updating = false; return; }
        FaceChosen?.Invoke(rear);
    }

    /// <summary>Pone los textos (con cuántos aparatos hay en cada cara) y marca la cara que se está viendo.</summary>
    public void Update(PanelDocument doc, bool rear)
    {
        _updating = true;
        var df = doc.Enclosure.DoubleFront;
        int Count(bool r) => (_what == "puerta" ? doc.DoorOf(r) : doc.PlateOf(r)).Count(d => !DeviceLibrary.IsEnclosureAccessory(d.Kind) || _what == "puerta");
        _front.Content = df ? $"Frontal ({Count(false)})" : "Frontal";
        _rear.Content = $"Trasera ({Count(true)})";
        _rear.IsVisible = df;
        _addRear.IsVisible = !df;
        _front.IsChecked = !rear;
        _rear.IsChecked = rear;
        _hint.Text = df
            ? $"Estás viendo la {_what} {(rear ? "trasera" : "frontal")}. Lo que añadas va aquí; con clic derecho en un aparato lo pasas a la otra cara."
            : "Una sola cara. Si el armario lleva doble fondo (doble frente), pulsa «＋ Trasera».";
        _updating = false;
    }
}
