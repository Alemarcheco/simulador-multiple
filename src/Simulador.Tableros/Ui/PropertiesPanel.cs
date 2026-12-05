using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Simulador.Core.Editing;
using Simulador.Tableros.Model;
using Simulador.Ui;
using Simulador.Tableros.Rendering;

namespace Simulador.Tableros.Ui;

/// <summary>Propiedades de lo seleccionado (aparato, carril o canaleta) o, sin selección, de la envolvente.</summary>
internal sealed class PropertiesPanel : ScrollViewer
{
    private readonly StackPanel _stack = new() { Spacing = 6, Margin = new Thickness(10) };
    private bool _loading;
    private PanelDocument? _doc;
    private object? _item;
    private const int RotPreviewW = 230, RotPreviewH = 170;
    private readonly ModelPreview _rotPreview = new(RotPreviewW, RotPreviewH);

    /// <summary>Algo ha cambiado. El texto describe el cambio (para deshacer).</summary>
    public event Action<string>? Changed;
    /// <summary>Hay que volver a distribuir (cambio de tamaño de la envolvente).</summary>
    public event Action? ArrangeRequested;
    /// <summary>Se ha marcado o quitado el doble frente: hay que elegir armario y repartir de nuevo.</summary>
    public event Action? DoubleFrontChanged;
    /// <summary>Elegir el armario más pequeño de la marca en el que cabe todo y redistribuir.</summary>
    public event Action? SmallestOfBrandRequested;
    /// <summary>Cambiar el aparato por un modelo de la librería (null = abrir el buscador).</summary>
    public event Action<PanelDevice, CatalogItem?>? ReplaceRequested;

    /// <summary>Un accesorio ha cambiado de cara: hay que buscarle sitio en la nueva.</summary>
    public event Action<PanelDevice>? PlaceRequested;
    /// <summary>Este aparato es, en el plano, la designación dada (null = quitar el enlace).</summary>
    public event Action<PanelDevice, string?>? PlanLinkRequested;
    /// <summary>Pasar el aparato a la cara frontal (false) o trasera (true) del doble frente.</summary>
    public event Action<PanelDevice, bool>? FaceRequested;

    public PropertiesPanel()
    {
        Content = _stack;
    }

    public void Show(PanelDocument doc, object? item)
    {
        _loading = true;
        _doc = doc;
        _item = item;
        _stack.Children.Clear();
        switch (item)
        {
            case PanelDevice d: ShowDevice(doc, d); break;
            case DinRail r: ShowRail(r); break;
            case Duct k: ShowDuct(doc, k); break;
            default: ShowEnclosure(doc); break;
        }
        _loading = false;
    }

    private void Title(string text, string? sub = null)
    {
        _stack.Children.Add(new TextBlock { Text = text, FontWeight = FontWeight.Bold, FontSize = 15, TextWrapping = TextWrapping.Wrap });
        if (sub is not null) _stack.Children.Add(new TextBlock { Text = sub, Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap });
    }

    private void Label(string text) => _stack.Children.Add(new TextBlock { Text = text, FontSize = 12, Opacity = 0.8, Margin = new Thickness(0, 4, 0, 0) });

    private void Text(string label, string value, Action<string> set, string? watermark = null)
    {
        Label(label);
        var box = new TextBox { Text = value, Watermark = watermark };
        box.LostFocus += (_, _) =>
        {
            if (_loading || box.Text == value) return;
            value = box.Text ?? "";
            set(value);
            Changed?.Invoke(label);
        };
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus(); };
        _stack.Children.Add(box);
    }

    private void Number(string label, double value, double min, double max, Action<double> set, double step = 1, string format = "0.#", bool locked = false)
    {
        Label(label + (locked ? "  🔒" : ""));
        var n = new CampoNumerico { Value = (decimal)value, Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)step, FormatString = format, IsEnabled = !locked };
        n.ValueChanged += (_, e) =>
        {
            if (_loading || e.NewValue is not { } v) return;
            set((double)v);
            Changed?.Invoke(label);
        };
        _stack.Children.Add(n);
    }

    private void Check(string label, bool value, Action<bool> set, bool locked = false)
    {
        var c = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 4, 0, 0), IsEnabled = !locked };
        c.IsCheckedChanged += (_, _) =>
        {
            if (_loading) return;
            set(c.IsChecked == true);
            Changed?.Invoke(label);
        };
        _stack.Children.Add(c);
    }

    private void Combo(string label, string[] options, int index, Action<int> set, bool notify = true, bool locked = false)
    {
        Label(label + (locked ? "  🔒" : ""));
        var c = new ComboBox { ItemsSource = options, SelectedIndex = index, HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = !locked };
        c.SelectionChanged += (_, _) =>
        {
            if (_loading || c.SelectedIndex < 0) return;
            set(c.SelectedIndex);
            if (notify) Changed?.Invoke(label);
        };
        _stack.Children.Add(c);
    }

    /// <summary>Casillas «Bloquear posición» y «Bloquear tamaño» (lo mismo que el clic derecho).</summary>
    private void Locks(ILockable o)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
        foreach (var (text, size) in new[] { ("🔒 Bloquear posición", false), ("🔒 Bloquear tamaño", true) })
        {
            var c = new CheckBox { Content = text, IsChecked = size ? o.LockSize : o.LockPosition, Margin = new Thickness(0, 0, 12, 0) };
            ToolTip.SetTip(c, size ? "No deja cambiar su ancho, alto ni largo (ni cambiarlo por otro modelo)." : "No deja moverlo: ni arrastrando, ni con las flechas, ni aquí con X/Y.");
            c.IsCheckedChanged += (_, _) =>
            {
                if (_loading) return;
                if (size) o.LockSize = c.IsChecked == true; else o.LockPosition = c.IsChecked == true;
                Changed?.Invoke(c.IsChecked == true ? (size ? "Bloquear tamaño" : "Bloquear posición") : (size ? "Desbloquear tamaño" : "Desbloquear posición"));
            };
            row.Children.Add(c);
        }
        _stack.Children.Add(row);
    }

    private void ShowDevice(PanelDocument doc, PanelDevice d)
    {
        var model = DeviceLibrary.Get(d.Kind);
        Title(d.Tag, model.Name);
        if (d.Location != DeviceLocation.Field) Locks(d);
        Text("Designación", d.Tag, v => d.Tag = v.Trim());
        Text("Descripción", d.Description, v => d.Description = v);
        Text("Referencia del fabricante", d.Reference, v => d.Reference = v, "Marca y código de catálogo");
        // Enlace con el plano PDF: qué aparato del plano es este (toma su designación y le llegan sus hilos).
        if (doc.Plan is { } plan && d.Location != DeviceLocation.Field)
        {
            var planDevices = plan.Devices.OrderBy(p => PlanLinker.LinkedTo(doc, p.Tag) is null || PlanLinker.LinkedTo(doc, p.Tag) == d ? 0 : 1)
                .ThenBy(p => p.Tag, TagComparer.Instance).ToList();
            var options = planDevices.Select(p =>
            {
                var other = PlanLinker.LinkedTo(doc, p.Tag);
                var what = string.IsNullOrWhiteSpace(p.Description) ? DeviceLibrary.Get(p.Kind).Name : p.Description;
                return $"{p.Tag} · {what}{(other is not null && other != d ? $"  (ya es {other.Tag})" : "")}";
            }).Prepend("— Sin enlazar —").ToArray();
            var index = d.PlanTag is null ? 0 : planDevices.FindIndex(p => string.Equals(p.Tag, d.PlanTag, StringComparison.OrdinalIgnoreCase)) + 1;
            Combo($"En el plano «{plan.FileName}» es…", options, Math.Max(0, index),
                i => PlanLinkRequested?.Invoke(d, i == 0 ? null : planDevices[i - 1].Tag), notify: false);
            _stack.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
                Text = d.PlanTag is null
                    ? "Sin enlazar: elige qué aparato del plano es y tomará su designación, sus bornes y sus hilos (no se mueve ni cambia de modelo)."
                    : "Enlazado: le llegan los hilos del plano. Lo puedes mover o cambiar de modelo sin perder el enlace.",
            });
        }
        if (doc.Enclosure.DoubleFront && d.Location is DeviceLocation.Plate or DeviceLocation.Door)
            Combo("Cara del armario", ["Frontal", "Trasera"], d.Rear ? 1 : 0, i => FaceRequested?.Invoke(d, i == 1), notify: false);
        if (d.Location != DeviceLocation.Field)
        {
            var swap = new Button { Content = "🔍 Cambiar por otro de la librería…", Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = !d.LockSize };
            ToolTip.SetTip(swap, "Busca en todas las librerías (las de serie, las importadas .edz y STEP y las piezas escaneadas) el aparato que se usó de verdad. "
                                 + "Se queda en el mismo sitio, con la misma designación, bornes y cables. También con clic derecho o doble clic sobre el aparato.");
            swap.Click += (_, _) => ReplaceRequested?.Invoke(d, null);
            _stack.Children.Add(swap);
        }
        // Librería de fabricante: los modelos del mismo tipo (todos si el aparato es genérico).
        var items = ManufacturerCatalog.All.Where(i => d.Kind == "aparato" || i.Kind == d.Kind).ToList();
        if (items.Count > 0 && d.Location != DeviceLocation.Field)
        {
            var current = ManufacturerCatalog.Find(d.Reference);
            Combo("Modelo de la librería de fabricante", items.Select(i => i.Display).Prepend("— Genérico (medidas típicas) —").ToArray(),
                current is null ? 0 : items.IndexOf(current) + 1,
                i => { if (i > 0) ReplaceRequested?.Invoke(d, items[i - 1]); }, notify: false, locked: d.LockSize);
            if (current is not null)
                _stack.Children.Add(new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
                    Text = current.Source.StartsWith("Pieza escaneada", StringComparison.Ordinal) ? $"Medidas del escaneo ({current.Source})."
                        : current.Verified ? $"Medidas de la ficha del fabricante ({current.Source})." : "Medidas típicas: la ficha del fabricante no las da; compruébalas en su catálogo.",
                });
        }
        // Los accesorios de envolvente van en la puerta o en una cara; los aparatos, en la placa, la puerta o fuera.
        var places = DeviceLibrary.IsEnclosureAccessory(d.Kind)
            ? new[] { DeviceLocation.Door, DeviceLocation.Roof, DeviceLocation.Floor, DeviceLocation.LeftSide, DeviceLocation.RightSide, DeviceLocation.Plate }
            : [DeviceLocation.Plate, DeviceLocation.Door, DeviceLocation.Field];
        if (!places.Contains(d.Location)) places = [.. places, d.Location];
        Combo("Ubicación", places.Select(p => p.Name()).ToArray(), Array.IndexOf(places, d.Location), i =>
        {
            var before = d.Location;
            d.Location = places[i];
            if (before != d.Location && DeviceLibrary.IsEnclosureAccessory(d.Kind)) PlaceRequested?.Invoke(d);
        }, locked: d.LockPosition);
        if (d.Kind == "ventilador")
            Number("Caudal de aire (m³/h)", d.AirFlow, 0, 5000, v => d.AirFlow = v, 5);
        if (d.Location.IsWall())
            _stack.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
                Text = "X e Y se miden desde la esquina superior izquierda de la cara, tal como se ve en la pestaña «Techo, suelo y laterales».",
            });
        if (d.Location == DeviceLocation.Field)
        {
            _stack.Children.Add(new TextBlock { Text = "Va fuera del tablero: se conecta por la regleta y su cable de campo.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7 });
            return;
        }
        if (DeviceOrientation.CanRotate(d)) ShowRotation(d);
        Number("X (mm)", d.X, -2000, 4000, v => d.X = v, 1, locked: d.LockPosition);
        Number("Y (mm)", d.Y, -2000, 4000, v => d.Y = v, 1, locked: d.LockPosition);
        Number("Ancho (mm)", d.Width, 5, 2000, v => d.Width = v, 0.5, locked: d.LockSize);
        Number("Alto (mm)", d.Height, 5, 2000, v => d.Height = v, 1, locked: d.LockSize);
        Number("Fondo (mm)", d.Depth, 5, 1000, v => d.Depth = v, 1, locked: d.LockSize);
        Number("Calor disipado (W)", d.HeatW, 0, 5000, v => d.HeatW = v, 0.5);
        if (d.Location == DeviceLocation.Plate) Check("Se monta en carril DIN", d.OnRail, v => d.OnRail = v);
        if (d.Terminals.Count > 0)
        {
            Label("Bornes");
            var top = string.Join("  ", d.Terminals.Where(t => t.Side == TerminalSide.Top).Select(t => t.Label).Distinct());
            var bottom = string.Join("  ", d.Terminals.Where(t => t.Side == TerminalSide.Bottom).Select(t => t.Label).Distinct());
            _stack.Children.Add(new TextBlock { Text = $"Arriba: {top}\nAbajo: {bottom}", TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        }
        if (d.Accessories.Count > 0)
        {
            Label("Accesorios");
            _stack.Children.Add(new TextBlock { Text = string.Join("\n", d.Accessories), TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        }
    }

    /// <summary>Caras que el usuario puede poner contra la placa y el giro que lo consigue (X, Y, Z en grados).</summary>
    private static readonly (string Name, double X, double Y, double Z)[] BackFaces =
    [
        ("La de atrás (como viene)", 0, 0, 0),
        ("La de abajo", -90, 0, 0),
        ("La de arriba", 90, 0, 0),
        ("La de delante", 0, 0, 180),
        ("La izquierda", 0, 0, 90),
        ("La derecha", 0, 0, -90),
    ];

    /// <summary>
    /// Giro del modelo 3D: qué cara va contra la placa, giros de 90° por eje, ángulo libre y vista previa con la placa
    /// detrás. Al girar cambian ancho, alto y fondo a la medida del modelo girado.
    /// </summary>
    private void ShowRotation(PanelDevice d)
    {
        var header = new TextBlock { Text = "Giro del modelo 3D", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) };
        _stack.Children.Add(header);
        _stack.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
            Text = "Si el modelo del fabricante sale tumbado o de lado, gíralo hasta que la cara que va contra la placa quede detrás (la placa gris de la vista previa).",
        });

        var preview = new Image { Width = RotPreviewW, Height = RotPreviewH };
        _stack.Children.Add(new Border { Child = preview, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center });
        var key = $"{d.Reference}|{d.Location}|{d.RotX}|{d.RotY}|{d.RotZ}|{d.Width}|{d.Height}|{d.Depth}";
        _ = _rotPreview.ShowAsync(preview, key, () => PanelScene.Device(d, mountingSurface: true));

        void Apply(Action change, string what)
        {
            if (_loading) return;
            change();
            Changed?.Invoke(what);
            if (_doc is not null) Show(_doc, _item); // medidas y vista previa al día
        }

        int face = Array.FindIndex(BackFaces, f => Same(f.X, d.RotX) && Same(f.Y, d.RotY) && Same(f.Z, d.RotZ));
        var faces = BackFaces.Select(f => f.Name).ToList();
        if (face < 0) { faces.Add("Otro giro (ángulos de abajo)"); face = faces.Count - 1; }
        Label("¿Qué cara va contra la placa?");
        var faceBox = new ComboBox { ItemsSource = faces, SelectedIndex = face, HorizontalAlignment = HorizontalAlignment.Stretch };
        faceBox.SelectionChanged += (_, _) =>
        {
            var i = faceBox.SelectedIndex;
            if (i < 0 || i >= BackFaces.Length) return;
            var f = BackFaces[i];
            Apply(() => DeviceOrientation.Set(d, f.X, f.Y, f.Z), "Girar modelo 3D");
        };
        _stack.Children.Add(faceBox);

        Label("Girar 90° alrededor de cada eje");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        var axes = new (char Axis, string Name, string Tip)[]
        {
            ('X', "X", "Eje X: a lo ancho. Vuelca el aparato hacia delante o hacia atrás."),
            ('Y', "Y", "Eje Y: hacia fuera de la placa. Lo gira como una rueda, en el plano de la placa."),
            ('Z', "Z", "Eje Z: vertical. Lo gira de lado (la cara izquierda o derecha pasa atrás)."),
        };
        for (var r = 0; r < axes.Length; r++)
        {
            var (axis, name, tip) = axes[r];
            var lbl = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontWeight = FontWeight.SemiBold };
            ToolTip.SetTip(lbl, tip);
            Grid.SetRow(lbl, r);
            grid.Children.Add(lbl);
            foreach (var (col, deg, text) in new[] { (1, -90.0, "↺ −90°"), (2, 90.0, "↻ +90°") })
            {
                var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 4, 4) };
                ToolTip.SetTip(b, tip);
                b.Click += (_, _) => Apply(() => DeviceOrientation.Turn(d, axis, deg), $"Girar modelo 3D {deg:+0;-0}° en {axis}");
                Grid.SetRow(b, r);
                Grid.SetColumn(b, col);
                grid.Children.Add(b);
            }
        }
        _stack.Children.Add(grid);

        Label("Ángulo libre (grados, cualquier valor)");
        var free = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        var values = new[] { d.RotX, d.RotY, d.RotZ };
        for (var i = 0; i < 3; i++)
        {
            var k = i;
            var lbl = new TextBlock { Text = "XYZ"[i].ToString(), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4), FontWeight = FontWeight.SemiBold };
            Grid.SetRow(lbl, i);
            free.Children.Add(lbl);
            var n = new CampoNumerico
            {
                Value = (decimal)values[i], Minimum = -360, Maximum = 360, Increment = 5, FormatString = "0.#",
                Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            ToolTip.SetTip(n, $"Giro alrededor de {"XYZ"[i]}, en grados (p. ej. 45 o 12,5). Las flechas suman o restan 5°.");
            n.ValueChanged += (_, e) =>
            {
                if (_loading || e.NewValue is not { } v) return;
                var a = new[] { d.RotX, d.RotY, d.RotZ };
                a[k] = (double)v;
                Apply(() => DeviceOrientation.Set(d, a[0], a[1], a[2]), "Girar modelo 3D");
            };
            Grid.SetRow(n, i);
            Grid.SetColumn(n, 1);
            free.Children.Add(n);
        }
        _stack.Children.Add(free);

        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var reset = new Button { Content = "Como viene", Margin = new Thickness(0, 0, 4, 4), IsEnabled = d.IsRotated };
        ToolTip.SetTip(reset, "Quita el giro: el modelo como lo trae el fabricante, con las medidas de su ficha");
        reset.Click += (_, _) => Apply(() => DeviceOrientation.Set(d, 0, 0, 0), "Quitar giro del modelo 3D");
        buttons.Children.Add(reset);
        if (_doc is { } doc && !string.IsNullOrWhiteSpace(d.Reference))
        {
            var same = doc.Devices.Where(o => o != d && string.Equals(o.Reference, d.Reference, StringComparison.OrdinalIgnoreCase)).ToList();
            var all = new Button { Content = same.Count > 0 ? $"Igual en los otros {same.Count}" : "Recordar este giro", Margin = new Thickness(0, 0, 4, 4) };
            ToolTip.SetTip(all, (same.Count > 0 ? $"Pone este mismo giro a los otros {same.Count} aparatos {d.Reference} del tablero y " : "")
                                + $"lo recuerda: los {d.Reference} que pongas a partir de ahora (en este y en otros tableros) saldrán ya girados así.");
            all.Click += (_, _) => Apply(() =>
            {
                foreach (var o in same) DeviceOrientation.Set(o, d.RotX, d.RotY, d.RotZ);
                DeviceOrientation.Remember(d);
            }, same.Count > 0 ? $"Mismo giro en {same.Count + 1} aparatos {d.Reference}" : $"Giro recordado para {d.Reference}");
            buttons.Children.Add(all);
        }
        _stack.Children.Add(buttons);
        if (DeviceOrientation.Remembered(d.Reference) is { } rem)
            _stack.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
                Text = $"Giro recordado para {d.Reference}: X {rem.X:0.#}°, Y {rem.Y:0.#}°, Z {rem.Z:0.#}°.",
            });
    }

    private static bool Same(double a, double b) => Math.Abs(DeviceOrientation.Normalize(a) - DeviceOrientation.Normalize(b)) < 0.01;

    private void ShowRail(DinRail r)
    {
        Title("Carril DIN 35 mm", "Carril simétrico perforado de 35 × 7,5 mm.");
        Locks(r);
        Number("X (mm)", r.X, -500, 3000, v => r.X = v, 5, locked: r.LockPosition);
        Number("Y (mm)", r.Y, -500, 3000, v => r.Y = v, 5, locked: r.LockPosition);
        Number("Largo (mm)", r.Length, 20, 3000, v => r.Length = v, 5, locked: r.LockSize);
    }

    private void ShowDuct(PanelDocument doc, Duct k)
    {
        var model = k.Model;
        Title(DuctModel.StyleName(k.Style), (model is null ? "" : model.FullReference + " · ") + (k.Vertical ? "Vertical" : "Horizontal"));
        Locks(k);
        var models = DuctCatalog.All.ToList();
        Combo("Modelo de fabricante", models.Select(m => m.Display).Prepend("— Genérica gris (medidas típicas) —").ToArray(),
            model is null ? 0 : models.IndexOf(model) + 1,
            i =>
            {
                if (i > 0) models[i - 1].ApplyTo(k);
                else { k.Reference = null; k.Color = null; k.Style = DuctStyle.Ranurada; }
            }, locked: k.LockSize);
        if (model is not null)
            _stack.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
                Text = model.Verified ? $"Medidas de {model.Source}." : $"{model.Source}.",
            });
        Number("X (mm)", k.X, -500, 3000, v => k.X = v, 5, locked: k.LockPosition);
        Number("Y (mm)", k.Y, -500, 3000, v => k.Y = v, 5, locked: k.LockPosition);
        Number("Largo (mm)", k.Length, 20, 3000, v => k.Length = v, 5, locked: k.LockSize);
        if (model is null)
            Combo("Ancho × alto", DuctSizes.Select(s => $"{s.W:0} × {s.D:0} mm").ToArray(),
                Math.Max(0, Array.FindIndex(DuctSizes, s => s.W == k.Width && s.D == k.Depth)),
                i => (k.Width, k.Depth) = DuctSizes[i], locked: k.LockSize);
        Check("Vertical", k.Vertical, v => k.Vertical = v, locked: k.LockSize || k.LockPosition);
        DuctCorners(doc, k);
    }

    private static readonly CornerBody[] CornerChoices = [CornerBody.Diagonal, CornerBody.PasaHorizontal, CornerBody.PasaVertical];

    /// <summary>
    /// Esquinas de la canaleta con otras: corte de la canaleta (diagonal o recto, y cuál sigue) y de la tapa. Al
    /// cambiarlo se ajusta el largo de las dos canaletas.
    /// </summary>
    private void DuctCorners(PanelDocument doc, Duct k)
    {
        var corners = new[] { false, true }.Select(atEnd => DuctJoints.CornerAt(doc, k, atEnd)).OfType<DuctCorner>().ToList();
        _stack.Children.Add(new TextBlock { Text = "Esquinas", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 10, 0, 0) });
        if (corners.Count == 0)
            _stack.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7,
                Text = "Esta canaleta no se une en esquina con otra. Arrastra sus puntas (los cuadritos) hasta el borde de otra canaleta para formar una esquina.",
            });
        foreach (var c in corners)
        {
            var body = DuctJoints.BodyOf(c);
            var names = CornerChoices.Select(DuctJoints.BodyName).ToList();
            var index = Array.IndexOf(CornerChoices, body);
            if (index < 0) { names.Add(DuctJoints.BodyName(CornerBody.ComoEsta)); index = names.Count - 1; }
            var cover = DuctJoints.CoverDiagonal(c);
            Combo($"Esquina {c.Name}: corte de la canaleta", names.ToArray(), index,
                i => { if (i < CornerChoices.Length) DuctJoints.Apply(c, CornerChoices[i], cover); });
            Combo($"Esquina {c.Name}: corte de la tapa", ["En diagonal (inglete a 45°)", "Recto"], cover ? 0 : 1,
                i => DuctJoints.Apply(c, body, i == 0));
        }
        var all = DuctJoints.Corners(doc, k.Rear).ToList();
        if (all.Count > 1)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            void Add(string text, string tip, CornerBody b, bool coverDiagonal)
            {
                var btn = new Button { Content = text, Margin = new Thickness(0, 0, 6, 4) };
                ToolTip.SetTip(btn, tip);
                btn.Click += (_, _) =>
                {
                    foreach (var c in DuctJoints.Corners(doc, k.Rear).ToList()) DuctJoints.Apply(c, b, coverDiagonal);
                    Changed?.Invoke("Corte de todas las esquinas");
                };
                row.Children.Add(btn);
            }
            Add("Todas en diagonal", $"Las {all.Count} esquinas de esta cara: canaleta y tapa en diagonal (inglete a 45°).", CornerBody.Diagonal, true);
            Add("Todas rectas", $"Las {all.Count} esquinas de esta cara: corte recto, sigue la horizontal, tapa recta.", CornerBody.PasaHorizontal, false);
            _stack.Children.Add(row);
        }
    }

    public static readonly (double W, double D)[] DuctSizes = [(25, 40), (25, 60), (40, 40), (40, 60), (40, 80), (60, 60), (60, 80), (80, 80), (100, 80)];

    private void ShowEnclosure(PanelDocument doc)
    {
        var e = doc.Enclosure;
        Title("Envolvente", "Nada seleccionado: aquí cambias la caja o el armario. Haz clic en un aparato para ver los suyos.");
        Text("Nombre del tablero", doc.Name, v => doc.Name = v);
        // Librería de envolventes por fabricante: al elegir un modelo, la placa y la puerta toman sus medidas.
        var brands = EnclosureCatalog.Brands.Prepend("Genérico (medidas típicas)").ToArray();
        Combo("Fabricante del armario", brands, Math.Max(0, Array.IndexOf(brands, e.Brand ?? "")), i =>
        {
            if (i == 0) { e.ClearCatalog(); return; }
            // La marca nueva: el modelo más parecido a la medida actual (el usuario afina después en «Modelo»).
            var best = EnclosureCatalog.Candidates(brands[i], e.DoubleFront)
                .OrderBy(m => Math.Abs(m.Width - e.Width) + Math.Abs(m.Height - e.Height) + 0.5 * Math.Abs(m.Depth - e.Depth))
                .FirstOrDefault() ?? EnclosureCatalog.OfBrand(brands[i]).First();
            best.ApplyTo(e);
        });
        if (e.Brand is { } brand)
        {
            var series = EnclosureCatalog.OfBrand(brand).Select(m => m.Series).Distinct().ToArray();
            var current = e.Series is { } cs0 && series.Contains(cs0) ? cs0 : series[0];
            if (series.Length > 1)
                Combo("Serie", series, Array.IndexOf(series, current), i =>
                {
                    // Otra serie: su modelo más parecido a la medida actual.
                    EnclosureCatalog.OfBrand(brand).Where(m => m.Series == series[i])
                        .OrderBy(m => Math.Abs(m.Width - e.Width) + Math.Abs(m.Height - e.Height) + 0.5 * Math.Abs(m.Depth - e.Depth))
                        .First().ApplyTo(e);
                });
            var models = EnclosureCatalog.OfBrand(brand).Where(m => m.Series == current)
                .OrderBy(m => m.Height).ThenBy(m => m.Width).ThenBy(m => m.Depth).ToList();
            Combo("Modelo (alto × ancho × fondo, mm)", models.Select(m => m.Display).ToArray(),
                models.FindIndex(m => m.Reference == e.Reference), i => models[i].ApplyTo(e));
            if (e.CatalogModel is { } cm)
            {
                _stack.Children.Add(new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                    Text = $"{cm.Material}, {cm.Ip}, {(cm.Doors > 1 ? "2 puertas" : "1 puerta")}. Placa de montaje {cm.PlateWidth:0} × {cm.PlateHeight:0} mm (ancho × alto).\n{cm.Provenance}" +
                           (cm.FloorStanding ? "\nEl zócalo de 100 mm se pide aparte; se dibuja para ver el conjunto." : ""),
                });
                if (e.DoubleFront && !cm.FloorStanding)
                    _stack.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Brushes.OrangeRed, Text = "Este modelo es mural: el doble frente pide un armario de pie." });
            }
            var smallest = new Button { Content = "Elegir el más pequeño que sirva", Margin = new Thickness(0, 4, 0, 0) };
            ToolTip.SetTip(smallest, $"Prueba los modelos {brand} de menor a mayor y redistribuye los aparatos en el primero en que caben.");
            smallest.Click += (_, _) => SmallestOfBrandRequested?.Invoke();
            _stack.Children.Add(smallest);
        }
        Combo("Tipo", [Enclosure.KindName(EnclosureKind.MuralMetalico), Enclosure.KindName(EnclosureKind.ArmarioDePie), Enclosure.KindName(EnclosureKind.CajaPoliester)],
            (int)e.Kind, i => e.Kind = (EnclosureKind)i);
        var sizes = e.DoubleFront ? AutoLayout.DoubleFrontSizes : AutoLayout.StandardSizes;
        Combo("Medida genérica (an × al × f)", sizes.Select(s => $"{s.W:0} × {s.H:0} × {s.D:0} mm").Prepend(e.Brand is null ? "A medida" : "Del catálogo").ToArray(),
            e.Brand is null ? Array.FindIndex(sizes, s => s.W == e.Width && s.H == e.Height && s.D == e.Depth) + 1 : 0,
            i =>
            {
                if (i == 0) return;
                (e.Width, e.Height, e.Depth) = sizes[i - 1];
                e.ClearCatalog();
            });
        var df = new CheckBox { Content = "Doble frente (placa y puerta delante y detrás)", IsChecked = e.DoubleFront, Margin = new Thickness(0, 4, 0, 0) };
        ToolTip.SetTip(df, "Armario de pie con dos placas espalda con espalda, cada una con su puerta. Al marcarlo se elige armario y se reparten los aparatos entre las dos caras.");
        df.IsCheckedChanged += (_, _) =>
        {
            if (_loading) return;
            e.DoubleFront = df.IsChecked == true;
            DoubleFrontChanged?.Invoke();
        };
        _stack.Children.Add(df);
        // Cambiar una medida a mano deja la envolvente «a medida» (ya no es el modelo del catálogo).
        Number("Ancho (mm)", e.Width, 150, 3000, v => { if (v != e.Width) { e.Width = v; e.ClearCatalog(); } }, 50);
        Number("Alto (mm)", e.Height, 150, 2400, v => { if (v != e.Height) { e.Height = v; e.ClearCatalog(); } }, 50);
        Number("Fondo (mm)", e.Depth, 80, 800, v => { if (v != e.Depth) { e.Depth = v; e.ClearCatalog(); } }, 50);
        Text("Grado de protección", e.Ip, v => e.Ip = v);
        var arrange = new Button { Content = "Redistribuir en esta medida", Margin = new Thickness(0, 6, 0, 0) };
        arrange.Click += (_, _) => ArrangeRequested?.Invoke();
        _stack.Children.Add(arrange);

        _stack.Children.Add(new TextBlock { Text = "Cableado", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 12, 0, 0) });
        Number("Reserva de cable en cada conexión (mm, 0 = sin)", doc.WireReserve, 0, 500, v => doc.WireReserve = v, 10);
        _stack.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7,
            Text = "Una U dentro de la canaleta en cada conexión: el hilo entra, sigue un poco al revés de su camino y regresa. Se dibuja en la placa y en 3D y se suma al largo de cada hilo.",
        });
        Combo("Calibres en", ["mm² (IEC)", "AWG / kcmil"], (int)doc.GaugeUnit, i =>
        {
            var unit = (GaugeUnit)i;
            if (unit == doc.GaugeUnit) return;
            doc.GaugeUnit = unit;
            // Los calibres ya fijados pasan al de la otra tabla que los cubre (igual o mayor).
            foreach (var k in doc.SectionByKind.Keys.ToList()) doc.SectionByKind[k] = WireGauge.AtLeast(doc.SectionByKind[k], unit).Mm2;
            foreach (var k in doc.SectionByWire.Keys.ToList()) doc.SectionByWire[k] = WireGauge.AtLeast(doc.SectionByWire[k], unit).Mm2;
        });
        Combo("Terminales en los bornes", ["Punteras (dobles si van dos hilos)", "Terminales de horquilla preaislados", "Terminales de ojal preaislados"],
            (int)doc.TerminalStyle, i => doc.TerminalStyle = (TerminalStyle)i);
        var gauges = WireGauge.For(doc.GaugeUnit);
        foreach (var kind in new[] { WireKind.Potencia, WireKind.Neutro, WireKind.Tierra, WireKind.Mando, WireKind.MandoDc })
        {
            var fixedMm2 = doc.SectionByKind.GetValueOrDefault(kind);
            var index = fixedMm2 > 0 ? Array.IndexOf(gauges, WireGauge.Nearest(fixedMm2, doc.GaugeUnit)) + 1 : 0;
            var k = kind;
            Combo($"Calibre de {Reports.KindName(kind)}", gauges.Select(g => g.Label).Prepend("Automático (según el esquema)").ToArray(), index, i =>
            {
                if (i == 0) doc.SectionByKind.Remove(k);
                else doc.SectionByKind[k] = gauges[i - 1].Mm2;
            });
        }
        _stack.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7,
            Text = "El calibre que elija aquí vale para todos los hilos de ese tipo. Para un potencial concreto (un número de hilo), fíjelo en la pestaña Cableado. Los metros por calibre y los terminales de cada calibre salen en Materiales.",
        });

        _stack.Children.Add(new TextBlock { Text = "Temperatura", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 12, 0, 0) });
        Number("Temperatura ambiente (°C)", e.AmbientC, -20, 60, v => e.AmbientC = v);
        Number("Máxima dentro (°C)", e.MaxInsideC, 20, 70, v => e.MaxInsideC = v);
        var placedFans = doc.Devices.Where(x => x.AirFlow > 0 && x.Location != DeviceLocation.Field).ToList();
        if (placedFans.Count > 0)
            _stack.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 0),
                Text = $"Ventilación forzada: {doc.FanFlow:0} m³/h de {string.Join(", ", placedFans.Select(f => f.Tag))}.",
            });
        else
            Number("Ventilador con filtro (m³/h, 0 = sin)", e.FanFlow, 0, 2000, v => e.FanFlow = v, 5);
        Check("Apoyado contra la pared (la espalda no disipa)", e.AgainstWall, v => e.AgainstWall = v);
        var th = PanelChecks.Thermal(doc);
        _stack.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 6, 0, 0),
            Text = $"Pérdidas: {th.PowerW:0} W · superficie eficaz {th.SurfaceM2:0.00} m²\nCalentamiento: +{th.RiseK:0.0} K → {th.InsideC:0.0} °C dentro" +
                   (th.InsideC > e.MaxInsideC && double.IsFinite(th.FanNeededM3h) ? $"\nHace falta ventilación de ≥ {Math.Ceiling(th.FanNeededM3h):0} m³/h." : ""),
        });
    }
}
