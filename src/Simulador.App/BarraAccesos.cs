using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Simulador.Core.Modules;

namespace Simulador.App;

/// <summary>
/// Barra de accesos rápidos con iconos (Nuevo, Abrir, Guardar, Guardar como, Deshacer, Rehacer, Cortar, Copiar,
/// Pegar, Borrar) junto a los menús de arriba. Cada botón hace la orden del simulador visible que lleva la misma
/// <see cref="QuickAction"/>; si la pestaña no la tiene, el botón sale apagado. Cortar, Copiar, Pegar, Deshacer y
/// Rehacer funcionan también en cualquier cuadro de texto (código de Arduino, texto estructurado del PLC…).
/// También hace que los atajos de teclado (Ctrl+N, Ctrl+O, Ctrl+S…) sirvan en todas las pestañas.
/// </summary>
public sealed class BarraAccesos : StackPanel
{
    private readonly Func<Control?> _activeView;
    private readonly Dictionary<QuickAction, Button> _buttons = [];
    private Dictionary<QuickAction, MenuCommand> _commands = [];
    private bool _refreshQueued;

    public BarraAccesos(Func<Control?> activeView)
    {
        _activeView = activeView;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Left;
        Spacing = 1;
        Margin = new Thickness(6, 0, 0, 0);
        Classes.Add("accesos");

        Children.Add(Separador());
        foreach (var action in QuickActions.All)
        {
            if (action is QuickAction.Undo or QuickAction.Cut) Children.Add(Separador());
            var button = new Button
            {
                Content = Icono(action),
                // Sin coger el foco: así Copiar o Pegar actúan sobre el cuadro de texto o el dibujo donde estabas.
                Focusable = false,
                Tag = action,
            };
            button.Classes.Add("acceso");
            ToolTip.SetShowOnDisabled(button, true);
            button.Click += (_, _) => { Run(action); Refresh(); };
            _buttons[action] = button;
            Children.Add(button);
        }
        Refresh();
    }

    /// <summary>Vuelve a mirar qué botones se pueden usar (al cambiar de pestaña, al hacer clic, al escribir…).</summary>
    public void Refresh()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshQueued = false;
            Update();
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Atajos de teclado: si nadie ha usado ya la tecla (el dibujo, un cuadro de texto…), hace la orden del
    /// botón con ese atajo. Supr se queda en manos de cada simulador, para no borrar nada sin querer.
    /// </summary>
    public bool TryShortcut(KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers == KeyModifiers.None) return false;
        foreach (var action in QuickActions.All)
        {
            if (action == QuickAction.Delete || QuickActions.Shortcut(action) is not { } text) continue;
            if (!KeyGesture.Parse(text).Matches(e)) continue;
            Update();
            if (!_buttons[action].IsEnabled) return false;
            Run(action);
            Refresh();
            return true;
        }
        return false;
    }

    private void Update()
    {
        _commands = [];
        foreach (var c in BarraMenus.Collect(_activeView()))
            if (c.Quick != QuickAction.None && c.Run is not null && !_commands.ContainsKey(c.Quick))
                _commands[c.Quick] = c;

        // "Guardar…" que siempre pregunta el nombre (PLC, Arduino, Diseño 3D) sirve también de "Guardar como".
        if (!_commands.ContainsKey(QuickAction.SaveAs) && _commands.TryGetValue(QuickAction.Save, out var save) && save.Header.EndsWith('…'))
            _commands[QuickAction.SaveAs] = save;

        var text = FocusedText();
        foreach (var (action, button) in _buttons)
        {
            bool viaText = TextCan(text, action);
            _commands.TryGetValue(action, out var command);
            bool viaCommand = command is not null && Enabled(command);
            button.IsEnabled = viaText || viaCommand;
            ToolTip.SetTip(button, Tip(action, viaText ? null : command, button.IsEnabled, command is not null || text is not null));
        }
    }

    private void Run(QuickAction action)
    {
        var text = FocusedText();
        if (TextCan(text, action))
        {
            switch (action)
            {
                case QuickAction.Cut: text!.Cut(); break;
                case QuickAction.Copy: text!.Copy(); break;
                case QuickAction.Paste: text!.Paste(); break;
                case QuickAction.Undo: text!.Undo(); break;
                case QuickAction.Redo: text!.Redo(); break;
                case QuickAction.Delete: text!.SelectedText = ""; break;
            }
            return;
        }
        if (_commands.TryGetValue(action, out var command) && Enabled(command))
        {
            try { command.Run?.Invoke(); }
            catch { /* una orden con fallos no debe cerrar el programa */ }
        }
    }

    private static bool Enabled(MenuCommand c)
    {
        try { return c.IsEnabled?.Invoke() ?? true; }
        catch { return false; }
    }

    private TextBox? FocusedText() =>
        TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as TextBox;

    /// <summary>¿Lo hace el cuadro de texto donde está el cursor? (si no puede, pasa al simulador).</summary>
    private static bool TextCan(TextBox? t, QuickAction action) => t is not null && action switch
    {
        QuickAction.Cut => t.CanCut,
        QuickAction.Copy => t.CanCopy,
        QuickAction.Paste => t.CanPaste,
        QuickAction.Undo => t.CanUndo,
        QuickAction.Redo => t.CanRedo,
        QuickAction.Delete => !t.IsReadOnly && !string.IsNullOrEmpty(t.SelectedText),
        _ => false,
    };

    private static Control Tip(QuickAction action, MenuCommand? command, bool enabled, bool exists)
    {
        var shortcut = QuickActions.Shortcut(action);
        var panel = new StackPanel { Spacing = 2, MaxWidth = 320 };
        panel.Children.Add(new TextBlock
        {
            Text = shortcut is null ? QuickActions.Name(action) : $"{QuickActions.Name(action)}  ({shortcut})",
            FontWeight = FontWeight.SemiBold,
        });
        panel.Children.Add(new TextBlock { Text = QuickActions.Description(action), TextWrapping = TextWrapping.Wrap });
        if (!enabled)
        {
            panel.Children.Add(new TextBlock
            {
                Text = exists
                    ? action switch
                    {
                        QuickAction.Undo => "Ahora no hay nada que deshacer.",
                        QuickAction.Redo => "Ahora no hay nada que rehacer.",
                        QuickAction.Paste => "Todavía no has copiado nada.",
                        _ => "Primero selecciona algo.",
                    }
                    : "Esta pestaña no tiene esta orden.",
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        else if (command is not null)
        {
            var header = command.Header.TrimEnd('…', '.', ' ');
            if (!string.Equals(header, QuickActions.Name(action), StringComparison.OrdinalIgnoreCase))
                panel.Children.Add(new TextBlock { Text = "En esta pestaña: " + header, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        }
        return panel;
    }

    private static Control Separador() => new Border
    {
        Width = 1,
        Height = 18,
        Margin = new Thickness(5, 0),
        Background = new SolidColorBrush(Color.Parse("#34456A")),
        VerticalAlignment = VerticalAlignment.Center,
    };

    // Iconos de trazo dibujados en una cuadrícula de 24×24 (propios del programa).
    private static string Trazo(QuickAction action) => action switch
    {
        // Hoja con la esquina doblada y un "+"
        QuickAction.New => "M13 3 H6 V21 H18 V8 Z M13 3 V8 H18 M12 11 V17 M9 14 H15",
        // Carpeta abierta
        QuickAction.Open => "M3 19 V5 H9 L11 7 H18 V10 M3 19 L6 10 H21 L18 19 Z",
        // Disquete
        QuickAction.Save => "M5 4 H16 L20 8 V20 H5 Z M8 4 V9 H15 V4 M8 20 V14 H17 V20",
        // Disquete con lápiz
        QuickAction.SaveAs => "M11 20 H4 V4 H14 L17 7 V10 M7 4 V8 H13 V4 M7 20 V14 H11 M13 21 V18.5 L19.5 12 L22 14.5 L15.5 21 Z",
        // Flecha curva hacia atrás
        QuickAction.Undo => "M8 13 L4 9 L8 5 M4 9 H15 A5 5 0 0 1 15 19 H10",
        // Flecha curva hacia delante
        QuickAction.Redo => "M16 13 L20 9 L16 5 M20 9 H9 A5 5 0 0 0 9 19 H14",
        // Tijeras
        QuickAction.Cut => "M3 18 A3 3 0 1 0 9 18 A3 3 0 1 0 3 18 M15 18 A3 3 0 1 0 21 18 A3 3 0 1 0 15 18 M8.2 15.8 L18 3 M15.8 15.8 L6 3",
        // Dos hojas
        QuickAction.Copy => "M9 8 H20 V21 H9 Z M15 8 V3 H4 V16 H9",
        // Portapapeles
        QuickAction.Paste => "M9 5 H5 V21 H19 V5 H15 M9 3 H15 V7 H9 Z M8 12 H16 M8 16 H13",
        // Papelera
        QuickAction.Delete => "M4 7 H20 M9 7 V4 H15 V7 M6 7 L7 21 H17 L18 7 M10 11 V17 M14 11 V17",
        _ => "",
    };

    private static Control Icono(QuickAction action) => new Viewbox
    {
        Width = 18,
        Height = 18,
        Child = new Canvas
        {
            Width = 24,
            Height = 24,
            Children =
            {
                new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse(Trazo(action)),
                    StrokeThickness = 1.7,
                    StrokeLineCap = PenLineCap.Round,
                    StrokeJoin = PenLineJoin.Round,
                    Classes = { "icono" },
                },
            },
        },
    };
}
