using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Simulador.Ui;

/// <summary>
/// Campo numérico con flechas para subir y bajar, igual que <see cref="NumericUpDown"/> pero más cómodo:
/// <list type="bullet">
/// <item>Si se deja pulsada una flecha, el número sigue subiendo o bajando y cada vez va más rápido.
/// El cambio se aplica al dibujo al soltar la flecha (así el panel no se rehace mientras se mantiene).</item>
/// <item>Al escribir un número a mano no se aplica ni se reformatea a cada tecla: se aplica con Enter,
/// al salir del campo o tras una pausa de unos segundos sin escribir.</item>
/// </list>
/// Usa el mismo aspecto que <see cref="NumericUpDown"/>.
/// </summary>
public class CampoNumerico : NumericUpDown
{
    /// <summary>Pausa sin escribir tras la cual se aplica lo tecleado.</summary>
    public static TimeSpan PausaAlEscribir { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Espera antes de empezar a repetir al mantener pulsada una flecha (ms).</summary>
    public const int EsperaRepeticion = 350;

    /// <summary>Tiempo entre repeticiones al mantener pulsada una flecha (ms).</summary>
    public const int IntervaloRepeticion = 70;

    private readonly DispatcherTimer _pausa;
    private bool _escribiendo;
    private bool _sosteniendo;
    private DateTime _inicioPulsacion;
    private bool _hayCambioPendiente;
    private decimal? _valorAntesDePulsar;

    protected override Type StyleKeyOverride => typeof(NumericUpDown);

    public CampoNumerico()
    {
        _pausa = new DispatcherTimer { Interval = PausaAlEscribir };
        _pausa.Tick += (_, _) => AplicarLoEscrito();
        // En túnel y aunque otro ya lo haya atendido: hay que enterarse antes que la flecha y el cuadro de texto.
        AddHandler(PointerPressedEvent, AlPulsar, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Al soltar, en burbuja: la flecha da su último paso antes de que se avise del cambio.
        AddHandler(PointerReleasedEvent, (_, _) => AlSoltar(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => AlSoltar(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(TextInputEvent, (_, _) => _escribiendo = true, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, AlTeclear, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>Hay una flecha pulsada (para pruebas).</summary>
    internal bool Sosteniendo => _sosteniendo;

    /// <summary>Cuántos pasos da cada repetición según el tiempo que lleva pulsada la flecha.</summary>
    public static int Multiplicador(TimeSpan pulsada) => pulsada.TotalSeconds switch
    {
        < 1.5 => 1,
        < 3 => 2,
        < 4.5 => 5,
        _ => 10,
    };

    private void AlPulsar(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Visual v) return;
        var flecha = v as RepeatButton ?? v.FindAncestorOfType<RepeatButton>();
        if (flecha is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        flecha.Delay = EsperaRepeticion;
        flecha.Interval = IntervaloRepeticion;
        // Lo que se estuviera escribiendo se aplica antes de empezar a subir o bajar.
        AplicarLoEscrito();
        _sosteniendo = true;
        _inicioPulsacion = DateTime.UtcNow;
    }

    private void AlSoltar()
    {
        if (!_sosteniendo) return;
        _sosteniendo = false;
        if (!_hayCambioPendiente) return;
        _hayCambioPendiente = false;
        var antes = _valorAntesDePulsar;
        if (antes != Value) base.RaiseValueChangedEvent(antes, Value);
    }

    private void AlTeclear(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Back or Key.Delete:
                _escribiendo = true;
                break;
            case Key.V or Key.X or Key.Z or Key.Y when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                _escribiendo = true;
                break;
            case Key.Up or Key.Down:
                // Las flechas del teclado suben o bajan: primero se aplica lo escrito.
                AplicarLoEscrito();
                break;
        }
    }

    protected override void OnTextChanged(string? oldValue, string? newValue)
    {
        if (_escribiendo)
        {
            // No se aplica a cada tecla: se espera a que termine de escribir.
            _pausa.Stop();
            _pausa.Interval = PausaAlEscribir;
            _pausa.Start();
            return;
        }
        base.OnTextChanged(oldValue, newValue);
    }

    /// <summary>Aplica lo tecleado (Enter, salir del campo o pausa).</summary>
    private void AplicarLoEscrito()
    {
        _pausa.Stop();
        if (!_escribiendo) return;
        _escribiendo = false;
        base.OnTextChanged(null, Text);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { _pausa.Stop(); _escribiendo = false; }
        base.OnKeyDown(e);
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        _pausa.Stop();
        _escribiendo = false;
        base.OnLostFocus(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _pausa.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSpin(SpinEventArgs e)
    {
        var veces = _sosteniendo ? Multiplicador(DateTime.UtcNow - _inicioPulsacion) : 1;
        if (veces <= 1 || Value is not { } actual || IsReadOnly || !AllowSpin)
        {
            base.OnSpin(e);
            return;
        }
        // Paso grande, redondeado a un múltiplo del paso para que los números queden limpios.
        var paso = Increment * veces;
        var arriba = e.Direction == SpinDirection.Increase;
        var siguiente = arriba ? actual + paso : actual - paso;
        siguiente = Math.Round(siguiente / paso, MidpointRounding.AwayFromZero) * paso;
        if (arriba ? siguiente <= actual : siguiente >= actual) siguiente = arriba ? actual + paso : actual - paso;
        SetCurrentValue(ValueProperty, Math.Clamp(siguiente, Minimum, Maximum));
    }

    protected override void RaiseValueChangedEvent(decimal? oldValue, decimal? newValue)
    {
        if (_sosteniendo)
        {
            // Mientras la flecha sigue pulsada solo se ve el número; se avisa una vez al soltar.
            if (!_hayCambioPendiente) { _hayCambioPendiente = true; _valorAntesDePulsar = oldValue; }
            return;
        }
        base.RaiseValueChangedEvent(oldValue, newValue);
    }
}
