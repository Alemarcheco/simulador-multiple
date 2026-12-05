using System.Numerics;
using Simulador.Core.Rendering;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Rendering;

/// <summary>Qué mostrar en la vista 3D.</summary>
public sealed record PanelSceneOptions(double DoorAngleDeg = 110, bool ShowEnclosure = true, bool ShowWires = true, bool ShowDoor = true, bool ShowDuctCovers = true);

/// <summary>
/// Modelo 3D sencillo del tablero, en metros con Z hacia arriba: el frente de la envolvente está en Y = 0 mirando
/// hacia −Y y el fondo en Y = fondo. Cajas para cada aparato con su frente, carriles, canaletas, placa, puerta con
/// sus mandos (abierta el ángulo que se pida) y los hilos por las canaletas.
/// </summary>
public sealed class PanelScene
{
    public List<Triangle> Triangles { get; } = [];
    public List<(Vector3 A, Vector3 B, uint Color, float Width)> Lines { get; } = [];
    public List<(Vector3 Position, string Text)> Labels { get; } = [];
    public Vector3 Min { get; private set; }
    public Vector3 Max { get; private set; }

    private const uint DefaultEnclosureColor = 0xFFD5D8D4, PlinthColor = 0xFF2E3236, PlateColor = 0xFFDCCFA6, RailColor = 0xFFB9C0C7, DuctColor = 0xFF9EA4AA, DuctCover = 0xFFB4BAC0;

    /// <summary>Sistema local (u a lo ancho, v hacia fuera, w hacia arriba) para poner cajas giradas (puerta).</summary>
    private readonly record struct Basis(Vector3 Origin, Vector3 U, Vector3 V, Vector3 W)
    {
        public Vector3 At(double u, double v, double w) => Origin + U * (float)u + V * (float)v + W * (float)w;
    }

    public static PanelScene Build(PanelDocument doc, IReadOnlyList<WireRoute>? routes, PanelSceneOptions options)
    {
        var s = new PanelScene();
        s.Compose(doc, routes, options);
        return s;
    }

    /// <summary>
    /// Un aparato solo, dibujado exactamente como en el tablero (mismo modelo 3D o las mismas piezas: cabeza y
    /// collarín de un piloto, maneta de un magnetotérmico…), para las vistas previas de la librería. Mismos ejes que el
    /// tablero: X ancho, el frente mirando hacia −Y, Z arriba; en metros, con el aparato desde el origen.
    /// </summary>
    /// <param name="mountingSurface">Dibuja detrás un trozo de placa, para ver qué cara del aparato queda contra ella.</param>
    public static PanelScene Device(PanelDevice device, bool mountingSurface = false)
    {
        var s = new PanelScene();
        // Una copia en (0, 0) para no tocar el aparato de nadie.
        var d = PanelDocument.FromJson(new PanelDocument { Devices = { device } }.ToJson()).Devices[0];
        (d.X, d.Y) = (0, 0);
        var h = d.Height / 1000;
        if (d.Location == DeviceLocation.Plate || d.Location == DeviceLocation.Field)
        {
            s.PlateDevice(d, (x, y, depth) => new Vector3((float)(x / 1000), (float)-depth, (float)(h - y / 1000)));
            if (mountingSurface)
            {
                var m = (float)Math.Max(0.01, Math.Max(d.Width, d.Height) / 4000);
                s.Box(new Vector3(-m, 0.0005f, -m), new Vector3((float)(d.Width / 1000) + m, 0.0035f, (float)h + m), 0xFFB8BEC6);
            }
        }
        else
            // Puerta y caras de la envolvente: la cara exterior de la chapa en Y = −20 mm, como la puerta cerrada.
            s.DoorDevice(new Basis(Vector3.Zero, Vector3.UnitX, -Vector3.UnitY, Vector3.UnitZ), d, h);
        s.Labels.Clear();
        s.Seal();
        return s;
    }

    /// <summary>
    /// Un trozo de canaleta o bandeja suelto, dibujado como en el tablero (con sus ranuras y su tapa), para la vista
    /// previa de la librería. Mismos ejes que <see cref="Device"/>.
    /// </summary>
    public static PanelScene DuctPiece(DuctModel model, double length = 300)
    {
        var s = new PanelScene();
        var k = new Duct { X = 0, Y = 0, Length = length };
        model.ApplyTo(k);
        var h = k.Width / 1000;
        s.DuctModel3D(k, (x, y, depth) => new Vector3((float)(x / 1000), (float)-depth, (float)(h - y / 1000)));
        s.Labels.Clear();
        s.Seal();
        return s;
    }

    /// <summary>Encuadre: la caja que envuelve todos los triángulos.</summary>
    private void Seal()
    {
        if (Triangles.Count == 0) return;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var t in Triangles)
        {
            min = Vector3.Min(min, Vector3.Min(t.A, Vector3.Min(t.B, t.C)));
            max = Vector3.Max(max, Vector3.Max(t.A, Vector3.Max(t.B, t.C)));
        }
        (Min, Max) = (min, max);
    }

    /// <summary>Color de la chapa: el del modelo de catálogo (RAL 7035, ANSI 61…) o el gris de serie.</summary>
    private uint EnclosureColor = DefaultEnclosureColor;

    private void Compose(PanelDocument doc, IReadOnlyList<WireRoute>? routes, PanelSceneOptions o)
    {
        var e = doc.Enclosure;
        EnclosureColor = e.Color ?? DefaultEnclosureColor;
        double W = e.Width / 1000, H = e.Height / 1000, D = e.Depth / 1000;
        const double t = 0.0015;
        // Mundo: X = ancho, Y = fondo (0 = frente), Z = alto. "Frente" local: v hacia −Y.
        var front = new Basis(Vector3.Zero, Vector3.UnitX, -Vector3.UnitY, Vector3.UnitZ);

        // Envolvente: espalda (salvo con doble frente, que lleva puerta detrás), laterales, techo y suelo si se pide.
        if (!e.DoubleFront) Box(new(0, (float)(D - t), 0), new((float)W, (float)D, (float)H), EnclosureColor);
        if (o.ShowEnclosure)
        {
            Box(new(0, 0, 0), new((float)t, (float)D, (float)H), EnclosureColor);
            Box(new((float)(W - t), 0, 0), new((float)W, (float)D, (float)H), EnclosureColor);
            Box(new(0, 0, (float)(H - t)), new((float)W, (float)D, (float)H), EnclosureColor);
            Box(new(0, 0, 0), new((float)W, (float)D, (float)t), EnclosureColor);
        }

        // Zócalo de 100 mm (armarios de pie), algo metido hacia dentro.
        if (e.Plinth) Box(new(0.01f, 0.01f, -0.1f), new((float)W - 0.01f, (float)D - 0.01f, 0), PlinthColor);

        Side(doc, routes, o, rear: false);
        if (e.DoubleFront) Side(doc, routes, o, rear: true);
        Walls(doc);

        // Caja envolvente para encuadrar.
        var min = new Vector3(0, 0, e.Plinth ? -0.1f : 0);
        var max = new Vector3((float)W, (float)D, (float)H);
        if (o.ShowDoor && o.DoorAngleDeg > 5)
        {
            var ang = o.DoorAngleDeg * Math.PI / 180;
            min = Vector3.Min(min, new Vector3((float)(W * Math.Cos(ang)), (float)(-W * Math.Sin(ang)), 0));
            if (e.DoubleFront) max = Vector3.Max(max, new Vector3((float)W, (float)(D + W * Math.Sin(ang)), (float)H));
        }
        Min = min;
        Max = max;
    }

    /// <summary>
    /// Una cara: placa con carriles, canaletas, aparatos e hilos, y su puerta. La delantera mira hacia −Y; la trasera
    /// (doble frente) está espalda con espalda en el centro del fondo, mira hacia +Y y se ve en espejo desde delante.
    /// </summary>
    private void Side(PanelDocument doc, IReadOnlyList<WireRoute>? routes, PanelSceneOptions o, bool rear)
    {
        var e = doc.Enclosure;
        double W = e.Width / 1000, H = e.Height / 1000, D = e.Depth / 1000, mx = e.PlateLeft / 1000, mz = e.PlateTop / 1000;
        double pw = e.PlateWidth / 1000, ph = e.PlateHeight / 1000;
        double plateY = e.DoubleFront ? (rear ? D / 2 + 0.002 : D / 2 - 0.002) : D - 0.02;
        if (rear) Box(new((float)mx, (float)(plateY - 0.002), (float)(H - mz - ph)), new((float)(mx + pw), (float)plateY, (float)(H - mz)), PlateColor);
        else Box(new((float)mx, (float)plateY, (float)(H - mz - ph)), new((float)(mx + pw), (float)(plateY + 0.002), (float)(H - mz)), PlateColor);

        Vector3 P(double xmm, double ymm, double depthFromPlate) => rear
            ? new((float)(W - mx - xmm / 1000), (float)(plateY + depthFromPlate), (float)(H - mz - ymm / 1000))
            : new((float)(mx + xmm / 1000), (float)(plateY - depthFromPlate), (float)(H - mz - ymm / 1000));

        foreach (var r in doc.RailsOf(rear))
        {
            var a = P(r.X, r.Y + DinRail.RailHeight, 0.0075);
            var b = P(r.X + r.Length, r.Y, 0);
            Box(Vector3.Min(a, b), Vector3.Max(a, b), RailColor);
        }
        var ducts = doc.DuctsOf(rear).ToList();
        foreach (var k in ducts) DuctModel3D(k, P, o.ShowDuctCovers, DuctJoints.Shape(doc, k, false), DuctJoints.Shape(doc, k, true));

        foreach (var d in doc.PlateOf(rear)) PlateDevice(d, P);

        // Hilos: de cada borne baja/sube a la canaleta, que recorren a media profundidad.
        if (o.ShowWires && routes is not null)
        {
            var ductDepth = ducts.Count > 0 ? ducts.Average(k => k.Depth) / 1000 * 0.5 : 0.03;
            foreach (var r in routes)
            {
                // Con la reserva de cable de cada punta hecha una U dentro de la canaleta.
                var points = DuctRouter.WithReserve(doc, r.PointsOn(rear), rear);
                if (points.Count < 2) continue;
                var color = WireColor(r.Wire.Color);
                var pts = points.Select((p, i) => P(p.X, p.Y, i == 0 || i == points.Count - 1 ? TerminalDepth(doc, p, rear) : ductDepth)).ToList();
                for (var i = 0; i + 1 < pts.Count; i++) Lines.Add((pts[i], pts[i + 1], color, 1.6f));
            }
        }

        // Puerta: la delantera con bisagra a la izquierda; la trasera, a la izquierda vista desde detrás.
        // Cada hoja con su base: At(x, …) recibe la X de la puerta cerrada (0 = bisagra izquierda vista de frente).
        List<(Basis B, double U0, double U1, bool HandleRight)> Leaves(float c, float sn)
        {
            var hinged = rear
                ? new Basis(new Vector3((float)W, (float)D, 0), new Vector3(-c, sn, 0), new Vector3(sn, c, 0), Vector3.UnitZ)
                : new Basis(Vector3.Zero, new Vector3(c, -sn, 0), new Vector3(-sn, -c, 0), Vector3.UnitZ);
            if (e.Doors <= 1) return [(hinged, 0, W, true)];
            // Dos hojas: la segunda con bisagra al otro lado, gira al revés.
            var second = rear
                ? new Basis(new Vector3((float)W * c, (float)(D + W * sn), 0), new Vector3(-c, -sn, 0), new Vector3(-sn, c, 0), Vector3.UnitZ)
                : new Basis(new Vector3((float)(W - W * c), (float)(-W * sn), 0), new Vector3(c, sn, 0), new Vector3(sn, -c, 0), Vector3.UnitZ);
            return [(hinged, 0, W / 2, true), (second, W / 2, W, false)];
        }
        var closed = Leaves(1, 0);
        // Marco del hueco de la puerta: pestaña doblada hacia dentro donde apoya la junta.
        if (o.ShowEnclosure) DoorFrame(closed[0].B, W, H);

        if (!o.ShowDoor) return;
        var ang = Math.Clamp(o.DoorAngleDeg, 0, 180) * Math.PI / 180;
        var leaves = Leaves((float)Math.Cos(ang), (float)Math.Sin(ang));
        for (var i = 0; i < leaves.Count; i++)
        {
            var (door, u0, u1, handleRight) = leaves[i];
            DoorLeaf(door, closed[i].B, u0, u1, H, handleRight);
        }
        // Bolsillo para planos (plástico) pegado por dentro a la chapa de la primera hoja.
        var (first, f0, f1, _) = leaves[0];
        BoxIn(first, f0 + (f1 - f0) * 0.25, f0 + (f1 - f0) * 0.75, -0.006, DoorDepth - Sheet, 0.08, 0.08 + Math.Min(0.3, H * 0.3), 0xFF5C6670);
        foreach (var d in doc.DoorOf(rear))
        {
            var cx = (d.X + d.Width / 2) / 1000;
            DoorDevice(leaves.Count > 1 && cx >= W / 2 ? leaves[1].B : leaves[0].B, d, H);
        }
        if (!rear && o.ShowWires && routes is not null && routes.Any(r => r.FromDoor || r.ToDoor))
        {
            // Manguera de la puerta: de la canaleta izquierda a la bisagra.
            var z = H / 2;
            Lines.Add((new Vector3((float)(mx + 0.02), (float)(plateY - 0.03), (float)z), new Vector3(0.01f, 0.01f, (float)z), 0xFF505860, 3f));
        }
    }

    // ------------------------------------------------------------------ puerta de chapa

    /// <summary>Espesor de la chapa (1,5 mm, como las puertas de serie de acero).</summary>
    private const double Sheet = 0.0015;
    /// <summary>Fondo de la bandeja de la puerta: de la cara exterior al pliegue interior (20 mm).</summary>
    private const double DoorDepth = 0.02;
    private const uint GasketColor = 0xFF3A3F45, ZincColor = 0xFFA9B1B8, HingeColor = 0xFF6E757C, HandleColor = 0xFF23272B;

    /// <summary>
    /// Una hoja de puerta como las de un armario real: chapa exterior fina con el canto redondeado, pestañas dobladas
    /// hacia dentro en los cuatro lados (bandeja de 20 mm) y un segundo pliegue paralelo a la chapa donde va la junta
    /// espumada. Por dentro, la varilla de cierre con sus guías; por fuera, la maneta (o cierre de cuarto de vuelta en
    /// puertas bajas); en el lado del giro, las bisagras con su eje. <paramref name="closed"/> es la misma hoja cerrada,
    /// para poner la otra mitad de cada bisagra en el cuerpo.
    /// </summary>
    private void DoorLeaf(Basis door, Basis closed, double u0, double u1, double H, bool handleRight)
    {
        const double g = 0.002, r = 0.004, s = Sheet, Dd = DoorDepth, lip = 0.022;
        double a = u0 + g, b = u1 - g, lo = g, hi = H - g;
        var col = EnclosureColor;
        Vector3 P(double u, double v, double w) => door.At(u, v, w);

        // Chapa exterior y su canto redondeado (tres facetas por lado).
        BoxIn(door, a + r, b - r, Dd - s, Dd, lo + r, hi - r, col);
        const int facets = 3;
        for (var k = 0; k < facets; k++)
        {
            double t0 = Math.PI / 2 * k / facets, t1 = Math.PI / 2 * (k + 1) / facets;
            // Desplazamiento desde la arista: (hacia dentro de la chapa, hacia atrás).
            double i0 = r - r * Math.Cos(t0), d0 = r - r * Math.Sin(t0), i1 = r - r * Math.Cos(t1), d1 = r - r * Math.Sin(t1);
            Quad(P(a + i0, Dd - d0, lo + r), P(a + i1, Dd - d1, lo + r), P(a + i1, Dd - d1, hi - r), P(a + i0, Dd - d0, hi - r), col);
            Quad(P(b - i0, Dd - d0, lo + r), P(b - i1, Dd - d1, lo + r), P(b - i1, Dd - d1, hi - r), P(b - i0, Dd - d0, hi - r), col);
            Quad(P(a + r, Dd - d0, lo + i0), P(a + r, Dd - d1, lo + i1), P(b - r, Dd - d1, lo + i1), P(b - r, Dd - d0, lo + i0), col);
            Quad(P(a + r, Dd - d0, hi - i0), P(a + r, Dd - d1, hi - i1), P(b - r, Dd - d1, hi - i1), P(b - r, Dd - d0, hi - i0), col);
            // Esquinas: abanico hasta el centro de la curva.
            foreach (var (cu, cw, su, sw) in new[] { (a + r, lo + r, -1.0, -1.0), (b - r, lo + r, 1.0, -1.0), (a + r, hi - r, -1.0, 1.0), (b - r, hi - r, 1.0, 1.0) })
                Triangles.Add(new Triangle(P(cu, Dd, cw), P(cu + su * (r - i0), Dd - d0, cw + sw * (r - i0)), P(cu + su * (r - i1), Dd - d1, cw + sw * (r - i1)), col));
        }

        // Pestañas dobladas hacia dentro (los cantos de la bandeja).
        BoxIn(door, a, a + s, 0, Dd - r, lo, hi, col);
        BoxIn(door, b - s, b, 0, Dd - r, lo, hi, col);
        BoxIn(door, a, b, 0, Dd - r, lo, lo + s, col);
        BoxIn(door, a, b, 0, Dd - r, hi - s, hi, col);
        // Segundo pliegue, paralelo a la chapa: el apoyo de la junta.
        BoxIn(door, a, a + lip, 0, s, lo, hi, col);
        BoxIn(door, b - lip, b, 0, s, lo, hi, col);
        BoxIn(door, a + lip, b - lip, 0, s, lo, lo + lip, col);
        BoxIn(door, a + lip, b - lip, 0, s, hi - lip, hi, col);
        // Tercer pliegue: el borde del apoyo vuelve hacia la chapa y cierra el perfil (canto en caja, más rígido).
        const double back = 0.011;
        BoxIn(door, a + lip - s, a + lip, s, back, lo + lip - s, hi - lip + s, col);
        BoxIn(door, b - lip, b - lip + s, s, back, lo + lip - s, hi - lip + s, col);
        BoxIn(door, a + lip, b - lip, s, back, lo + lip - s, lo + lip, col);
        BoxIn(door, a + lip, b - lip, s, back, hi - lip, hi - lip + s, col);
        // Aristas de los dobleces algo más oscuras, para que se lea el perfil de la chapa.
        var edge = ZBufferRasterizer.Shade(col, 0.72f);
        void Edge(double ua, double va, double wa, double ub, double vb, double wb) => Lines.Add((P(ua, va, wa), P(ub, vb, wb), edge, 1.3f));
        foreach (var (v, i) in new[] { (Dd - r, 0.0), (0.0, 0.0), (0.0, lip), (back, lip), (Dd - s, s) })
        {
            Edge(a + i, v, lo + i, b - i, v, lo + i);
            Edge(a + i, v, hi - i, b - i, v, hi - i);
            Edge(a + i, v, lo + i, a + i, v, hi - i);
            Edge(b - i, v, lo + i, b - i, v, hi - i);
        }
        // Junta espumada (PU) en el pliegue: cordón de 9 × 5 mm.
        const double j0 = 0.007, j1 = 0.015, jd = -0.005;
        BoxIn(door, a + j0, a + j1, jd, 0, lo + j0, hi - j0, GasketColor);
        BoxIn(door, b - j1, b - j0, jd, 0, lo + j0, hi - j0, GasketColor);
        BoxIn(door, a + j1, b - j1, jd, 0, lo + j0, lo + j1, GasketColor);
        BoxIn(door, a + j1, b - j1, jd, 0, hi - j1, hi - j0, GasketColor);

        // Cierre en el lado contrario a la bisagra.
        var hu = handleRight ? b - 0.05 : a + 0.05;
        var hz = H / 2;
        if (H >= 0.5)
        {
            // Maneta de palanca sobre su escudo, con el bombín arriba.
            BoxIn(door, hu - 0.017, hu + 0.017, Dd, Dd + 0.004, hz - 0.095, hz + 0.095, 0xFF3A3F44);
            BoxIn(door, hu - 0.011, hu + 0.011, Dd + 0.004, Dd + 0.022, hz - 0.085, hz + 0.055, HandleColor);
            BoxIn(door, hu - 0.009, hu + 0.009, Dd + 0.004, Dd + 0.012, hz + 0.055, hz + 0.07, HandleColor);
            Cylinder(door, hu, hz + 0.078, 0.007, Dd + 0.004, Dd + 0.009, ZincColor);
            // Varilla de cierre por dentro, con guías y la leva del centro.
            if (H >= 0.8)
            {
                BoxIn(door, hu - 0.005, hu + 0.005, 0.004, 0.01, lo + 0.03, hi - 0.03, ZincColor);
                foreach (var gz in new[] { lo + 0.2, hi - 0.2 })
                    BoxIn(door, hu - 0.012, hu + 0.012, 0.003, Dd - s, gz - 0.012, gz + 0.012, ZincColor);
                foreach (var ez in new[] { lo + 0.03, hi - 0.03 })
                    Cylinder(door, hu, ez, 0.006, -0.004, 0.004, ZincColor);
            }
            BoxIn(door, hu - 0.018, hu + 0.018, 0.003, Dd - s, hz - 0.045, hz + 0.045, ZincColor);
        }
        else
        {
            // Cierre de cuarto de vuelta (doble paletón) en puertas bajas.
            Cylinder(door, hu, hz, 0.014, Dd, Dd + 0.004, 0xFF3A3F44);
            Cylinder(door, hu, hz, 0.0095, Dd + 0.004, Dd + 0.012, HandleColor);
            BoxIn(door, hu - 0.0055, hu + 0.0055, Dd + 0.012, Dd + 0.0125, hz - 0.0015, hz + 0.0015, ZincColor);
            BoxIn(door, hu - 0.012, hu + 0.012, -0.004, 0.003, hz - 0.004, hz + 0.004, ZincColor);
        }

        // Bisagras: eje vertical en la arista del giro, una ala en la puerta y otra en el cuerpo.
        var hingeU = handleRight ? u0 : u1;
        double side = handleRight ? 1 : -1;
        var zs = new List<double> { Math.Min(0.15, H * 0.2), H - Math.Min(0.15, H * 0.2) };
        if (H > 1.4) zs.Insert(1, H / 2);
        foreach (var z in zs)
        {
            const double hh = 0.04;
            CylinderW(door, hingeU, -0.002, 0.0065, z - hh, z + hh, HingeColor);
            BoxIn(door, Math.Min(hingeU, hingeU + side * 0.032), Math.Max(hingeU, hingeU + side * 0.032), -0.002, 0.001, z - hh + 0.005, z + hh - 0.005, HingeColor);
            BoxIn(closed, Math.Min(hingeU + side * 0.002, hingeU + side * 0.005), Math.Max(hingeU + side * 0.002, hingeU + side * 0.005), -0.035, -0.002, z - hh + 0.005, z + hh - 0.005, HingeColor);
        }
    }

    /// <summary>
    /// Marco del cuerpo alrededor del hueco de la puerta: pestaña de 25 mm donde aprieta la junta y su doblez hacia
    /// dentro. Recibe la base de la puerta cerrada (u a lo ancho, v hacia fuera).
    /// </summary>
    private void DoorFrame(Basis f, double W, double H)
    {
        const double s = Sheet, fw = 0.025, v0 = -0.0065, v1 = -0.005, ret = 0.022;
        var col = EnclosureColor;
        BoxIn(f, 0, fw, v0, v1, 0, H, col);
        BoxIn(f, W - fw, W, v0, v1, 0, H, col);
        BoxIn(f, fw, W - fw, v0, v1, 0, fw, col);
        BoxIn(f, fw, W - fw, v0, v1, H - fw, H, col);
        BoxIn(f, fw - s, fw, v0 - ret, v0, fw, H - fw, col);
        BoxIn(f, W - fw, W - fw + s, v0 - ret, v0, fw, H - fw, col);
        BoxIn(f, fw, W - fw, v0 - ret, v0, fw - s, fw, col);
        BoxIn(f, fw, W - fw, v0 - ret, v0, H - fw, H - fw + s, col);
    }

    private static double TerminalDepth(PanelDocument doc, (double X, double Y) p, bool rear)
    {
        foreach (var d in doc.PlateOf(rear))
            if (p.X >= d.X - 0.5 && p.X <= d.X + d.Width + 0.5 && (Math.Abs(p.Y - d.Y) < 0.5 || Math.Abs(p.Y - d.Y - d.Height) < 0.5))
                return Math.Min(d.Depth * 0.55, 60) / 1000;
        return 0.03;
    }

    public static uint WireColor(string color) => color switch
    {
        "Negro" => 0xFF1E1E1E,
        "Azul claro" => 0xFF5DA9E9,
        "Azul oscuro" => 0xFF1E3A8A,
        "Verde-amarillo" => 0xFF7DBB2E,
        "Marrón" => 0xFF7A4A21,
        "Gris" => 0xFF8A8F94,
        "Blanco" => 0xFFF2F2F2,
        _ => 0xFFD0312D,
    };

    private void PlateDevice(PanelDevice d, Func<double, double, double, Vector3> P)
    {
        var model = DeviceLibrary.Get(d.Kind);
        var rail = d.OnRail ? 0.0075 : 0;
        var depth = d.Depth / 1000;
        double x0 = d.X, x1 = d.X + d.Width, y0 = d.Y, y1 = d.Y + d.Height;
        void B(double ax, double ay, double bx, double by, double z0, double z1, uint c)
        {
            var a = P(ax, by, z1);
            var b = P(bx, ay, z0);
            Box(Vector3.Min(a, b), Vector3.Max(a, b), c);
        }

        // Modelo 3D de la librería de fabricante (paquete .edz), ajustado a la medida del aparato.
        if (ManufacturerCatalog.Find(d.Reference) is { Mesh: { } fullMesh } item)
        {
            var (mesh, sx, sz) = Oriented(d, item, fullMesh);
            Vector3 M(Vector3 v) => P(d.X + v.X * sx, d.Y + d.Height - v.Z * sz, rail + v.Y / 1000);
            foreach (var (a, b, c, color) in mesh.Triangles) Triangles.Add(new Triangle(M(a), M(b), M(c), color));
            Labels.Add((P(d.X + d.Width / 2, d.Y + d.Height / 2, rail + mesh.Max.Y / 1000 + 0.015), d.Tag));
            return;
        }

        switch (d.Kind)
        {
            case "magnetotermico" or "diferencial" or "fusible" or "telerruptor" or "aparato":
            {
                // Cuerpo escalonado de aparato modular: base, cuello y frente con maneta.
                var h = d.Height;
                B(x0 + 0.3, y0, x1 - 0.3, y1, rail, rail + depth * 0.62, model.Body);
                B(x0 + 0.3, y0 + h * 0.27, x1 - 0.3, y1 - h * 0.27, rail, rail + depth, model.Body);
                var poles = Math.Max(1, (int)Math.Round(d.Width / DeviceLibrary.Module));
                for (var i = 0; i < poles; i++)
                {
                    var px = x0 + (i + 0.5) * d.Width / poles;
                    B(px - 4, y0 + h * 0.36, px + 4, y0 + h * 0.5, rail + depth, rail + depth + 0.008, model.Front);
                }
                if (d.Kind == "diferencial") B(x1 - 9, y0 + h * 0.56, x1 - 3, y0 + h * 0.62, rail + depth, rail + depth + 0.003, 0xFFE6B800);
                break;
            }
            case "regleta":
            {
                var n = d.Terminals.Count / 2;
                B(x0, y0, x0 + 9, y1, rail, rail + depth * 0.7, 0xFF5A6068);
                B(x1 - 9, y0, x1, y1, rail, rail + depth * 0.7, 0xFF5A6068);
                for (var i = 0; i < n; i++)
                {
                    var sx = x0 + 9 + i * DeviceLibrary.TerminalPitch;
                    var c = d.Terminals[2 * i].Label is "N" || d.Terminals[2 * i].Label.StartsWith("XN") ? 0xFF4F8FD6
                        : d.Terminals[2 * i].Label == "PE" ? 0xFF7DBB2E : 0xFFBFC4C9;
                    B(sx + 0.2, y0, sx + DeviceLibrary.TerminalPitch - 0.2, y1, rail, rail + depth, c);
                }
                B(x1 - 11, y0, x1 - 9, y1, rail, rail + depth, 0xFF8C9298);
                break;
            }
            case "contactor" or "rele_termico" or "guardamotor":
                B(x0 + 0.5, y0, x1 - 0.5, y1, rail, rail + depth * 0.8, model.Body);
                B(x0 + 3, y0 + d.Height * 0.15, x1 - 3, y1 - d.Height * 0.15, rail, rail + depth, model.Body);
                B(x0 + 8, y0 + d.Height * 0.35, x1 - 8, y1 - d.Height * 0.35, rail + depth, rail + depth + 0.003, model.Front);
                if (d.Kind == "guardamotor") B(x0 + d.Width / 2 - 6, y0 + d.Height * 0.2, x0 + d.Width / 2 + 6, y0 + d.Height * 0.32, rail + depth, rail + depth + 0.012, 0xFF2B2F33);
                break;
            case "barra_pe":
                B(x0, y0, x1, y1, 0, depth, model.Body);
                B(x0 + 5, y0 + 4, x1 - 5, y1 - 4, depth, depth + 0.002, model.Front);
                break;
            default:
                B(x0 + 0.5, y0, x1 - 0.5, y1, rail, rail + depth, model.Body);
                B(x0 + 5, y0 + 8, x1 - 5, y0 + Math.Min(40, d.Height * 0.35), rail + depth, rail + depth + 0.002, model.Front);
                if (d.Kind is "plc" or "mcu")
                    for (var i = 0; i < 8; i++)
                        B(x0 + 10 + i * 6, y1 - 20, x0 + 13 + i * 6, y1 - 17, rail + depth, rail + depth + 0.002, 0xFF39C24A);
                break;
        }
        Labels.Add((P(d.X + d.Width / 2, d.Y + d.Height / 2, rail + depth + 0.015), d.Tag));
    }

    /// <summary>
    /// Malla que toca a un aparato y su escala a lo ancho. Si el aparato es un módulo de un equipo de varios
    /// (TPS-A de un ProTech-TPS de tres, con un tercio del ancho), se dibuja solo su trozo del modelo, sin estirar.
    /// </summary>
    internal static (DeviceMesh Mesh, double ScaleX) MeshFor(PanelDevice d, CatalogItem item, DeviceMesh mesh)
    {
        var ratio = item.Width / Math.Max(1e-6, d.Width);
        var n = (int)Math.Round(ratio);
        if (n >= 2 && Math.Abs(ratio - n) < 0.02 && ModuleIndex(d.Tag) is { } k && k < n)
        {
            var w = (float)(item.Width / n);
            return (mesh.SliceX(k * w, (k + 1) * w), 1);
        }
        return (mesh, d.Width / Math.Max(1e-6, item.Width));
    }

    /// <summary>Posición del módulo por el final de la designación: TPS-A → 0, TPS-B → 1, U3-2 → 1.</summary>
    private static int? ModuleIndex(string tag)
    {
        var i = tag.LastIndexOf('-');
        if (i < 0 || i == tag.Length - 1) return null;
        var s = tag[(i + 1)..].Trim().ToUpperInvariant();
        if (s.Length == 1 && s[0] is >= 'A' and <= 'H') return s[0] - 'A';
        return int.TryParse(s, out var v) && v >= 1 ? v - 1 : null;
    }

    private void DoorDevice(Basis door, PanelDevice d, double H)
    {
        var model = DeviceLibrary.Get(d.Kind);
        double cx = (d.X + d.Width / 2) / 1000, cz = H - (d.Y + d.Height / 2) / 1000;
        double r = d.Width / 2000;
        if (WallMesh(d) is var (mesh, sx, sz))
        {
            // En la puerta: Y = 0 en la cara exterior (lo positivo sobresale, lo negativo queda dentro).
            Vector3 M(Vector3 v) => door.At((d.X + v.X * sx) / 1000, 0.02 + v.Y / 1000, H - (d.Y + d.Height - v.Z * sz) / 1000);
            foreach (var (a, b, c, color) in mesh.Triangles) Triangles.Add(new Triangle(M(a), M(b), M(c), color));
            Labels.Add((door.At(cx, 0.03 + Math.Max(0, mesh.Max.Y) / 1000, cz - d.Height / 2000 - 0.012), d.Tag));
            return;
        }
        switch (d.Kind)
        {
            case "controlador":
            {
                // Equipo de panel: marco que sobresale, pantalla y teclado.
                double hw = d.Width / 2000, hh = d.Height / 2000;
                BoxIn(door, cx - hw, cx + hw, 0.02, 0.035, cz - hh, cz + hh, model.Body);
                BoxIn(door, cx - hw * 0.8, cx + hw * 0.8, 0.035, 0.036, cz + hh * 0.02, cz + hh * 0.8, 0xFF9DB7A6);
                BoxIn(door, cx - hw * 0.7, cx + hw * 0.7, 0.035, 0.038, cz - hh * 0.8, cz - hh * 0.2, model.Front);
                // Por dentro, el cuerpo hacia la placa.
                BoxIn(door, cx - hw * 0.9, cx + hw * 0.9, -d.Depth / 1000, 0, cz - hh * 0.9, cz + hh * 0.9, 0xFF3A4652);
                break;
            }
            case "instrumento":
                BoxIn(door, cx - r, cx + r, 0.02, 0.03, cz - r, cz + r, model.Body);
                BoxIn(door, cx - r * 0.85, cx + r * 0.85, 0.03, 0.031, cz - r * 0.85, cz + r * 0.85, model.Front);
                break;
            case "seta":
                Cylinder(door, cx, cz, 0.016, 0.02, 0.035, 0xFF2B2F33);
                Cylinder(door, cx, cz, r, 0.035, 0.05, model.Front);
                BoxIn(door, cx - r * 1.3, cx + r * 1.3, 0.02, 0.021, cz - r * 1.3, cz + r * 1.3, model.Body);
                break;
            case "selector":
                Cylinder(door, cx, cz, 0.015, 0.02, 0.032, 0xFF2B2F33);
                BoxIn(door, cx - 0.004, cx + 0.004, 0.032, 0.045, cz - 0.012, cz + 0.012, 0xFF15181B);
                break;
            default:
            {
                var c = model.Front;
                if (d.Kind == "piloto") c = PilotColor(d.Description);
                else if (d.Kind == "pulsador") c = d.Description.Contains("rojo") ? 0xFFD32F2F : 0xFF2E9E4D;
                Cylinder(door, cx, cz, 0.015, 0.02, 0.026, 0xFF2B2F33);
                Cylinder(door, cx, cz, 0.0115, 0.026, d.Kind == "piloto" ? 0.034 : 0.03, c);
                break;
            }
        }
        // Lo que va por detrás (bloque de contactos).
        BoxIn(door, cx - 0.013, cx + 0.013, -d.Depth / 1000, 0, cz - 0.013, cz + 0.013, 0xFF6A7077);
        Labels.Add((door.At(cx, 0.06, cz - r - 0.012), d.Tag));
    }

    /// <summary>
    /// Modelo 3D de lo que va en la puerta o en una cara de la envolvente: el de la librería (con su escala) o, en
    /// los accesorios genéricos, uno hecho con su medida. null = se dibuja con primitivas según el tipo.
    /// </summary>
    internal static (DeviceMesh Mesh, double ScaleX, double ScaleZ)? WallMesh(PanelDevice d)
    {
        if (ManufacturerCatalog.Find(d.Reference) is { Mesh: { } fullMesh } item)
            return Oriented(d, item, fullMesh);
        if (GenericWallMesh(d) is not { } m) return null;
        return (m, d.Width / Math.Max(1e-6, m.Max.X), d.Height / Math.Max(1e-6, m.Max.Z));
    }

    /// <summary>
    /// Modelo de fabricante con el giro que le puso el usuario y su escala a lo ancho y a lo alto. Sin giro, como
    /// siempre (con el trozo que toca si es un módulo de un equipo de varios).
    /// </summary>
    internal static (DeviceMesh Mesh, double ScaleX, double ScaleZ) Oriented(PanelDevice d, CatalogItem item, DeviceMesh fullMesh)
    {
        if (!d.IsRotated)
        {
            var (mesh, sx) = MeshFor(d, item, fullMesh);
            return (mesh, sx, d.Height / Math.Max(1e-6, item.Height));
        }
        var r = DeviceOrientation.Rotate(fullMesh, d.RotX, d.RotY, d.RotZ);
        return (r, d.Width / Math.Max(1e-6, r.Size.X), d.Height / Math.Max(1e-6, r.Size.Z));
    }

    /// <summary>Malla hecha a medida de un accesorio genérico de envolvente (ventilador, rejilla, prensaestopas); null en lo demás.</summary>
    private static DeviceMesh? GenericWallMesh(PanelDevice d)
    {
        if (!DeviceLibrary.IsEnclosureAccessory(d.Kind)) return null;
        var key = $"{d.Kind}|{d.Width:0.#}|{d.Height:0.#}|{d.Depth:0.#}";
        lock (GenericMeshes)
        {
            if (!GenericMeshes.TryGetValue(key, out var m))
            {
                var cut = Math.Max(20, Math.Min(d.Width, d.Height) - 24);
                m = d.Kind switch
                {
                    "ventilador" => AccessoryMeshes.FanFilter(d.Width, d.Height, cut, 16, d.Depth, fan: true),
                    "filtro_salida" => AccessoryMeshes.FanFilter(d.Width, d.Height, cut, 16, d.Depth, fan: false),
                    "rejilla" => AccessoryMeshes.Louvre(d.Width, d.Height),
                    _ => AccessoryMeshes.Gland(Math.Round(d.Width / 1.16 / 1.25), d.Width / 1.16, 30 + d.Width * 0.3, Math.Max(6, d.Depth - 2), metal: false),
                };
                GenericMeshes[key] = m;
            }
            return m;
        }
    }

    private static readonly Dictionary<string, DeviceMesh> GenericMeshes = [];

    /// <summary>
    /// Lo montado por fuera en el techo, el suelo y los laterales (prensaestopas, ventiladores, rejillas). Cada cara
    /// con su base: U a lo ancho de la cara como se ve en el desarrollo, V hacia fuera, W hacia arriba de la cara.
    /// </summary>
    private void Walls(PanelDocument doc)
    {
        var e = doc.Enclosure;
        float W = (float)(e.Width / 1000), H = (float)(e.Height / 1000), D = (float)(e.Depth / 1000);
        foreach (var d in doc.OnWalls)
        {
            var (basis, faceH) = d.Location switch
            {
                DeviceLocation.Roof => (new Basis(new Vector3(0, 0, H), Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY), D),
                DeviceLocation.Floor => (new Basis(new Vector3(0, D, 0), Vector3.UnitX, -Vector3.UnitZ, -Vector3.UnitY), D),
                DeviceLocation.LeftSide => (new Basis(new Vector3(0, D, 0), -Vector3.UnitY, -Vector3.UnitX, Vector3.UnitZ), H),
                _ => (new Basis(new Vector3(W, 0, 0), Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ), H),
            };
            if (WallMesh(d) is not var (mesh, sx, sz)) continue;
            Vector3 M(Vector3 v) => basis.At((d.X + v.X * sx) / 1000, v.Y / 1000, faceH - (d.Y + d.Height - v.Z * sz) / 1000);
            foreach (var (a, b, c, color) in mesh.Triangles) Triangles.Add(new Triangle(M(a), M(b), M(c), color));
            if (d.Kind != "prensaestopas")
                Labels.Add((basis.At((d.X + d.Width / 2) / 1000, Math.Max(0, mesh.Max.Y) / 1000 + 0.02, faceH - (d.Y + d.Height / 2) / 1000), d.Tag));
        }
    }

    /// <summary>
    /// Canaleta o bandeja con su forma: fondo, paredes con las ranuras entre dedos (oscuras), tapa; la bandeja
    /// perforada sin tapa y con agujeros; la de rejilla, de varillas.
    /// </summary>
    private void DuctModel3D(Duct k, Func<double, double, double, Vector3> P, bool cover = true,
        DuctJoints.Ends? bodyEnds = null, DuctJoints.Ends? coverEnds = null)
    {
        double L = k.Length, Wd = k.Width, dd = k.Depth / 1000;
        var color = k.Color ?? DuctColor;
        // Puntas: rectas (0 y L) o cortadas en diagonal en una esquina; la tapa puede ir distinta que la canaleta.
        var be = bodyEnds ?? new DuctJoints.Ends(0, 0, L, L);
        var ce = coverEnds ?? be;
        double S(double b) => be.StartAt(b, Wd);
        double E(double b) => be.EndAt(b, Wd);
        // a = a lo largo, b = a lo ancho (mm), h = altura sobre la placa (m).
        Vector3 Pt(double a, double b, double h) => k.Vertical ? P(k.X + b, k.Y + a, h) : P(k.X + a, k.Y + b, h);
        // Pieza a lo largo con sus puntas cortadas como las de la canaleta (o la tapa).
        void T(DuctJoints.Ends en, double b0, double b1, double h0, double h1, uint c)
        {
            double s0 = en.StartAt(b0, Wd), s1 = en.StartAt(b1, Wd), e0 = en.EndAt(b0, Wd), e1 = en.EndAt(b1, Wd);
            Vector3 p0 = Pt(s0, b0, h0), p1 = Pt(e0, b0, h0), p2 = Pt(e1, b1, h0), p3 = Pt(s1, b1, h0);
            Vector3 q0 = Pt(s0, b0, h1), q1 = Pt(e0, b0, h1), q2 = Pt(e1, b1, h1), q3 = Pt(s1, b1, h1);
            Quad(p0, p1, q1, q0, c);
            Quad(p1, p2, q2, q1, c);
            Quad(p2, p3, q3, q2, c);
            Quad(p3, p0, q0, q3, c);
            Quad(q0, q1, q2, q3, c);
            Quad(p3, p2, p1, p0, c);
        }
        void TB(double b0, double b1, double h0, double h1, uint c) => T(be, b0, b1, h0, h1, c);
        // Tramo de a lo ancho (en «a») que queda dentro de la canaleta, o null si cae fuera por el corte.
        (double B0, double B1)? Across(double a, double b0, double b1)
        {
            double lo = b0, hi = b1;
            foreach (var (f0, f1, start) in new[] { (S(b0), S(b1), true), (E(b0), E(b1), false) })
            {
                if (Math.Abs(f1 - f0) < 1e-9)
                {
                    if (start ? a < f0 : a > f0) return null;
                    continue;
                }
                // Punto del corte en ese «a»; según hacia dónde va la diagonal, se queda un lado u otro.
                var bc = b0 + (a - f0) / (f1 - f0) * (b1 - b0);
                var keepAbove = start ? f1 < f0 : f1 > f0;
                if (keepAbove) lo = Math.Max(lo, bc); else hi = Math.Min(hi, bc);
            }
            return hi - lo > 0.5 ? (lo, hi) : null;
        }
        void B(double a0, double a1, double b0, double b1, double h0, double h1, uint c)
        {
            var p = Pt(a0, b0, h0);
            var q = Pt(a1, b1, h1);
            Box(Vector3.Min(p, q), Vector3.Max(p, q), c);
        }
        void Q(double a0, double a1, double b, double h0, double h1, uint c) => Quad(Pt(a0, b, h0), Pt(a1, b, h0), Pt(a1, b, h1), Pt(a0, b, h1), c);
        void QFloor(double a0, double a1, double b0, double b1, double h, uint c) => Quad(Pt(a0, b0, h), Pt(a1, b0, h), Pt(a1, b1, h), Pt(a0, b1, h), c);
        double aMin = Math.Min(be.S0, be.SW), aMax = Math.Max(be.E0, be.EW);

        var model = k.Model;
        switch (k.Style)
        {
            case DuctStyle.BandejaRejilla:
            {
                // Varillas de Ø4 mm: largueros en el fondo y en los bordes, y «U» transversales cada 50 mm.
                const double t = 4;
                var wire = color;
                foreach (var b in new[] { 0.0, Wd * 0.25, Wd * 0.5, Wd * 0.75, Wd - t })
                    TB(b, b + t, 0, t / 1000, wire);
                TB(0, t, dd - t / 1000, dd, wire);
                TB(Wd - t, Wd, dd - t / 1000, dd, wire);
                var pitch = model?.Pitch > 0 ? model.Pitch : 50;
                for (var a = aMin + pitch / 2; a < aMax; a += pitch)
                {
                    if (Across(a, 0, Wd) is not { } x) continue;
                    B(a - t / 2, a + t / 2, x.B0, x.B1, 0, t / 1000, wire);
                    if (x.B0 < t) B(a - t / 2, a + t / 2, 0, t, 0, dd, wire);
                    if (x.B1 > Wd - t) B(a - t / 2, a + t / 2, Wd - t, Wd, 0, dd, wire);
                }
                break;
            }
            case DuctStyle.BandejaPerforada:
            {
                // Chapa en U de 1 mm, sin tapa, con agujeros alargados en el fondo y en las alas.
                var hole = AccessoryMeshes.Shade(color, 0.35);
                TB(0, Wd, 0, 0.001, color);
                TB(0, 1, 0, dd, color);
                TB(Wd - 1, Wd, 0, dd, color);
                for (var a = aMin + 10.0; a + 12 < aMax; a += model?.Pitch > 0 ? model.Pitch : 25)
                {
                    if (Across(a, 0, Wd) is not { } x0 || Across(a + 12, 0, Wd) is not { } x1) continue;
                    bool In(double b) => b >= Math.Max(x0.B0, x1.B0) && b <= Math.Min(x0.B1, x1.B1);
                    if (In(Wd / 2 - 3) && In(Wd / 2 + 3)) QFloor(a, a + 12, Wd / 2 - 3, Wd / 2 + 3, 0.0012, hole);
                    if (Wd >= 100)
                    {
                        if (In(Wd * 0.22 - 3) && In(Wd * 0.22 + 3)) QFloor(a, a + 12, Wd * 0.22 - 3, Wd * 0.22 + 3, 0.0012, hole);
                        if (In(Wd * 0.78 - 3) && In(Wd * 0.78 + 3)) QFloor(a, a + 12, Wd * 0.78 - 3, Wd * 0.78 + 3, 0.0012, hole);
                    }
                    if (In(0)) Q(a, a + 12, -0.2, dd * 0.4, dd * 0.6, hole);
                    if (In(Wd)) Q(a, a + 12, Wd + 0.2, dd * 0.4, dd * 0.6, hole);
                }
                break;
            }
            default:
            {
                // Fondo, dos paredes de 2 mm y la tapa algo más clara por encima.
                TB(1, Wd - 1, 0, 0.002, color);
                TB(0, 2, 0, dd, color);
                TB(Wd - 2, Wd, 0, dd, color);
                // Sin tapa se ven los hilos por dentro (y la reserva de cable en U).
                if (cover)
                {
                    T(ce, -0.5, Wd + 0.5, dd, dd + 0.002, Lighter(color));
                    // Junta de la tapa en cada punta (en una esquina, la línea recta o la diagonal del corte).
                    var seam = AccessoryMeshes.Shade(color, 0.55);
                    var hs = dd + 0.0022;
                    Lines.Add((Pt(ce.StartAt(-0.5, Wd), -0.5, hs), Pt(ce.StartAt(Wd + 0.5, Wd), Wd + 0.5, hs), seam, 1.2f));
                    Lines.Add((Pt(ce.EndAt(-0.5, Wd), -0.5, hs), Pt(ce.EndAt(Wd + 0.5, Wd), Wd + 0.5, hs), seam, 1.2f));
                }
                if (k.Style == DuctStyle.Cerrada) break;
                var fine = k.Style == DuctStyle.RanuradaFina;
                var gap = model?.SlotGap > 0 ? model.SlotGap : fine ? 4.8 : 6;
                var pitch = model?.Pitch > 0 ? model.Pitch : fine ? 10.2 : 12.5;
                var slot = AccessoryMeshes.Shade(color, 0.42);
                // Ranuras desde arriba hasta un cuarto del alto (lo que queda abajo es la pared entera); cada pared
                // con las suyas, sin pasar del corte de la punta.
                for (var a = aMin + pitch - gap / 2; a + gap < aMax - 2; a += pitch)
                {
                    if (a > S(0) + 2 && a + gap < E(0) - 2) Q(a, a + gap, -0.2, dd * 0.22, dd, slot);
                    if (a > S(Wd) + 2 && a + gap < E(Wd) - 2) Q(a, a + gap, Wd + 0.2, dd * 0.22, dd, slot);
                }
                break;
            }
        }
    }

    private static uint Lighter(uint c)
    {
        uint L(int shift) => (uint)Math.Min(255, ((c >> shift) & 0xFF) + 22);
        return 0xFF000000 | (L(16) << 16) | (L(8) << 8) | L(0);
    }

    public static uint PilotColor(string description) =>
        description.Contains("rojo") ? 0xFFE53935 : description.Contains("ámbar") ? 0xFFFFB300
        : description.Contains("azul") ? 0xFF1E88E5 : description.Contains("blanco") ? 0xFFF5F5F5 : 0xFF43A047;

    // ------------------------------------------------------------------ primitivas

    private void Box(Vector3 a, Vector3 b, uint c)
    {
        var basis = new Basis(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        BoxIn(basis, a.X, b.X, a.Y, b.Y, a.Z, b.Z, c);
    }

    private void BoxIn(Basis f, double u0, double u1, double v0, double v1, double w0, double w1, uint c)
    {
        Span<Vector3> p =
        [
            f.At(u0, v0, w0), f.At(u1, v0, w0), f.At(u1, v1, w0), f.At(u0, v1, w0),
            f.At(u0, v0, w1), f.At(u1, v0, w1), f.At(u1, v1, w1), f.At(u0, v1, w1),
        ];
        Quad(p[0], p[1], p[5], p[4], c);
        Quad(p[1], p[2], p[6], p[5], c);
        Quad(p[2], p[3], p[7], p[6], c);
        Quad(p[3], p[0], p[4], p[7], c);
        Quad(p[4], p[5], p[6], p[7], c);
        Quad(p[3], p[2], p[1], p[0], c);
    }

    private void Cylinder(Basis f, double cu, double cw, double r, double v0, double v1, uint c, int seg = 14)
    {
        for (var i = 0; i < seg; i++)
        {
            double a0 = 2 * Math.PI * i / seg, a1 = 2 * Math.PI * (i + 1) / seg;
            var p0 = f.At(cu + r * Math.Cos(a0), v0, cw + r * Math.Sin(a0));
            var p1 = f.At(cu + r * Math.Cos(a1), v0, cw + r * Math.Sin(a1));
            var q0 = f.At(cu + r * Math.Cos(a0), v1, cw + r * Math.Sin(a0));
            var q1 = f.At(cu + r * Math.Cos(a1), v1, cw + r * Math.Sin(a1));
            Quad(p0, p1, q1, q0, c);
            Triangles.Add(new Triangle(f.At(cu, v1, cw), q0, q1, c));
        }
    }

    /// <summary>Cilindro con el eje a lo alto (w), centrado en (u, v): ejes de bisagra.</summary>
    private void CylinderW(Basis f, double cu, double cv, double r, double w0, double w1, uint c, int seg = 12)
    {
        for (var i = 0; i < seg; i++)
        {
            double a0 = 2 * Math.PI * i / seg, a1 = 2 * Math.PI * (i + 1) / seg;
            var p0 = f.At(cu + r * Math.Cos(a0), cv + r * Math.Sin(a0), w0);
            var p1 = f.At(cu + r * Math.Cos(a1), cv + r * Math.Sin(a1), w0);
            var q0 = f.At(cu + r * Math.Cos(a0), cv + r * Math.Sin(a0), w1);
            var q1 = f.At(cu + r * Math.Cos(a1), cv + r * Math.Sin(a1), w1);
            Quad(p0, p1, q1, q0, c);
            Triangles.Add(new Triangle(f.At(cu, cv, w1), q0, q1, c));
            Triangles.Add(new Triangle(f.At(cu, cv, w0), p1, p0, c));
        }
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint color)
    {
        Triangles.Add(new Triangle(a, b, c, color));
        Triangles.Add(new Triangle(a, c, d, color));
    }

}
