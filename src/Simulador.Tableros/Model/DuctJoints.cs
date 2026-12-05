namespace Simulador.Tableros.Model;

/// <summary>Cómo se cortan dos canaletas que se unen en esquina (a 90°).</summary>
public enum CornerBody
{
    /// <summary>Las dos en diagonal (inglete a 45°): cada una llega hasta la esquina de fuera.</summary>
    Diagonal,
    /// <summary>Corte recto: la horizontal sigue hasta la esquina de fuera y la vertical se para contra ella.</summary>
    PasaHorizontal,
    /// <summary>Corte recto: la vertical sigue y la horizontal se para contra ella.</summary>
    PasaVertical,
    /// <summary>Corte recto, tal como están dibujadas (las dos se montan o las dos se quedan cortas).</summary>
    ComoEsta,
}

/// <summary>
/// Esquina entre una canaleta horizontal y una vertical que acaban (o empiezan) en el mismo sitio. El «cuadro» de la
/// esquina es el cruce de sus dos bandas: X de la vertical × Y de la horizontal.
/// </summary>
public sealed record DuctCorner(Duct H, bool HAtEnd, Duct V, bool VAtEnd)
{
    public double X0 => V.X;
    public double X1 => V.X + V.Width;
    public double Y0 => H.Y;
    public double Y1 => H.Y + H.Width;

    /// <summary>La otra canaleta de la esquina.</summary>
    public Duct Other(Duct k) => k == H ? V : H;
    public bool AtEndOf(Duct k) => k == H ? HAtEnd : VAtEnd;

    /// <summary>Punta de la canaleta en la esquina, a lo largo de ella (mm desde su X/Y): (cerca, lejos) del cuadro.</summary>
    public (double Near, double Far) Span(Duct k)
    {
        var (a0, a1) = k == H ? (X0 - H.X, X1 - H.X) : (Y0 - V.Y, Y1 - V.Y);
        return AtEndOf(k) ? (a0, a1) : (a1, a0);
    }

    /// <summary>
    /// Lado de fuera de la canaleta (el contrario a donde va la otra): false = su borde de arriba/izquierda (b = 0),
    /// true = el de abajo/derecha (b = ancho).
    /// </summary>
    public bool OuterIsFar(Duct k) => k == H ? VAtEnd : HAtEnd;

    /// <summary>Esquina de fuera y de dentro (mm, en la placa): por ellas pasa el corte en diagonal.</summary>
    public ((double X, double Y) Outer, (double X, double Y) Inner) Diagonal()
    {
        // La horizontal viene de la izquierda si acaba aquí; la vertical viene de arriba si acaba aquí.
        var ox = HAtEnd ? X1 : X0;
        var ix = HAtEnd ? X0 : X1;
        var oy = VAtEnd ? Y1 : Y0;
        var iy = VAtEnd ? Y0 : Y1;
        return ((ox, oy), (ix, iy));
    }

    public string Name => $"{(VAtEnd ? "abajo" : "arriba")} a la {(HAtEnd ? "derecha" : "izquierda")}";
}

/// <summary>
/// Esquinas entre canaletas y la forma de sus puntas (corte recto o en diagonal), en la canaleta y en la tapa.
/// La forma de una punta se da como (a en b = 0, a en b = ancho): a es la distancia a lo largo desde X/Y y b la
/// posición a lo ancho; entre medias el corte es recto (una diagonal si los dos valores difieren).
/// </summary>
public static class DuctJoints
{
    /// <summary>Holgura (mm) para dar por unida una punta que no llega justo al borde de la otra canaleta.</summary>
    public const double Tolerance = 10;

    /// <summary>Forma de las dos puntas: inicio (S0, SW) y fin (E0, EW).</summary>
    public readonly record struct Ends(double S0, double SW, double E0, double EW)
    {
        public double StartAt(double b, double w) => w <= 0 ? S0 : S0 + (SW - S0) * b / w;
        public double EndAt(double b, double w) => w <= 0 ? E0 : E0 + (EW - E0) * b / w;
    }

    public static IEnumerable<DuctCorner> Corners(PanelDocument doc, bool rear)
    {
        var ducts = doc.DuctsOf(rear).ToList();
        foreach (var h in ducts.Where(k => !k.Vertical))
        foreach (var v in ducts.Where(k => k.Vertical))
        foreach (var hEnd in new[] { false, true })
        foreach (var vEnd in new[] { false, true })
            if (Meets(h, hEnd, v, vEnd))
                yield return new DuctCorner(h, hEnd, v, vEnd);
    }

    /// <summary>La esquina en la que está esa punta de la canaleta, o null si esa punta está suelta (o en una T).</summary>
    public static DuctCorner? CornerAt(PanelDocument doc, Duct k, bool atEnd) =>
        Corners(doc, k.Rear).FirstOrDefault(c => (c.H == k || c.V == k) && c.AtEndOf(k) == atEnd);

    private static bool Meets(Duct h, bool hEnd, Duct v, bool vEnd)
    {
        var hx = hEnd ? h.X + h.Length : h.X;
        var vy = vEnd ? v.Y + v.Length : v.Y;
        if (hx < v.X - Tolerance || hx > v.X + v.Width + Tolerance) return false;
        if (vy < h.Y - Tolerance || vy > h.Y + h.Width + Tolerance) return false;
        // El resto de cada una tiene que quedar a un lado de la otra (si la cruza, es una T o un cruce).
        var hSide = hEnd ? h.X < v.X : h.X + h.Length > v.X + v.Width;
        var vSide = vEnd ? v.Y < h.Y : v.Y + v.Length > h.Y + h.Width;
        return hSide && vSide;
    }

    /// <summary>Cómo están cortadas ahora las dos canaletas de la esquina.</summary>
    public static CornerBody BodyOf(DuctCorner c)
    {
        if (Cut(c.H, c.HAtEnd) == DuctCut.Diagonal || Cut(c.V, c.VAtEnd) == DuctCut.Diagonal) return CornerBody.Diagonal;
        bool hPasses = Passes(c, c.H), vPasses = Passes(c, c.V);
        return hPasses && !vPasses ? CornerBody.PasaHorizontal : vPasses && !hPasses ? CornerBody.PasaVertical : CornerBody.ComoEsta;
    }

    public static bool CoverDiagonal(DuctCorner c) =>
        CoverCut(c.H, c.HAtEnd) == DuctCut.Diagonal || CoverCut(c.V, c.VAtEnd) == DuctCut.Diagonal;

    /// <summary>La punta guardada llega más cerca del lado de fuera del cuadro que del de dentro.</summary>
    private static bool Passes(DuctCorner c, Duct k)
    {
        var (near, far) = c.Span(k);
        var end = c.AtEndOf(k) ? k.Length : 0;
        return Math.Abs(end - far) < Math.Abs(end - near);
    }

    private static DuctCut Cut(Duct k, bool atEnd) => atEnd ? k.EndCut : k.StartCut;
    private static DuctCut CoverCut(Duct k, bool atEnd) => atEnd ? k.CoverEndCut : k.CoverStartCut;

    /// <summary>
    /// Cambia el corte de una esquina: ajusta el largo de las dos canaletas (para que la lista de materiales dé el
    /// largo que hay que cortar) y guarda el tipo de corte en sus puntas, el de la canaleta y el de la tapa.
    /// </summary>
    public static void Apply(DuctCorner c, CornerBody body, bool coverDiagonal)
    {
        var bodyCut = body == CornerBody.Diagonal ? DuctCut.Diagonal : DuctCut.Recto;
        foreach (var k in new[] { c.H, c.V })
        {
            var atEnd = c.AtEndOf(k);
            var (near, far) = c.Span(k);
            var to = body switch
            {
                CornerBody.Diagonal => far,
                CornerBody.PasaHorizontal => k == c.H ? far : near,
                CornerBody.PasaVertical => k == c.V ? far : near,
                _ => atEnd ? k.Length : 0,
            };
            SetEnd(k, atEnd, to);
            var cover = coverDiagonal ? DuctCut.Diagonal : DuctCut.Recto;
            if (atEnd) { k.EndCut = bodyCut; k.CoverEndCut = cover; }
            else { k.StartCut = bodyCut; k.CoverStartCut = cover; }
        }
    }

    /// <summary>Lleva una punta a la posición «to» (mm a lo largo desde la X/Y actual); la otra punta no se mueve.</summary>
    public static void SetEnd(Duct k, bool atEnd, double to)
    {
        if (atEnd) { k.Length = Math.Max(MinLength, to); return; }
        var end = k.Length;
        to = Math.Min(to, end - MinLength);
        if (k.Vertical) k.Y += to; else k.X += to;
        k.Length = end - to;
    }

    public const double MinLength = 20;

    /// <summary>Forma de las puntas de la canaleta (cover = false) o de su tapa (cover = true).</summary>
    public static Ends Shape(PanelDocument doc, Duct k, bool cover)
    {
        var (s0, sw) = EndShape(doc, k, false, cover);
        var (e0, ew) = EndShape(doc, k, true, cover);
        return new Ends(s0, sw, e0, ew);
    }

    private static (double B0, double BW) EndShape(PanelDocument doc, Duct k, bool atEnd, bool cover)
    {
        var stored = atEnd ? k.Length : 0;
        if (CornerAt(doc, k, atEnd) is not { } c) return (stored, stored);
        var (near, far) = c.Span(k);
        var mode = BodyOf(c);
        if (cover && CoverDiagonal(c)) mode = CornerBody.Diagonal;
        else if (cover && mode == CornerBody.Diagonal) mode = CornerBody.PasaHorizontal; // tapa recta sobre canaleta en diagonal
        switch (mode)
        {
            case CornerBody.Diagonal:
                // El borde de fuera llega al lado lejano del cuadro; el de dentro, al cercano.
                return c.OuterIsFar(k) ? (near, far) : (far, near);
            case CornerBody.PasaHorizontal:
                return k == c.H ? (far, far) : (near, near);
            case CornerBody.PasaVertical:
                return k == c.V ? (far, far) : (near, near);
            default:
                return (stored, stored);
        }
    }

    /// <summary>Contorno en la placa (mm) de la canaleta o de su tapa, con sus cortes: 4 puntos.</summary>
    public static (double X, double Y)[] Outline(PanelDocument doc, Duct k, bool cover = false)
    {
        var s = Shape(doc, k, cover);
        double w = k.Width;
        (double X, double Y) P(double a, double b) => k.Vertical ? (k.X + b, k.Y + a) : (k.X + a, k.Y + b);
        return [P(s.S0, 0), P(s.E0, 0), P(s.EW, w), P(s.SW, w)];
    }

    public static string BodyName(CornerBody b) => b switch
    {
        CornerBody.Diagonal => "En diagonal (inglete a 45°)",
        CornerBody.PasaHorizontal => "Recto, sigue la horizontal",
        CornerBody.PasaVertical => "Recto, sigue la vertical",
        _ => "Recto, como está dibujada",
    };
}
