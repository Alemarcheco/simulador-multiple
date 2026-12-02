using System.Numerics;

namespace Simulador.Tableros.Model;

/// <summary>
/// Modelos 3D de los accesorios de envolvente, hechos con las medidas de las fichas: ventilador con filtro, filtro
/// de salida, rejilla de lamas y prensaestopas. Mismo convenio que <see cref="DeviceMesh"/> en la puerta: X a lo
/// ancho, Z hacia arriba (0 = borde inferior) e Y hacia fuera desde la cara exterior de la chapa (lo negativo queda
/// dentro del armario).
/// </summary>
public static class AccessoryMeshes
{
    public const uint Ral7035 = 0xFFD3D6CF, Ral7032 = 0xFFC2BFA8, Slat = 0xFFB1B5AF, Housing = 0xFF2E3236, Filter = 0xFFE9E6DA,
        Nickel = 0xFFC9CED3, NickelDark = 0xFF9AA1A8, Ral7001 = 0xFF8D969D, Black = 0xFF2B2F33, Seal = 0xFF1E2124;

    /// <summary>
    /// Ventilador con filtro (o filtro de salida si <paramref name="fan"/> es false): marco exterior con lamas
    /// horizontales y, por dentro, la carcasa del ventilador (o el marco del filtro) del tamaño del recorte.
    /// </summary>
    public static DeviceMesh FanFilter(double width, double height, double cutout, double outside, double inside, bool fan, uint frame = Ral7035)
    {
        var m = new DeviceMesh();
        double w = width, h = height, o = Math.Max(3, outside);
        // Marco: cuatro barras alrededor de la rejilla.
        var bar = Math.Max(6, (w - cutout) / 2 + 4);
        Box(m, 0, w, 0, o, 0, bar, frame);
        Box(m, 0, w, 0, o, h - bar, h, frame);
        Box(m, 0, bar, 0, o, bar, h - bar, frame);
        Box(m, w - bar, w, 0, o, bar, h - bar, frame);
        // Fondo de la rejilla (el filtro blanco se ve entre las lamas).
        Box(m, bar, w - bar, 0, o * 0.25, bar, h - bar, Filter);
        // Lamas inclinadas: cada una, una barra que sobresale más por abajo.
        var n = Math.Max(4, (int)Math.Round((h - 2 * bar) / 9));
        var step = (h - 2 * bar) / n;
        for (var i = 0; i < n; i++)
        {
            var z = bar + i * step;
            Box(m, bar, w - bar, o * 0.25, o * 0.95, z + step * 0.15, z + step * 0.55, Slat);
        }
        if (inside > 0)
        {
            var c = cutout - 2;
            var x0 = (w - c) / 2;
            var z0 = (h - c) / 2;
            if (fan)
            {
                // Carcasa negra del ventilador y su motor redondo.
                Box(m, x0, x0 + c, -inside, 0, z0, z0 + c, Housing);
                Cylinder(m, w / 2, h / 2, c * 0.42, -inside - 0.5, -inside + 2, 0xFF3C4248);
                Cylinder(m, w / 2, h / 2, c * 0.14, -inside - 4, -inside, 0xFF5A6068);
            }
            else
            {
                Box(m, x0, x0 + c, -inside, 0, z0, z0 + c, frame);
                Box(m, x0 + 3, x0 + c - 3, -inside - 0.5, -inside, z0 + 3, z0 + c - 3, Filter);
            }
        }
        return m.Seal();
    }

    /// <summary>Rejilla de ventilación de lamas sin filtro (persiana) para un hueco rectangular.</summary>
    public static DeviceMesh Louvre(double width, double height, double outside = 10, uint frame = Ral7035)
    {
        var m = new DeviceMesh();
        Box(m, 0, width, 0, 2, 0, height, frame);
        var n = Math.Max(3, (int)Math.Round((height - 16) / 12));
        var step = (height - 16) / n;
        for (var i = 0; i < n; i++)
        {
            var z = 8 + i * step;
            // Persiana: una visera inclinada por lama (dos barras escalonadas) con la ranura oscura debajo.
            Box(m, 8, width - 8, 2, 2.4, z, z + step * 0.45, Black);
            Box(m, 8, width - 8, 2, outside * 0.6, z + step * 0.45, z + step * 0.75, frame);
            Box(m, 8, width - 8, outside * 0.6, outside, z + step * 0.7, z + step * 0.95, frame);
        }
        return m.Seal();
    }

    /// <summary>
    /// Prensaestopas de rosca métrica: tuerca hexagonal (entrecaras <paramref name="sw"/>), cúpula de apriete con la
    /// junta y el cable, y por dentro la rosca con su contratuerca. <paramref name="length"/> es el largo total
    /// (rosca incluida) y <paramref name="thread"/> el largo de la rosca, como en las tablas de los fabricantes.
    /// </summary>
    public static DeviceMesh Gland(double thread, double sw, double length, double threadLength, bool metal, uint? color = null)
    {
        var m = new DeviceMesh();
        var body = color ?? (metal ? Nickel : Ral7001);
        var dark = metal ? NickelDark : Shade(body, 0.8);
        var r = sw / 2;
        double cx = r * 1.16, cz = r * 1.16; // el modelo ocupa el hexágono entre esquinas
        var outside = Math.Max(8, length - threadLength);
        // Cuerpo hexagonal junto a la chapa (con su junta tórica) y tuerca de apriete hexagonal o redonda.
        Cylinder(m, cx, cz, r * 1.05, 0, 1.2, Seal, 24);
        Hexagon(m, cx, cz, r, 1.2, 1.2 + outside * 0.3, body);
        if (metal) Hexagon(m, cx, cz, r, 1.2 + outside * 0.33, 1.2 + outside * 0.72, dark);
        else Cylinder(m, cx, cz, r * 1.08, 1.2 + outside * 0.33, 1.2 + outside * 0.72, dark, 24);
        // Cúpula de las láminas que abrazan el cable.
        Cylinder(m, cx, cz, r * 0.82, 1.2 + outside * 0.72, outside - 1, body, 24);
        Cylinder(m, cx, cz, r * 0.62, outside - 1, outside, body, 24);
        Cylinder(m, cx, cz, r * 0.38, outside, outside + 0.6, Seal, 18);
        // Por dentro: rosca y contratuerca.
        Cylinder(m, cx, cz, thread / 2, -threadLength, 0, dark, 20);
        Hexagon(m, cx, cz, r * 1.02, -Math.Min(threadLength, 6) - 1.5, -1.5, metal ? NickelDark : Shade(body, 0.7));
        return m.Seal();
    }

    // ------------------------------------------------------------------ primitivas

    public static void Box(DeviceMesh m, double x0, double x1, double y0, double y1, double z0, double z1, uint c)
    {
        Span<Vector3> p =
        [
            V(x0, y0, z0), V(x1, y0, z0), V(x1, y1, z0), V(x0, y1, z0),
            V(x0, y0, z1), V(x1, y0, z1), V(x1, y1, z1), V(x0, y1, z1),
        ];
        Quad(m, p[0], p[1], p[5], p[4], c);
        Quad(m, p[1], p[2], p[6], p[5], c);
        Quad(m, p[2], p[3], p[7], p[6], c);
        Quad(m, p[3], p[0], p[4], p[7], c);
        Quad(m, p[4], p[5], p[6], p[7], c);
        Quad(m, p[3], p[2], p[1], p[0], c);
    }

    /// <summary>Cilindro con el eje en Y (perpendicular a la chapa), centrado en (cx, cz), tapado por los dos lados.</summary>
    public static void Cylinder(DeviceMesh m, double cx, double cz, double r, double y0, double y1, uint c, int seg = 16) =>
        Prism(m, cx, cz, r, y0, y1, c, seg, 0);

    /// <summary>Hexágono de entrecaras 2·<paramref name="apothem"/>, con el eje en Y.</summary>
    public static void Hexagon(DeviceMesh m, double cx, double cz, double apothem, double y0, double y1, uint c) =>
        Prism(m, cx, cz, apothem / Math.Cos(Math.PI / 6), y0, y1, c, 6, Math.PI / 6);

    private static void Prism(DeviceMesh m, double cx, double cz, double r, double y0, double y1, uint c, int seg, double phase)
    {
        for (var i = 0; i < seg; i++)
        {
            double a0 = phase + 2 * Math.PI * i / seg, a1 = phase + 2 * Math.PI * (i + 1) / seg;
            var p0 = V(cx + r * Math.Cos(a0), y0, cz + r * Math.Sin(a0));
            var p1 = V(cx + r * Math.Cos(a1), y0, cz + r * Math.Sin(a1));
            var q0 = V(cx + r * Math.Cos(a0), y1, cz + r * Math.Sin(a0));
            var q1 = V(cx + r * Math.Cos(a1), y1, cz + r * Math.Sin(a1));
            Quad(m, p0, p1, q1, q0, c);
            m.Add(V(cx, y1, cz), q0, q1, c);
            m.Add(V(cx, y0, cz), p1, p0, c);
        }
    }

    private static void Quad(DeviceMesh m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint color)
    {
        m.Add(a, b, c, color);
        m.Add(a, c, d, color);
    }

    private static Vector3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);

    public static uint Shade(uint argb, double k)
    {
        uint C(int shift) => (uint)Math.Clamp(((argb >> shift) & 0xFF) * k, 0, 255);
        return 0xFF000000 | (C(16) << 16) | (C(8) << 8) | C(0);
    }
}
