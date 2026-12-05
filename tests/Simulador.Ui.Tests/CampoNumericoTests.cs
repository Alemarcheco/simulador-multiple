using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Simulador.Ui.Tests;

public class CampoNumericoTests
{
    private static (Window, CampoNumerico, List<(decimal? Antes, decimal? Despues)>) Abrir(decimal valor = 10)
    {
        var campo = new CampoNumerico { Value = valor, Minimum = 0, Maximum = 100000, Increment = 1, FormatString = "0.##", Width = 200 };
        var avisos = new List<(decimal?, decimal?)>();
        campo.ValueChanged += (_, e) => avisos.Add((e.OldValue, e.NewValue));
        var ventana = new Window { Width = 400, Height = 200, Content = new StackPanel { Children = { campo, new Button { Content = "otro" } } } };
        ventana.Show();
        Dispatcher.UIThread.RunJobs();
        return (ventana, campo, avisos);
    }

    private static void Esperar(TimeSpan tiempo)
    {
        // Deja correr el bucle de la interfaz (con sus temporizadores) durante ese tiempo.
        var marco = new DispatcherFrame();
        DispatcherTimer.RunOnce(() => marco.Continue = false, tiempo);
        Dispatcher.UIThread.PushFrame(marco);
    }

    private static Point Centro(Window ventana, Visual v) =>
        v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), ventana)!.Value;

    [Fact]
    public void ElMultiplicadorCreceConElTiempoPulsado()
    {
        Assert.Equal(1, CampoNumerico.Multiplicador(TimeSpan.FromSeconds(0.5)));
        Assert.Equal(2, CampoNumerico.Multiplicador(TimeSpan.FromSeconds(2)));
        Assert.Equal(5, CampoNumerico.Multiplicador(TimeSpan.FromSeconds(4)));
        Assert.Equal(10, CampoNumerico.Multiplicador(TimeSpan.FromSeconds(6)));
    }

    [AvaloniaFact]
    public void LoEscritoNoSeAplicaHastaPulsarEnter()
    {
        var (ventana, campo, avisos) = Abrir();
        var texto = campo.GetVisualDescendants().OfType<TextBox>().First();
        texto.Focus();
        texto.SelectAll();
        ventana.KeyTextInput("2");
        ventana.KeyTextInput("5");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(10m, campo.Value);
        Assert.Empty(avisos);

        ventana.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(25m, campo.Value);
        Assert.Single(avisos);
    }

    [AvaloniaFact]
    public void LoEscritoSeAplicaTrasUnaPausa()
    {
        var antes = CampoNumerico.PausaAlEscribir;
        CampoNumerico.PausaAlEscribir = TimeSpan.FromMilliseconds(300);
        try
        {
            var (ventana, campo, avisos) = Abrir();
            var texto = campo.GetVisualDescendants().OfType<TextBox>().First();
            texto.Focus();
            texto.SelectAll();
            ventana.KeyTextInput("7");
            Esperar(TimeSpan.FromMilliseconds(100));
            Assert.Empty(avisos);
            Esperar(TimeSpan.FromMilliseconds(600));
            Assert.Equal(7m, campo.Value);
            Assert.Single(avisos);
        }
        finally
        {
            CampoNumerico.PausaAlEscribir = antes;
        }
    }

    [AvaloniaFact]
    public void MantenerLaFlechaSigueSubiendoYAvisaAlSoltar()
    {
        var (ventana, campo, avisos) = Abrir();
        var subir = campo.GetVisualDescendants().OfType<RepeatButton>().First(b => b.Name == "PART_IncreaseButton");
        var punto = Centro(ventana, subir);
        ventana.MouseDown(punto, MouseButton.Left);
        Esperar(TimeSpan.FromSeconds(2.5));
        Assert.True(campo.Sosteniendo);
        Assert.Empty(avisos);
        var mientras = campo.Value!.Value;
        Assert.True(mientras > 25, $"Tras 2,5 s pulsada solo llegó a {mientras}");

        ventana.MouseUp(punto, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(campo.Sosteniendo);
        Assert.True(avisos.Count == 1, string.Join(" | ", avisos));
        var aviso = avisos[0];
        Assert.Equal(10m, aviso.Antes);
        Assert.Equal(campo.Value, aviso.Despues);
    }

    [AvaloniaFact]
    public void UnClicSueltoSubeUnPaso()
    {
        var (ventana, campo, avisos) = Abrir();
        var bajar = campo.GetVisualDescendants().OfType<RepeatButton>().First(b => b.Name == "PART_DecreaseButton");
        var punto = Centro(ventana, bajar);
        ventana.MouseDown(punto, MouseButton.Left);
        ventana.MouseUp(punto, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(9m, campo.Value);
        Assert.Equal((10m, 9m), Assert.Single(avisos));
    }
}
