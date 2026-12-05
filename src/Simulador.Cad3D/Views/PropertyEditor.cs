using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Simulador.Cad3D.Geometry;
using Simulador.Cad3D.Geometry.Model;
using Simulador.Ui;

namespace Simulador.Cad3D.Views;

/// <summary>Panel de propiedades: genera los campos de la pieza u operación seleccionada.</summary>
internal sealed class PropertyEditor : ScrollViewer
{
    private readonly StackPanel _stack = new() { Spacing = 6, Margin = new Thickness(8) };

    /// <summary>Se lanza cuando el usuario cambia un valor.</summary>
    public event Action? Changed;

    /// <summary>Paso de las flechas de posición (mm): el de la rejilla del plano de trabajo.</summary>
    public double PositionStep { get; set; } = 10;

    /// <summary>Se lanza cuando cambia el nombre (para refrescar las listas).</summary>
    public event Action? Renamed;

    /// <summary>Se lanza cuando hay que volver a generar el panel (p. ej. el perfil cambió desde el editor de bocetos).</summary>
    public event Action? Refresh;

    public PropertyEditor()
    {
        Content = _stack;
        ShowNothing();
    }

    public void ShowNothing()
    {
        _stack.Children.Clear();
        _stack.Children.Add(new TextBlock { Text = "Selecciona una pieza u operación.", Opacity = 0.7, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
    }

    public void ShowPart(Part part)
    {
        _stack.Children.Clear();
        Header("Pieza");
        Text("Nombre", part.Name, v => { part.Name = v; Renamed?.Invoke(); });
        Text("Color (#RRGGBB)", part.Color, v => { if (TryColor(v)) { part.Color = v; Changed?.Invoke(); } });
        Check("Visible", part.Visible, v => { part.Visible = v; Changed?.Invoke(); });
        if (part.Features.Any(f => f is ScanFeature))
            Check("Ver los colores del escaneo", part.ShowScanColors, v => { part.ShowScanColors = v; Changed?.Invoke(); });
        _stack.Children.Add(new TextBlock
        {
            Text = "Cada pieza se exporta como un objeto separado en 3MF; en STL se juntan todas las visibles.",
            Opacity = 0.6, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 12,
        });
    }

    public void ShowFeature(Feature f)
    {
        _stack.Children.Clear();
        Header(f.KindName);
        Text("Nombre", f.Name, v => { f.Name = v; Renamed?.Invoke(); });

        bool modifier = f is ModifierFeature or PatternFeature;
        if (f is PatternFeature)
        {
            _stack.Children.Add(new TextBlock
            {
                Text = "Copia las últimas operaciones de la pieza (por ejemplo un agujero y su avellanado). Cada copia suma o resta igual que el original, que cuenta como la primera. En una rejilla las filas van en el eje siguiente (X → Y, Y → Z, Z → X); el círculo gira alrededor del eje Z.",
                Opacity = 0.6, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        }
        else if (!modifier)
        {
            var mode = new ComboBox { ItemsSource = new[] { "Sólido (añade)", "Hueco (resta)", "Intersección" }, SelectedIndex = (int)f.Mode, HorizontalAlignment = HorizontalAlignment.Stretch };
            mode.SelectionChanged += (_, _) => { f.Mode = (CombineMode)Math.Max(0, mode.SelectedIndex); Renamed?.Invoke(); Changed?.Invoke(); };
            Row("Modo", mode);
        }
        else
        {
            _stack.Children.Add(new TextBlock
            {
                Text = f is ModifierFeature { NeedsExactKernel: true }
                    ? "Se aplica a todo lo construido antes en esta pieza. Necesita el motor exacto (OpenCASCADE)."
                    : "Se aplica a todo lo construido antes en esta pieza.",
                Opacity = 0.6, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        }
        Check("Activa", f.Enabled, v => { f.Enabled = v; Renamed?.Invoke(); Changed?.Invoke(); });

        Header("Medidas (mm)");
        foreach (var prop in f.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetCustomAttribute<ParamAttribute>() is not { } param || !prop.CanWrite) continue;
            if (prop.PropertyType == typeof(bool))
            {
                Check(param.Label, (bool)prop.GetValue(f)!, v => { prop.SetValue(f, v); Changed?.Invoke(); });
                continue;
            }
            bool isInt = prop.PropertyType == typeof(int);
            double value = Convert.ToDouble(prop.GetValue(f), CultureInfo.InvariantCulture);
            Number(param.Label, value, param.Min, param.Max, isInt ? 1 : param.Step, isInt, v =>
            {
                prop.SetValue(f, isInt ? (object)(int)Math.Round(v) : v);
                Changed?.Invoke();
            });
        }

        // Listas de opciones (todas las propiedades enumeradas salvo el modo, que ya está arriba).
        foreach (var prop in f.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.PropertyType.IsEnum && p.PropertyType != typeof(CombineMode) && p.CanWrite))
        {
            var values = Enum.GetValues(prop.PropertyType);
            var names = Enum.GetNames(prop.PropertyType);
            var combo = new ComboBox { ItemsSource = names.Select(EnumText).ToList(), SelectedIndex = Array.IndexOf(values, prop.GetValue(f)), HorizontalAlignment = HorizontalAlignment.Stretch };
            combo.SelectionChanged += (_, _) => { prop.SetValue(f, values.GetValue(Math.Max(0, combo.SelectedIndex))); Changed?.Invoke(); };
            Row(EnumLabel(prop.Name), combo);
        }

        if (f is TextFeature tf)
        {
            var text = new TextBox { Text = tf.Text };
            text.LostFocus += (_, _) => { if (text.Text != tf.Text) { tf.Text = text.Text ?? ""; Changed?.Invoke(); } };
            text.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { tf.Text = text.Text ?? ""; Changed?.Invoke(); } };
            Row("Texto", text);
            var families = SkiaSharp.SKFontManager.Default.FontFamilies.Distinct().OrderBy(n => n).ToList();
            if (!families.Contains(tf.FontFamily)) families.Insert(0, tf.FontFamily);
            var font = new ComboBox { ItemsSource = families, SelectedItem = tf.FontFamily, HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 400 };
            font.SelectionChanged += (_, _) => { if (font.SelectedItem is string name && name != tf.FontFamily) { tf.FontFamily = name; Changed?.Invoke(); } };
            Row("Fuente", font);
            Check("Negrita", tf.Bold, v => { tf.Bold = v; Changed?.Invoke(); });
            _stack.Children.Add(new TextBlock
            {
                Text = "Modo Sólido: letras en relieve. Modo Hueco: letras grabadas (coloca el texto hundido en la cara con la posición Z). Para imprimir, usa letras de 5 mm o más y grosor de 0,6 mm o más.",
                Opacity = 0.6, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        }

        if (f is ExtrudeFeature ex)
            ProfileEditor("Perfil (x,y; x,y; …)", ex.Profile, ex.Bulges, ex.Constraints, (pts, bl, rules) => { ex.Profile = pts; ex.Bulges = bl; ex.Constraints = rules; }, revolve: false);
        if (f is RevolveFeature rev)
            ProfileEditor("Perfil (radio,altura; …)", rev.Profile, rev.Bulges, rev.Constraints, (pts, bl, rules) => { rev.Profile = pts; rev.Bulges = bl; rev.Constraints = rules; }, revolve: true);
        if (f is ScanFeature scan)
        {
            var path = new TextBox { Text = scan.FilePath, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            path.LostFocus += (_, _) => { if (path.Text != scan.FilePath) { scan.FilePath = path.Text ?? ""; Changed?.Invoke(); } };
            Row("Archivo del escaneo", path);
            if (scan.CachedReport() is { Length: > 0 } report)
                _stack.Children.Add(new TextBlock { Text = report, FontSize = 12, Opacity = 0.8, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            _stack.Children.Add(new TextBlock
            {
                Text = "Arreglos en orden: pasar a mm, quitar trozos sueltos, enderezar, cortar la base, simplificar, tapar agujeros, suavizar y poner a la medida real. " +
                       "Para quitar la mesa o el suelo que salió en el escaneo, sube «Cortar la base». Gira la pieza con «Rotación» si quedó tumbada. " +
                       "Para usarla en un tablero: Archivo › Guardar como aparato de tablero…",
                Opacity = 0.6, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        }
        if (f is StepImportFeature step)
        {
            var path = new TextBox { Text = step.FilePath, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            path.LostFocus += (_, _) => { step.FilePath = path.Text ?? ""; Changed?.Invoke(); };
            Row("Archivo STEP", path);
        }

        if (modifier) return;
        Header("Posición (mm)");
        VecEditor(f.Position, v => { f.Position = v; Changed?.Invoke(); }, PositionStep);
        Header("Rotación (grados)");
        VecEditor(f.Rotation, v => { f.Rotation = v; Changed?.Invoke(); }, 15);
    }

    private void ProfileEditor(string label, List<Vec2> profile, List<double> bulges, List<SketchConstraint> rules, Action<List<Vec2>, List<double>, List<SketchConstraint>> set, bool revolve)
    {
        var sketch = new Button { Content = "Editar boceto…", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        sketch.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is not Window owner) return;
            var result = await new SketchDialog(profile, bulges, revolve, rules).ShowDialog<SketchResult?>(owner);
            if (result is null) return;
            set(result.Points, result.Bulges, result.Constraints);
            Changed?.Invoke();
            Refresh?.Invoke();
        };
        _stack.Children.Add(sketch);

        var box = new TextBox
        {
            Text = string.Join("; ", profile.Select(p => FormattableString.Invariant($"{p.X:0.###},{p.Y:0.###}"))),
            AcceptsReturn = false,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        var error = new TextBlock { Foreground = Avalonia.Media.Brushes.OrangeRed, FontSize = 12 };
        box.LostFocus += (_, _) =>
        {
            if (TryParseProfile(box.Text ?? "", out var pts))
            {
                // Si cambia el número de puntos, los arcos ya no corresponden a los mismos tramos.
                bool same = pts.Count == profile.Count;
                set(pts, same ? bulges : new List<double>(), same ? rules : new List<SketchConstraint>());
                error.Text = "";
                Changed?.Invoke();
            }
            else error.Text = "Formato: x,y; x,y; x,y (al menos 3 puntos).";
        };
        Row(label, box);
        int arcs = bulges.Count(b => Math.Abs(b) > 1e-9);
        if (arcs > 0)
            _stack.Children.Add(new TextBlock
            {
                Text = $"El perfil tiene {arcs} tramo(s) en arco: aquí solo se ven sus puntos; edítalos con «Editar boceto…».",
                FontSize = 11, Opacity = 0.7, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        _stack.Children.Add(error);
    }

    /// <summary>Texto con tildes para los valores de las listas.</summary>
    private static string EnumText(string name) => name switch
    {
        "Automatico" => "Automático",
        "Centimetros" => "Centímetros",
        "Milimetros" => "Milímetros",
        "Pequenos" => "Solo los pequeños",
        "Todos" => "Todos (pieza cerrada)",
        "Ninguno" => "Ninguno",
        "Y" => "Y (apps del móvil)",
        "Z" => "Z (programas CAD)",
        _ => name,
    };

    private static string EnumLabel(string property) => property switch
    {
        "Units" => "Unidades del archivo",
        "Up" => "Eje hacia arriba en el archivo",
        "Holes" => "Tapar agujeros",
        "Edges" => "Aristas",
        "Kind" => "Tipo de repetición",
        "Direction" => "Dirección (fila / columnas)",
        "Normal" => "Espejo perpendicular al eje",
        "Align" => "Alineación",
        _ => property,
    };

    private void VecEditor(Vec3 initial, Action<Vec3> set, double step)
    {
        var current = initial;
        Number("X", initial.X, double.MinValue, double.MaxValue, step, false, v => { current = current with { X = v }; set(current); });
        Number("Y", initial.Y, double.MinValue, double.MaxValue, step, false, v => { current = current with { Y = v }; set(current); });
        Number("Z", initial.Z, double.MinValue, double.MaxValue, step, false, v => { current = current with { Z = v }; set(current); });
    }

    private void Header(string text) =>
        _stack.Children.Add(new TextBlock { Text = text, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) });

    private void Row(string label, Control editor)
    {
        _stack.Children.Add(new TextBlock { Text = label, FontSize = 12, Opacity = 0.8 });
        _stack.Children.Add(editor);
    }

    private void Text(string label, string value, Action<string> set)
    {
        var box = new TextBox { Text = value };
        box.TextChanged += (_, _) => set(box.Text ?? "");
        Row(label, box);
    }

    private void Check(string label, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = label, IsChecked = value };
        cb.IsCheckedChanged += (_, _) => set(cb.IsChecked == true);
        _stack.Children.Add(cb);
    }

    private void Number(string label, double value, double min, double max, double step, bool integer, Action<double> set)
    {
        static decimal Clamp(double v) => (decimal)Math.Clamp(v, -1e9, 1e9);
        var nud = new CampoNumerico
        {
            Value = Clamp(value),
            Minimum = Clamp(min),
            Maximum = Clamp(max),
            Increment = (decimal)step,
            FormatString = integer ? "0" : "0.###",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        nud.ValueChanged += (_, e) => { if (e.NewValue is { } v) set((double)v); };
        Row(label, nud);
    }

    private static bool TryColor(string v) =>
        v.Length == 7 && v[0] == '#' && int.TryParse(v.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);

    internal static bool TryParseProfile(string text, out List<Vec2> points)
    {
        points = new List<Vec2>();
        foreach (var chunk in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var xy = chunk.Split(',', StringSplitOptions.TrimEntries);
            if (xy.Length != 2
                || !double.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                || !double.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                return false;
            points.Add(new Vec2(x, y));
        }
        return points.Count >= 3;
    }
}
