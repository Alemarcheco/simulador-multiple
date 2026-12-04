namespace Simulador.Cad3D.Geometry.Model;

/// <summary>
/// Plano de trabajo (el «tablero» de fondo): medida, paso de la rejilla y si crece solo cuando la pieza no cabe.
/// Está centrado en el origen, sobre Z = 0. Todo en mm.
/// </summary>
public sealed class Workplane
{
    /// <summary>Ancho (X) en mm.</summary>
    public double Width { get; set; } = 220;
    /// <summary>Fondo (Y) en mm.</summary>
    public double Depth { get; set; } = 220;
    /// <summary>Lado de cada cuadro de la rejilla en mm.</summary>
    public double GridStep { get; set; } = 10;
    /// <summary>Agrandar el plano (no la pieza) si lo que se dibuja no cabe.</summary>
    public bool AutoGrow { get; set; } = true;
    /// <summary>Nombre de la medida elegida en la lista (cama de impresora, hoja…), o vacío si es a medida.</summary>
    public string Preset { get; set; } = "Cama de impresora 220 × 220 mm";

    public Workplane Clone() => (Workplane)MemberwiseClone();

    /// <summary>Medidas ya hechas: camas de impresoras 3D habituales y hojas de papel.</summary>
    public static readonly IReadOnlyList<(string Name, double Width, double Depth)> Presets =
    [
        ("Cama de impresora 220 × 220 mm", 220, 220),
        ("Cama de impresora 180 × 180 mm", 180, 180),
        ("Cama de impresora 250 × 210 mm", 250, 210),
        ("Cama de impresora 256 × 256 mm", 256, 256),
        ("Cama de impresora 300 × 300 mm", 300, 300),
        ("Cama de impresora 350 × 350 mm", 350, 350),
        ("Hoja A4 (297 × 210 mm)", 297, 210),
        ("Hoja A3 (420 × 297 mm)", 420, 297),
        ("Mesa pequeña 100 × 100 mm", 100, 100),
        ("Grande 1000 × 1000 mm", 1000, 1000),
    ];

    /// <summary>Pasos de rejilla que se ofrecen (mm).</summary>
    public static readonly IReadOnlyList<double> GridSteps = [0.5, 1, 2, 5, 10, 20, 25, 50, 100];

    /// <summary>
    /// Medida con la que se dibuja: la del usuario o, si <see cref="AutoGrow"/> y la pieza se sale, la menor
    /// (en múltiplos de 5 cuadros) que la contiene con un margen.
    /// </summary>
    public (double Width, double Depth) Effective(Vec3 min, Vec3 max, bool hasModel)
    {
        double w = Math.Max(1, Width), d = Math.Max(1, Depth);
        if (!AutoGrow || !hasModel) return (w, d);
        double needX = 2 * Math.Max(Math.Abs(min.X), Math.Abs(max.X));
        double needY = 2 * Math.Max(Math.Abs(min.Y), Math.Abs(max.Y));
        if (needX <= w && needY <= d) return (w, d);
        double unit = Math.Max(1, GridStep) * 5;
        double Grow(double size, double need) => need <= size ? size : Math.Ceiling(need * 1.1 / unit) * unit;
        return (Grow(w, needX), Grow(d, needY));
    }

    /// <summary>
    /// Paso con el que se dibujan las líneas: el elegido o, si saldrían demasiadas (plano muy grande para cuadros
    /// tan pequeños), el siguiente de la serie 1-2-5 que deja como mucho <paramref name="maxLines"/> por lado.
    /// </summary>
    public static double DrawStep(double width, double depth, double step, int maxLines = 200)
    {
        step = Math.Max(0.01, step);
        double size = Math.Max(width, depth);
        if (size / step <= maxLines) return step;
        double decade = Math.Pow(10, Math.Floor(Math.Log10(size / maxLines)));
        foreach (var m in new[] { 1.0, 2, 5, 10 })
            if (size / (decade * m) <= maxLines && decade * m >= step) return decade * m;
        return decade * 10;
    }

    /// <summary>Cada cuántos cuadros va una línea más marcada (1 cm, 5 cm, 10 cm…).</summary>
    public static int MajorEvery(double step) => step switch
    {
        <= 1 => 10,      // 1 mm → una marcada cada centímetro
        <= 2 => 5,       // 2 mm → cada centímetro
        <= 5 => 10,      // 5 mm → cada 5 cm
        _ => 5,          // 10 mm → cada 5 cm; 20 mm → cada 10 cm
    };

    /// <summary>Una longitud en mm escrita para leer: «8 mm», «15 cm», «1,2 m».</summary>
    public static string Format(double mm)
    {
        var ci = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        if (Math.Abs(mm) >= 1000) return (mm / 1000).ToString("0.##", ci) + " m";
        if (Math.Abs(mm) >= 10 && Math.Abs(mm % 10) < 1e-6) return (mm / 10).ToString("0.##", ci) + " cm";
        return mm.ToString("0.##", ci) + " mm";
    }

    /// <summary>Texto de la escala: «Plano 22 × 22 cm · cada cuadro 1 cm (10 mm)».</summary>
    public static string Legend(double width, double depth, double step)
    {
        var ci = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        var square = Format(step);
        var mm = step.ToString("0.##", ci) + " mm";
        return $"Plano {width.ToString("0.#", ci)} × {depth.ToString("0.#", ci)} mm · cada cuadro {square}" + (square == mm ? "" : $" ({mm})");
    }
}
