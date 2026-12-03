namespace Simulador.Tableros.Model;

/// <summary>
/// Accesorios de la envolvente por fabricante: ventiladores con filtro, filtros de salida, rejillas y prensaestopas.
/// Medidas de las fichas y catálogos de cada fabricante (marcadas como oficiales) o, cuando la ficha no se pudo leer,
/// las típicas de la serie (marcadas para comprobar). El modelo 3D se dibuja con esas medidas: sin logotipos.
/// Los STEP oficiales de cada web se pueden importar igual que los de los aparatos (Archivo › Importar librería).
/// </summary>
public static class AccessoryCatalog
{
    private const string RittalTech = "rittal.com, datos técnicos TopTherm (3_2900) y catálogo 35 p. 394";
    private const string Pfannenberg = "pfannenberg.com, ficha PF 22000 y hoja Filterfans 4.0 PF 22.000 | PFA 20.000";
    private const string SeClimaSys = "Ficha Schneider Electric NSYCVF38M230PF (ClimaSys CV)";
    private const string Lapp = "Catálogo principal LAPP 2018/19 p. 696 y hoja LAPP SKINTOP MS-M";
    private const string HagerVz = "hager.com, ficha VZ020M";
    private const string Phoenix = "phoenixcontact.com, ficha del artículo";

    private static readonly List<(CatalogItem Item, double Min, double Max)> MetalRanges = [];
    public static IReadOnlyList<CatalogItem> Items { get; } = Build();

    /// <summary>
    /// Prensaestopas metálico (LAPP SKINTOP MS-M) cuyo rango de apriete abarca el diámetro exterior del cable (mm):
    /// el más pequeño que sirve con 1 mm de margen arriba, o el mayor si ninguno llega.
    /// </summary>
    public static CatalogItem GlandFor(double cableDiameter) =>
        MetalRanges.FirstOrDefault(r => cableDiameter >= r.Min && cableDiameter <= r.Max - 1).Item ?? MetalRanges[^1].Item;

    /// <summary>Diámetro exterior aproximado (mm) de una manguera de <paramref name="conductors"/> hilos de <paramref name="section"/> mm².</summary>
    public static double CableDiameter(int conductors, double section) =>
        Math.Round(5 + 1.9 * Math.Sqrt(Math.Max(1, conductors)) * Math.Sqrt(Math.Max(0.5, section)), 1);

    private static List<CatalogItem> Build()
    {
        var list = new List<CatalogItem>();

        // ---------------- Ventiladores con filtro y filtros de salida
        // Rittal TopTherm: medidas exteriores, recorte y fondo fuera/dentro de la tabla oficial; caudal de la ficha.
        void Rittal(string fan, string outlet, double size, double cut, double outFan, double inFan, double outFilter, double inFilter, double flow, bool flowOfficial)
        {
            var src = RittalTech + (flowOfficial ? "" : $"; caudal típico de la serie ({flow:0} m³/h), compruébalo en la ficha");
            list.Add(Fan("Rittal", $"SK {fan}", $"Ventilador con filtro TopTherm {flow:0} m³/h, recorte {cut:0}×{cut:0} mm", size, size, cut, outFan, inFan, flow, true, src));
            list.Add(OutletFilter("Rittal", $"SK {outlet}", $"Filtro de salida TopTherm para recorte {cut:0}×{cut:0} mm", size, size, cut, outFilter, inFilter, true, RittalTech));
        }
        Rittal("3237.100", "3237.200", 116.5, 92, 16, 43, 16, 12, 20, true);
        Rittal("3238.100", "3238.200", 148.5, 124, 16, 58.5, 16, 14, 55, true);
        Rittal("3239.100", "3239.200", 204, 177, 24, 90, 24, 23, 105, false);
        Rittal("3240.100", "3240.200", 255, 224, 25, 107, 24, 23, 180, false);
        Rittal("3243.100", "3243.200", 323, 292, 25, 118.5, 24, 23, 550, false);
        list.Add(Fan("Rittal", "SK 3244.100", "Ventilador con filtro TopTherm 700 m³/h, recorte 292×292 mm", 323, 323, 292, 25, 130.5, 700, true,
            RittalTech + "; caudal típico de la serie (700 m³/h), compruébalo en la ficha"));

        // Pfannenberg: la PF 22000 / PFA 20000 con la ficha; el resto de la serie con medidas típicas.
        list.Add(Fan("Pfannenberg", "PF 22000", "Filterfan 56 m³/h (230 V, IP55), recorte 125×125 mm", 145, 145, 125, 5, 70, 56, true, Pfannenberg));
        list.Add(OutletFilter("Pfannenberg", "PFA 20000", "Filtro de salida para recorte 125×125 mm", 145, 145, 125, 5, 26, true, Pfannenberg));
        const string pfTypical = "Medidas típicas de la serie Pfannenberg PF: compruébalas en pfannenberg.com";
        list.Add(Fan("Pfannenberg", "PF 11000", "Filterfan 20 m³/h, recorte 92×92 mm", 116, 116, 92, 5, 50, 20, false, pfTypical));
        list.Add(OutletFilter("Pfannenberg", "PFA 10000", "Filtro de salida para recorte 92×92 mm", 116, 116, 92, 5, 20, false, pfTypical));
        list.Add(Fan("Pfannenberg", "PF 32000", "Filterfan 120 m³/h, recorte 177×177 mm", 204, 204, 177, 5, 90, 120, false, pfTypical));
        list.Add(OutletFilter("Pfannenberg", "PFA 30000", "Filtro de salida para recorte 177×177 mm", 204, 204, 177, 5, 26, false, pfTypical));
        list.Add(Fan("Pfannenberg", "PF 42000", "Filterfan 180 m³/h, recorte 224×224 mm", 250, 250, 224, 5, 105, 180, false, pfTypical));
        list.Add(OutletFilter("Pfannenberg", "PFA 40000", "Filtro de salida para recorte 224×224 mm", 250, 250, 224, 5, 26, false, pfTypical));
        list.Add(Fan("Pfannenberg", "PF 65000", "Filterfan 550 m³/h, recorte 292×292 mm", 323, 323, 292, 5, 120, 550, false, pfTypical));
        list.Add(OutletFilter("Pfannenberg", "PFA 60000", "Filtro de salida para recorte 292×292 mm", 323, 323, 292, 5, 30, false, pfTypical));

        // Schneider ClimaSys CV: la de 38 m³/h con su ficha (117 × 137 × 49 mm); el resto, medidas típicas.
        list.Add(Fan("Schneider Electric", "NSYCVF38M230PF", "Ventilador con filtro ClimaSys CV 38 m³/h, 230 V, IP54, recorte 92×92 mm", 117, 137, 92, 12, 37, 38, true, SeClimaSys));
        const string seTypical = "Medidas típicas de la serie ClimaSys CV: se.com no deja leer las fichas, compruébalas";
        list.Add(OutletFilter("Schneider Electric", "NSYCAG92LPF", "Rejilla de salida con filtro ClimaSys para recorte 92×92 mm", 117, 137, 92, 12, 15, false, seTypical));
        list.Add(Fan("Schneider Electric", "NSYCVF85M230PF", "Ventilador con filtro ClimaSys CV 85 m³/h, recorte 125×125 mm", 150, 172, 125, 14, 60, 85, false, seTypical));
        list.Add(OutletFilter("Schneider Electric", "NSYCAG125LPF", "Rejilla de salida con filtro ClimaSys para recorte 125×125 mm", 150, 172, 125, 14, 15, false, seTypical));
        list.Add(Fan("Schneider Electric", "NSYCVF165M230PF", "Ventilador con filtro ClimaSys CV 165 m³/h, recorte 223×223 mm", 250, 276, 223, 16, 90, 165, false, seTypical));
        list.Add(OutletFilter("Schneider Electric", "NSYCAG223LPF", "Rejilla de salida con filtro ClimaSys para recorte 223×223 mm", 250, 276, 223, 16, 20, false, seTypical));
        list.Add(Fan("Schneider Electric", "NSYCVF560M230PF", "Ventilador con filtro ClimaSys CV 560 m³/h, recorte 291×291 mm", 320, 346, 291, 18, 120, 560, false, seTypical));
        list.Add(OutletFilter("Schneider Electric", "NSYCAG291LPF", "Rejilla de salida con filtro ClimaSys para recorte 291×291 mm", 320, 346, 291, 18, 22, false, seTypical));

        // Rejillas de lamas sin filtro (genéricas): para huecos de ventilación natural en laterales o puerta.
        foreach (var (w, h) in new[] { (100.0, 100.0), (150.0, 100.0), (200.0, 150.0), (300.0, 150.0), (400.0, 200.0) })
            list.Add(new CatalogItem("Genérico", $"Rejilla {w:0}×{h:0}", "rejilla", $"Rejilla de ventilación de lamas {w:0}×{h:0} mm (sin filtro)", w, h, 2, 0,
                DeviceLocation.LeftSide, false, false, "Medida de hueco habitual; sin fabricante")
            { Mesh = AccessoryMeshes.Louvre(w, h) });

        // ---------------- Prensaestopas
        // LAPP SKINTOP MS-M (latón niquelado): rango, entrecaras, largo total y largo de rosca de la tabla oficial.
        foreach (var (size, art, range, sw, len, thread) in new[]
                 {
                     (12, "53112000", "3–7", 16.0, 26.5, 6.5), (16, "53112010", "4,5–10", 20.0, 32.0, 7.0), (20, "53112020", "7–13", 24.0, 35.5, 8.0),
                     (25, "53112030", "9–17", 29.0, 37.5, 8.0), (32, "53112040", "11–21", 36.0, 42.2, 9.0), (40, "53112050", "19–28", 45.0, 49.5, 9.0),
                     (50, "53112060", "27–35", 54.0, 52.0, 10.0), (63, "53112070", "34–45", 67.0, 61.3, 15.0),
                 })
        {
            list.Add(Gland("LAPP", $"SKINTOP MS-M {size}x1,5 ({art})", $"Prensaestopas metálico latón niquelado M{size}, cable Ø{range} mm", size, sw, len, thread, true, null, true, Lapp));
            var r = range.Replace(',', '.').Split('–');
            MetalRanges.Add((list[^1], double.Parse(r[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(r[1], System.Globalization.CultureInfo.InvariantCulture)));
        }
        // SKINTOP ST-M (poliamida gris RAL 7001): misma serie; medidas como las MS-M (compruébalas en la ficha).
        foreach (var (size, art, sw, len, thread) in new[]
                 {
                     (12, "53111000", 15.0, 22.0, 8.0), (16, "53111010", 19.0, 25.0, 8.0), (20, "53111020", 24.0, 29.0, 9.0), (25, "53111030", 29.0, 33.0, 9.0),
                     (32, "53111040", 36.0, 37.0, 10.0), (40, "53111050", 45.0, 43.0, 10.0), (50, "53111060", 55.0, 47.0, 11.0), (63, "53111070", 68.0, 52.0, 12.0),
                 })
            list.Add(Gland("LAPP", $"SKINTOP ST-M {size}x1,5 ({art})", $"Prensaestopas de plástico (poliamida gris) M{size}", size, sw, len, thread, false, null, false,
                "Medidas típicas de la serie LAPP SKINTOP ST-M: compruébalas en lapp.com"));

        // Hager VZ (poliamida gris claro RAL 7035): la M20 con su ficha.
        list.Add(Gland("Hager", "VZ020M", "Prensaestopas de plástico M20 IP65 con contratuerca, cable Ø8–13 mm", 20, 24, 36, 8, false, AccessoryMeshes.Ral7035, true, HagerVz));
        foreach (var (size, sw, len, thread) in new[] { (16, 20.0, 31.0, 8.0), (25, 29.0, 40.0, 8.0), (32, 36.0, 45.0, 10.0) })
            list.Add(Gland("Hager", $"VZ0{size}M", $"Prensaestopas de plástico M{size} IP65 con contratuerca", size, sw, len, thread, false, AccessoryMeshes.Ral7035, false,
                "Medidas típicas de la serie Hager VZ (la ficha leída es la de la M20): compruébalas"));

        // Phoenix Contact G-INS (poliamida): todos M20, con su ficha.
        list.Add(Gland("Phoenix Contact", "1411133 G-INS-M20-S68N-PNES-BK", "Prensaestopas de plástico negro M20, cable Ø6–12 mm", 20, 24, 42, 10, false, 0xFF26292C, true, Phoenix));
        list.Add(Gland("Phoenix Contact", "1411125 G-INS-M20-S68N-PNES-GY", "Prensaestopas de plástico gris RAL 7001 M20, cable Ø6–12 mm", 20, 24, 42, 10, false, AccessoryMeshes.Ral7001, true, Phoenix));
        list.Add(Gland("Phoenix Contact", "1424471 G-INS-M20-L68N-PNES-LGY", "Prensaestopas de plástico gris claro M20, cable Ø10–14 mm", 20, 27, 43, 10, false, AccessoryMeshes.Ral7035, true, Phoenix));
        list.Add(Gland("Phoenix Contact", "1424476 G-INS-M20-L68N-PNES-GY", "Prensaestopas de plástico gris M20, cable Ø10–14 mm", 20, 27, 42, 10, false, AccessoryMeshes.Ral7001, true, Phoenix));
        list.Add(Gland("Phoenix Contact", "1424515 G-INS-M20-S69N-ESKV", "Prensaestopas de plástico gris claro M20 IP68/IP69, cable Ø6–13 mm", 20, 24, 41, 15, false, AccessoryMeshes.Ral7035, true, Phoenix));

        // PFLITSCH blueglobe (latón niquelado): medidas típicas (no se pudo leer la ficha).
        foreach (var (size, sw, len, thread) in new[] { (12, 15.0, 26.0, 6.0), (16, 19.0, 30.0, 6.0), (20, 24.0, 33.0, 6.0), (25, 30.0, 37.0, 7.0), (32, 36.0, 41.0, 8.0), (40, 46.0, 47.0, 8.0) })
            list.Add(Gland("PFLITSCH", $"blueglobe bg 2{size}ms", $"Prensaestopas metálico blueglobe M{size}", size, sw, len, thread, true, null, false,
                "Medidas típicas de la serie PFLITSCH blueglobe: compruébalas en pflitsch.de"));
        return list;
    }

    private static CatalogItem Fan(string brand, string reference, string description, double w, double h, double cut, double outside, double inside,
        double flow, bool verified, string source) =>
        new(brand, reference, "ventilador", description, w, h, inside, 0, DeviceLocation.Door, false, verified, source)
        {
            AirFlow = flow, Mesh = AccessoryMeshes.FanFilter(w, h, cut, outside, inside, fan: true),
        };

    private static CatalogItem OutletFilter(string brand, string reference, string description, double w, double h, double cut, double outside, double inside,
        bool verified, string source) =>
        new(brand, reference, "filtro_salida", description, w, h, inside, 0, DeviceLocation.Door, false, verified, source)
        {
            Mesh = AccessoryMeshes.FanFilter(w, h, cut, outside, inside, fan: false),
        };

    private static CatalogItem Gland(string brand, string reference, string description, int thread, double sw, double length, double threadLength,
        bool metal, uint? color, bool verified, string source)
    {
        var size = Math.Round(sw * 1.16 * 2, MidpointRounding.AwayFromZero) / 2;
        return new CatalogItem(brand, reference, "prensaestopas", description, size, size, threadLength + 2, 0, DeviceLocation.Floor, false, verified, source)
        {
            Mesh = AccessoryMeshes.Gland(thread, sw, length, threadLength, metal, color),
        };
    }
}

/// <summary>Canaleta o bandeja de un fabricante, con sus medidas (ancho × alto) y su color.</summary>
/// <param name="SlotGap">Hueco entre dos dedos (mm).</param>
/// <param name="Pitch">Paso de las ranuras (mm).</param>
public sealed record DuctModel(string Brand, string Reference, string Series, DuctStyle Style, double Width, double Depth, uint Color,
    double SlotGap, double Pitch, bool Verified, string Source)
{
    public string FullReference => $"{Brand} {Reference}";
    public string Display => $"{Brand} {Reference} · {StyleName(Style)} {Width:0.#}×{Depth:0.#} mm";

    public static string StyleName(DuctStyle s) => s switch
    {
        DuctStyle.RanuradaFina => "Canaleta de ranura fina",
        DuctStyle.Cerrada => "Canaleta cerrada",
        DuctStyle.BandejaPerforada => "Bandeja perforada",
        DuctStyle.BandejaRejilla => "Bandeja de rejilla",
        _ => "Canaleta ranurada",
    };

    /// <summary>Pone a la canaleta la medida, la forma y el color del modelo (conserva sitio, largo y orientación).</summary>
    public void ApplyTo(Duct k)
    {
        k.Reference = FullReference;
        k.Width = Width;
        k.Depth = Depth;
        k.Style = Style;
        k.Color = Color;
    }
}

/// <summary>Canaletas ranuradas y bandejas de varias marcas.</summary>
public static class DuctCatalog
{
    public const uint Ral7030 = 0xFF939388, Ral7035 = 0xFFCBD0CC, Ral5015 = 0xFF2874B2, White = 0xFFF1F0EA, PanduitGrey = 0xFFBDC1C2, Zinc = 0xFFB7BDC3;

    public static IReadOnlyList<DuctModel> All { get; } = Build();

    private static List<DuctModel> Build()
    {
        var list = new List<DuctModel>();
        // Phoenix Contact CD (PVC), fichas de cada artículo.
        const string px = "phoenixcontact.com, ficha del artículo";
        list.Add(new("Phoenix Contact", "CD 40X60 (3240192)", "CD", DuctStyle.Ranurada, 40, 60, Ral7030, 6, 12.5, true, px));
        list.Add(new("Phoenix Contact", "CD 60X40 (3240190)", "CD", DuctStyle.Ranurada, 60, 40, Ral7030, 6, 12.5, true, px));
        list.Add(new("Phoenix Contact", "CD 40X80 (3240198)", "CD", DuctStyle.Ranurada, 40, 80, Ral7030, 6, 12.5, true, px));
        list.Add(new("Phoenix Contact", "CD 60X80 (3240199)", "CD", DuctStyle.Ranurada, 60, 80, Ral7030, 6, 12.5, true, px));
        list.Add(new("Phoenix Contact", "CD 80X80 (3240200)", "CD", DuctStyle.Ranurada, 80, 80, Ral7030, 6, 12.5, true, px));
        list.Add(new("Phoenix Contact", "CD 40X60 BU (3240310)", "CD", DuctStyle.Ranurada, 40, 60, Ral5015, 6, 12.5, true, px));
        list.Add(new("Phoenix Contact", "CD 40X60 WH (3240625)", "CD", DuctStyle.Ranurada, 40, 60, White, 6, 12.5, true, px));
        list.Add(new("Phoenix Contact", "CD-HF 40X60 (3240349)", "CD-HF sin halógenos", DuctStyle.Ranurada, 40, 60, Ral7035, 6, 12.5, true, px));

        // Legrand Lina 25 (PVC gris RAL 7030): ref. 6 360 xx, hueco de 6 mm entre dedos.
        const string lg = "Ficha Legrand Lina 25 (F01893FR) y catálogo pp. 274-275";
        foreach (var (r, w, h) in new[]
                 {
                     ("00", 25, 25), ("01", 25, 40), ("02", 25, 60), ("05", 40, 25), ("06", 40, 40), ("07", 40, 60), ("08", 40, 80), ("09", 40, 100),
                     ("11", 60, 40), ("12", 60, 60), ("13", 60, 80), ("14", 60, 100), ("16", 80, 60), ("17", 80, 80), ("18", 80, 100), ("22", 100, 100), ("25", 120, 80),
                 })
            list.Add(new("Legrand", $"Lina 25 6 360 {r}", "Lina 25", DuctStyle.Ranurada, w, h, Ral7030, 6, 12.5, true, lg));

        // Panduit Panduct Type G (dedos anchos, ranura de 7,9 mm), en gris claro (LG).
        const string pd = "Catálogo Panduit Panduct Type G (tabla de medidas)";
        foreach (var (name, win, hin) in new[]
                 {
                     ("G.75X2", 0.93, 2.03), ("G1X1", 1.26, 1.12), ("G1X1.5", 1.26, 1.62), ("G1X2", 1.26, 2.12), ("G1X3", 1.26, 3.12), ("G1X4", 1.26, 4.10),
                     ("G1.5X1.5", 1.75, 1.62), ("G1.5X2", 1.75, 2.12), ("G1.5X3", 1.75, 3.12), ("G1.5X4", 1.75, 4.10),
                     ("G2X1", 2.25, 1.12), ("G2X2", 2.25, 2.12), ("G2X3", 2.25, 3.12), ("G2X4", 2.25, 4.10), ("G2.5X3", 2.75, 3.12),
                     ("G3X2", 3.25, 2.12), ("G3X3", 3.25, 3.12), ("G3X4", 3.25, 4.10), ("G4X2", 4.25, 2.12), ("G4X3", 4.25, 3.12), ("G4X4", 4.25, 4.10), ("G4X5", 4.25, 5.10),
                 })
        {
            var pitch = hin > 4.5 ? 33.8 : hin > 2.5 ? 25.4 : 20.3;
            list.Add(new("Panduit", $"{name}LG6", "Panduct Type G", DuctStyle.Ranurada, Math.Round(win * 25.4, 1), Math.Round(hin * 25.4, 1), PanduitGrey,
                hin > 4.5 ? 9.4 : 7.9, pitch, true, pd));
        }
        // Panduit Type F: dedos estrechos para mucho hilo fino (medidas típicas).
        foreach (var (name, w, h) in new[] { ("F1X2", 32.0, 53.8), ("F1.5X3", 44.5, 79.2), ("F2X3", 57.2, 79.2), ("F3X3", 82.6, 79.2) })
            list.Add(new("Panduit", $"{name}LG6", "Panduct Type F", DuctStyle.RanuradaFina, w, h, PanduitGrey, 4.8, 10.2, false,
                "Medidas como el Type G de la misma talla; compruébalas en panduit.com"));
        // Panduit Type C: pared cerrada (sin ranuras).
        foreach (var (name, w, h) in new[] { ("C1X2", 32.0, 53.8), ("C2X3", 57.2, 79.2) })
            list.Add(new("Panduit", $"{name}LG6", "Panduct Type C", DuctStyle.Cerrada, w, h, PanduitGrey, 0, 0, false,
                "Medidas como el Type G de la misma talla; compruébalas en panduit.com"));

        // Legrand Cablofil: bandeja de rejilla; alto y ancho están en el nombre comercial (CF alto/ancho).
        foreach (var (h, w) in new[] { (30, 50), (30, 100), (54, 100), (54, 150), (54, 200), (54, 300), (105, 200), (105, 300) })
            list.Add(new("Legrand", $"Cablofil CF {h}/{w}", "Cablofil", DuctStyle.BandejaRejilla, w, h, Zinc, 0, 50, true,
                "Medidas del nombre comercial Cablofil (CF alto/ancho), varilla electrozincada"));

        // Bandejas perforadas de chapa (genéricas): para mangueras en el techo o el fondo del armario.
        foreach (var (w, h) in new[] { (60.0, 35.0), (100.0, 35.0), (100.0, 60.0), (150.0, 60.0), (200.0, 60.0) })
            list.Add(new("Genérico", $"Bandeja perforada {w:0}×{h:0}", "Bandeja perforada", DuctStyle.BandejaPerforada, w, h, Zinc, 0, 25, false,
                "Medida habitual; sin fabricante"));
        // Canaleta genérica gris (la de siempre).
        foreach (var (w, h) in new[] { (25.0, 40.0), (25.0, 60.0), (40.0, 40.0), (40.0, 60.0), (40.0, 80.0), (60.0, 60.0), (60.0, 80.0), (80.0, 80.0), (100.0, 80.0) })
            list.Add(new("Genérico", $"Canaleta {w:0}×{h:0}", "Ranurada", DuctStyle.Ranurada, w, h, Ral7030, 6, 12.5, false, "Medida habitual; sin fabricante"));
        return list;
    }

    public static IEnumerable<string> Brands => All.Select(m => m.Brand).Distinct();

    public static DuctModel? Find(string? reference) =>
        string.IsNullOrWhiteSpace(reference) ? null : All.FirstOrDefault(m => string.Equals(m.FullReference, reference.Trim(), StringComparison.OrdinalIgnoreCase));
}
