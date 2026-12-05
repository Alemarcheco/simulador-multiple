using System.Text.Json;

namespace Simulador.Tableros.Import;

/// <summary>
/// Páginas oficiales donde los fabricantes dejan descargar los modelos 3D de sus aparatos (STEP, EDZ…). El programa
/// solo las abre en el navegador del usuario: allí se inicia sesión (muchas piden una cuenta gratuita), se buscan y
/// se descargan los modelos respetando las condiciones de cada web; luego <see cref="DownloadWatcher"/> recoge lo
/// descargado y lo pasa a la librería. No se descarga nada de forma automática ni masiva.
/// </summary>
public sealed record ManufacturerPortal(string Name, string Url, string Formats, string Tip, bool NeedsAccount = false, string? SearchUrl = null)
{
    /// <summary>true para portales con piezas de muchas marcas (la marca se pregunta al importar).</summary>
    public bool MultiBrand { get; init; }

    /// <summary>true para las páginas que añadió el usuario.</summary>
    public bool Custom { get; init; }

    /// <summary>Dirección para buscar una referencia: la ficha del fabricante si se conoce su forma, si no una búsqueda en la web.</summary>
    public string UrlFor(string? reference)
    {
        var r = reference?.Trim();
        if (string.IsNullOrEmpty(r)) return Url;
        if (SearchUrl is not null) return SearchUrl.Replace("{ref}", Uri.EscapeDataString(r), StringComparison.Ordinal);
        var host = Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.Host : "";
        var query = MultiBrand || host.Length == 0 ? $"{r} 3D STEP" : $"site:{host} {r} 3D STEP";
        return "https://www.bing.com/search?q=" + Uri.EscapeDataString(query);
    }
}

/// <summary>Lista de portales (de serie + los que añada el usuario) y los ajustes de la descarga.</summary>
public static class ManufacturerPortals
{
    public static readonly IReadOnlyList<ManufacturerPortal> Defaults =
    [
        new("Schneider Electric", "https://www.se.com/mx/es/", "STEP, DWG, DXF, EPLAN",
            "Busca la referencia; en la ficha, «Documentos» › «CAD» y elige STEP (3D).",
            SearchUrl: "https://www.se.com/ww/en/product/{ref}/"),
        new("Siemens", "https://mall.industry.siemens.com/", "STEP, EPLAN (.edz), DXF",
            "En la ficha del producto, «CAx» / CAx Download Manager. Pide una cuenta gratuita de Siemens.", true,
            "https://mall.industry.siemens.com/mall/en/us/Catalog/Product/{ref}"),
        new("ABB", "https://new.abb.com/low-voltage/support/documentation", "STEP, DWG, EPLAN",
            "En la ficha del producto, «Documentos» › «CAD 3D».",
            SearchUrl: "https://new.abb.com/products/{ref}"),
        new("Phoenix Contact", "https://www.phoenixcontact.com/en-gb/product-data-for-your-engineering-process", "STEP, EPLAN (.edz)",
            "En la ficha del producto, «Descargas» › «Datos CAD» o «Datos EPLAN»."),
        new("Weidmüller", "https://eshop.weidmueller.com/en/", "STEP, EPLAN (.edz)",
            "En la ficha del producto, «Downloads» › «Engineering support» › modelo 3D."),
        new("Rittal", "https://www.rittal.com/au-en/Software/CAD-Data", "STEP, EPLAN (.edz)",
            "Busca el armario o accesorio; en la ficha, «Datos CAD» y elige STEP."),
        new("Eaton", "https://www.eaton.com/es/es-es/support/tools/ecad-mcad-eplan-.html", "STEP, EPLAN, DWG",
            "Herramienta ECAD/MCAD: busca la referencia y descarga el 3D en STEP."),
        new("Rockwell (Allen-Bradley)", "https://www.rockwellautomation.com/en-us/products.html", "STEP, DWG, EPLAN",
            "En la ficha del producto, pestaña «Drawings» › modelo 3D.",
            SearchUrl: "https://www.rockwellautomation.com/en-us/products/details.{ref}.html"),
        new("Woodward", "https://support.woodward.com/kb/articles/where-can-i-get-3d-stp-step-files-or-eplan-or-dxf-or-dwg-wiring-drawings-3", "STEP, EPLAN, DXF",
            "Explica dónde están los STEP de cada equipo; algunos piden cuenta de Woodward o pedirlos a soporte.", true),
        new("Hager", "https://hager.com/ie/tools/bim-assets", "STEP, BIM",
            "Elige la familia de producto y descarga el modelo 3D."),
        new("Legrand", "https://legrand.us/resources/cad-drawings", "STEP, DWG",
            "Busca la familia o la referencia y descarga el modelo 3D."),
        new("WAGO", "https://www.wago.com/ae/industries/digitization/digital-engineering/engineering-data", "STEP, EPLAN (.edz)",
            "En la ficha del producto, «Descargas» › «CAD/CAE»."),
        new("EPLAN Data Portal", "https://eplan.com/us-en/products/eplan-data-portal.html", ".edz de cientos de marcas",
            "Paquetes .edz con ficha y 3D de muchos fabricantes. Pide cuenta de EPLAN.", true) { MultiBrand = true },
        new("TraceParts", "https://www.traceparts.com/es", "STEP de muchas marcas",
            "Catálogos oficiales de cientos de fabricantes (Schneider, Phoenix…). Registro gratuito.", true) { MultiBrand = true },
        new("3Dfindit (CADENAS)", "https://www.3dfindit.com/", "STEP de muchas marcas",
            "Buscador de modelos 3D de fabricantes (Eaton, Rittal, Festo…). Registro gratuito.", true) { MultiBrand = true },
    ];

    /// <summary>Ajustes que se guardan entre sesiones.</summary>
    public sealed class Settings
    {
        public string? DownloadFolder { get; set; }
        public bool Watch { get; set; } = true;
        public List<CustomPortal> Custom { get; set; } = [];
    }

    public sealed class CustomPortal
    {
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
    }

    public static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SimuladorMultiple", "fabricantes.json");

    public static Settings Load(string? path = null)
    {
        try
        {
            path ??= SettingsPath;
            if (File.Exists(path)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings();
        }
        catch { /* ajustes dañados: se empieza de cero */ }
        return new Settings();
    }

    public static void Save(Settings s, string? path = null)
    {
        try
        {
            path ??= SettingsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* sin permiso de escritura: no se recuerdan los ajustes, nada más */ }
    }

    /// <summary>Los de serie y los del usuario.</summary>
    public static List<ManufacturerPortal> All(Settings s) =>
        Defaults.Concat(s.Custom.Where(c => IsWebAddress(c.Url))
            .Select(c => new ManufacturerPortal(c.Name.Trim().Length > 0 ? c.Name.Trim() : new Uri(c.Url).Host, c.Url.Trim(), "", "Página añadida por ti.") { Custom = true }))
            .ToList();

    /// <summary>Solo direcciones http/https (no se abre nada más desde el programa).</summary>
    public static bool IsWebAddress(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);

    /// <summary>Si se escribió «www.marca.com» sin «https://», se completa.</summary>
    public static string NormalizeUrl(string url)
    {
        url = url.Trim();
        if (!url.Contains("://", StringComparison.Ordinal)) url = "https://" + url;
        return url;
    }
}
