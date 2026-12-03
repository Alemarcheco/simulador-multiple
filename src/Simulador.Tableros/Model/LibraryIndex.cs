namespace Simulador.Tableros.Model;

/// <summary>Qué es una entrada de la librería.</summary>
public enum LibraryEntryKind
{
    /// <summary>Aparato genérico con medidas típicas (<see cref="DeviceLibrary"/>).</summary>
    Generic,
    /// <summary>Modelo de fabricante: de serie, de un .edz, de un STEP o una pieza escaneada (<see cref="ManufacturerCatalog"/>).</summary>
    Catalog,
    /// <summary>Caja o armario de fabricante (<see cref="EnclosureCatalog"/>).</summary>
    Enclosure,
    /// <summary>Canaleta o bandeja (<see cref="DuctCatalog"/>).</summary>
    Duct,
}

/// <summary>
/// Una línea del panel de la librería. Solo una de <see cref="Generic"/>, <see cref="Item"/> o <see cref="Enclosure"/>
/// tiene valor, según <see cref="Kind"/>.
/// </summary>
/// <param name="Group">Cabecera bajo la que se muestra: «Aparatos genéricos», «ABB», «Armarios Rittal»…</param>
public sealed record LibraryEntry(LibraryEntryKind Kind, string Group, string Title, string Subtitle)
{
    public DeviceModel? Generic { get; init; }
    public CatalogItem? Item { get; init; }
    public EnclosureModel? Enclosure { get; init; }
    public DuctModel? Duct { get; init; }

    /// <summary>Aparato (genérico o de fabricante): se puede poner en el tablero o cambiar por el seleccionado.</summary>
    public bool IsDevice => Kind is LibraryEntryKind.Generic or LibraryEntryKind.Catalog;

    /// <summary>Largo con el que se dibuja una canaleta en la vista previa y al soltarla (mm).</summary>
    public const double DuctPreviewLength = 300;

    /// <summary>Ancho × alto × fondo en mm.</summary>
    public (double W, double H, double D) Size => Kind switch
    {
        LibraryEntryKind.Generic => (Generic!.Width, Generic.Height, Generic.Depth),
        LibraryEntryKind.Catalog => (Item!.Width, Item.Height, Item.Depth),
        LibraryEntryKind.Duct => (DuctPreviewLength, Duct!.Width, Duct.Depth),
        _ => (Enclosure!.Width, Enclosure.Height, Enclosure.Depth),
    };

    /// <summary>Dónde va normalmente (los armarios, en ninguna: son la caja).</summary>
    public DeviceLocation Location => Kind switch
    {
        LibraryEntryKind.Generic => Generic!.Location,
        LibraryEntryKind.Catalog => Item!.Location,
        LibraryEntryKind.Duct => DeviceLocation.Plate,
        _ => DeviceLocation.Field,
    };
}

/// <summary>Filtros del panel de la librería.</summary>
public static class LibraryFilter
{
    public const string All = "Todo";
    public const string Generic = "Aparatos genéricos";
    public const string Manufacturer = "Aparatos de fabricante";
    public const string Enclosures = "Cajas y armarios";
    /// <summary>Prefijo de los filtros por marca de aparatos («Marca: ABB»).</summary>
    public const string BrandPrefix = "Marca: ";
    /// <summary>Prefijo de los filtros por marca de armarios («Armarios: Rittal»).</summary>
    public const string EnclosureBrandPrefix = "Armarios: ";
}

/// <summary>
/// Pestañas del panel de la librería: cada una con sus marcas. Los accesorios de la envolvente (prensaestopas,
/// ventiladores, filtros y rejillas) tienen la suya, aparte de los aparatos de la placa y la puerta.
/// </summary>
public static class LibraryCategory
{
    public const string Devices = "Aparatos", Ducts = "Canaletas", Glands = "Prensaestopas", Vents = "Ventilación", Enclosures = "Armarios";
    /// <summary>Primera opción del desplegable de marcas.</summary>
    public const string AllBrands = "Todas las marcas";
    /// <summary>Opción del desplegable para los modelos sin marca (medidas típicas).</summary>
    public const string GenericBrand = "Genéricos";

    public static IReadOnlyList<string> All { get; } = [Devices, Ducts, Glands, Vents, Enclosures];

    public static string Icon(string category) => category switch
    {
        Ducts => "▤", Glands => "⬣", Vents => "🌀", Enclosures => "🗄", _ => "▭",
    };

    /// <summary>Pestaña de un tipo de aparato.</summary>
    public static string Of(string kind) => kind switch
    {
        "prensaestopas" => Glands,
        "ventilador" or "filtro_salida" or "rejilla" => Vents,
        _ => Devices,
    };
}

/// <summary>
/// Todo lo que hay en las librerías del tablero en una sola lista: aparatos genéricos, modelos de fabricante (los de
/// serie, los .edz, los STEP y las piezas escaneadas) y cajas y armarios. Usa el mismo buscador que «Cambiar por otro
/// de la librería» (<see cref="DeviceSwap.Search"/>): cada palabra tiene que aparecer, sin distinguir mayúsculas,
/// acentos ni guiones.
/// </summary>
public static class LibraryIndex
{
    /// <summary>Filtros que tienen algo: los generales y luego uno por marca de aparatos y uno por marca de armarios.</summary>
    public static IReadOnlyList<string> Filters() =>
        new[] { LibraryFilter.All, LibraryFilter.Generic, LibraryFilter.Manufacturer, LibraryFilter.Enclosures }
            .Concat(ManufacturerCatalog.Brands.Select(b => LibraryFilter.BrandPrefix + b))
            .Concat(EnclosureCatalog.Brands.Select(b => LibraryFilter.EnclosureBrandPrefix + b))
            .ToList();

    /// <summary>
    /// Busca en todas las librerías. El orden es el del panel: genéricos, aparatos de fabricante por marca y armarios
    /// por marca. Dentro de cada grupo, primero lo que coincide con la referencia.
    /// </summary>
    public static IReadOnlyList<LibraryEntry> Search(string? text, string? filter = null)
    {
        filter ??= LibraryFilter.All;
        var words = Words(text);
        var result = new List<LibraryEntry>();

        if (filter is LibraryFilter.All or LibraryFilter.Generic)
            result.AddRange(DeviceLibrary.Placeable
                .Where(m => words.All(w => DeviceSwap.Normalize($"{m.Name} {m.Kind} genérico {Where(m.Location)}").Contains(w, StringComparison.Ordinal)))
                .Select(m => new LibraryEntry(LibraryEntryKind.Generic, LibraryFilter.Generic, m.Name,
                    $"{Where(m.Location)} · {m.Width:0.#} × {m.Height:0.#} × {m.Depth:0.#} mm · medidas típicas") { Generic = m }));

        string? brand = filter.StartsWith(LibraryFilter.BrandPrefix, StringComparison.Ordinal) ? filter[LibraryFilter.BrandPrefix.Length..] : null;
        if (filter is LibraryFilter.All or LibraryFilter.Manufacturer || brand is not null)
            result.AddRange(DeviceSwap.Search(text)
                .Where(i => brand is null || i.Brand == brand)
                .GroupBy(i => i.Brand)
                .OrderBy(g => BrandOrder(g.Key))
                .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                .SelectMany(g => g)
                .Select(i => new LibraryEntry(LibraryEntryKind.Catalog, i.Brand, i.Reference,
                    $"{i.Description}\n{DeviceLibrary.Get(i.Kind).Name} · {i.Width:0.#} × {i.Height:0.#} × {i.Depth:0.#} mm"
                    + (i.Mesh is not null ? " · modelo 3D" : "") + (i.Verified ? " · medidas de la ficha" : " · medidas típicas")) { Item = i }));

        string? encBrand = filter.StartsWith(LibraryFilter.EnclosureBrandPrefix, StringComparison.Ordinal) ? filter[LibraryFilter.EnclosureBrandPrefix.Length..] : null;
        if (filter is LibraryFilter.All or LibraryFilter.Enclosures || encBrand is not null)
            result.AddRange(EnclosureCatalog.All
                .Where(m => encBrand is null || m.Brand == encBrand)
                .Select(m => (M: m, Hay: DeviceSwap.Normalize($"{m.Brand} {m.Series} {m.Reference} {Enclosure.KindName(m.Kind)} armario caja envolvente {m.Ip} {m.Material}"), Ref: DeviceSwap.Normalize(m.Reference)))
                .Where(x => words.All(w => x.Hay.Contains(w, StringComparison.Ordinal)))
                .OrderBy(x => x.M.Brand, StringComparer.CurrentCultureIgnoreCase)
                .ThenByDescending(x => words.Count(w => x.Ref.Contains(w, StringComparison.Ordinal)))
                .ThenBy(x => x.M.Series, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.M.Height).ThenBy(x => x.M.Width).ThenBy(x => x.M.Depth)
                .Select(x => new LibraryEntry(LibraryEntryKind.Enclosure, $"Armarios {x.M.Brand}", $"{x.M.Series} {x.M.Reference}",
                    $"{Enclosure.KindName(x.M.Kind)} · {x.M.Height:0} × {x.M.Width:0} × {x.M.Depth:0} mm (alto × ancho × fondo){(x.M.Doors > 1 ? " · 2 hojas" : "")} · {x.M.Ip}")
                { Enclosure = x.M }));

        return result;
    }

    /// <summary>Marcas del desplegable de una pestaña: «Todas las marcas», «Genéricos» si hay, y las marcas.</summary>
    public static IReadOnlyList<string> Brands(string category)
    {
        IEnumerable<string> brands = category switch
        {
            LibraryCategory.Ducts => DuctCatalog.Brands.Where(b => b != "Genérico"),
            LibraryCategory.Enclosures => EnclosureCatalog.Brands,
            _ => ManufacturerCatalog.All.Where(i => LibraryCategory.Of(i.Kind) == category).Select(i => i.Brand).Distinct()
                .OrderBy(BrandOrder).ThenBy(b => b, StringComparer.CurrentCultureIgnoreCase),
        };
        var hasGeneric = category switch
        {
            LibraryCategory.Ducts => DuctCatalog.All.Any(m => m.Brand == "Genérico"),
            LibraryCategory.Enclosures => false,
            _ => DeviceLibrary.Placeable.Any(m => LibraryCategory.Of(m.Kind) == category),
        };
        return new[] { LibraryCategory.AllBrands }.Concat(hasGeneric ? [LibraryCategory.GenericBrand] : []).Concat(brands).ToList();
    }

    /// <summary>
    /// Lo que se ve en una pestaña del panel: los genéricos primero y luego por marca; dentro, primero lo que coincide
    /// con la referencia. <paramref name="brand"/> es una opción de <see cref="Brands"/> (null = todas).
    /// </summary>
    public static IReadOnlyList<LibraryEntry> Browse(string? text, string category, string? brand = null)
    {
        if (brand == LibraryCategory.AllBrands) brand = null;
        var generic = brand is null or LibraryCategory.GenericBrand;
        if (category == LibraryCategory.Enclosures)
            return Search(text, brand is null ? LibraryFilter.Enclosures : LibraryFilter.EnclosureBrandPrefix + brand);
        if (category == LibraryCategory.Ducts) return Ducts(text, brand);

        var result = new List<LibraryEntry>();
        if (generic)
            result.AddRange(Search(text, LibraryFilter.Generic).Where(e => LibraryCategory.Of(e.Generic!.Kind) == category)
                .Select(e => category == LibraryCategory.Devices ? e : e with { Group = LibraryCategory.GenericBrand }));
        if (brand != LibraryCategory.GenericBrand)
            result.AddRange(Search(text, brand is null ? LibraryFilter.Manufacturer : LibraryFilter.BrandPrefix + brand)
                .Where(e => LibraryCategory.Of(e.Item!.Kind) == category));
        return result;
    }

    /// <summary>Canaletas y bandejas: las de marca por marca y serie, y las genéricas al final.</summary>
    private static IReadOnlyList<LibraryEntry> Ducts(string? text, string? brand)
    {
        var words = Words(text);
        var want = brand == LibraryCategory.GenericBrand ? "Genérico" : brand;
        return DuctCatalog.All
            .Where(m => want is null || m.Brand == want)
            .Select(m => (M: m, Hay: DeviceSwap.Normalize($"{m.Brand} {m.Reference} {m.Series} {DuctModel.StyleName(m.Style)} canaleta bandeja {m.Width:0}x{m.Depth:0}"),
                Ref: DeviceSwap.Normalize(m.Reference)))
            .Where(x => words.All(w => x.Hay.Contains(w, StringComparison.Ordinal)))
            .OrderBy(x => x.M.Brand == "Genérico" ? 1 : 0)
            .ThenBy(x => x.M.Brand, StringComparer.CurrentCultureIgnoreCase)
            .ThenByDescending(x => words.Count(w => x.Ref.Contains(w, StringComparison.Ordinal)))
            .ThenBy(x => x.M.Series, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.M.Width).ThenBy(x => x.M.Depth)
            .Select(x => new LibraryEntry(LibraryEntryKind.Duct, x.M.Brand == "Genérico" ? LibraryCategory.GenericBrand : $"{x.M.Brand} {x.M.Series}",
                x.M.Reference, $"{DuctModel.StyleName(x.M.Style)} · {x.M.Width:0.#} × {x.M.Depth:0.#} mm (ancho × alto)"
                               + (x.M.Verified ? " · medidas de la ficha" : " · medidas típicas")) { Duct = x.M })
            .ToList();
    }

    /// <summary>
    /// Pone una canaleta de la librería en la placa. Con <paramref name="at"/> (mm) empieza ahí, a lo largo hasta el
    /// borde de la placa; sin él, horizontal por el medio de la placa. <paramref name="vertical"/> la pone de pie.
    /// </summary>
    public static Duct AddDuct(PanelDocument doc, DuctModel model, bool rear, bool vertical = false, (double X, double Y)? at = null)
    {
        var e = doc.Enclosure;
        var k = new Duct { Rear = rear, Vertical = vertical };
        model.ApplyTo(k);
        if (vertical)
        {
            k.X = Math.Round(Math.Clamp(at?.X ?? e.PlateWidth / 2 - k.Width / 2, 0, Math.Max(0, e.PlateWidth - k.Width)), 1);
            k.Y = Math.Round(Math.Clamp(at?.Y ?? 40, 0, e.PlateHeight - 50), 1);
            k.Length = Math.Round(at is null ? e.PlateHeight - 80 : e.PlateHeight - 40 - k.Y, 1);
        }
        else
        {
            k.X = Math.Round(Math.Clamp(at?.X ?? 40, 0, e.PlateWidth - 50), 1);
            k.Y = Math.Round(Math.Clamp(at?.Y ?? e.PlateHeight / 2 - k.Width / 2, 0, Math.Max(0, e.PlateHeight - k.Width)), 1);
            k.Length = Math.Round(at is null ? e.PlateWidth - 80 : e.PlateWidth - 40 - k.X, 1);
        }
        k.Length = Math.Max(50, k.Length);
        doc.Ducts.Add(k);
        return k;
    }

    private static string[] Words(string? text) =>
        (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(DeviceSwap.Normalize).Where(w => w.Length > 0).ToArray();

    private static string Where(DeviceLocation l) => l == DeviceLocation.Plate ? "Placa" : l.Name();

    // Las marcas de serie primero, en el orden de siempre; las importadas detrás.
    private static int BrandOrder(string brand)
    {
        var i = ManufacturerCatalog.Brands.ToList().IndexOf(brand);
        return i < 0 ? int.MaxValue : i;
    }

    /// <summary>
    /// Pone en el tablero un aparato de la librería. Con <paramref name="at"/> (mm, esquina superior izquierda) va ahí;
    /// sin él, al primer hueco libre. <paramref name="location"/> manda sobre la ubicación habitual del modelo (se ha
    /// soltado en la placa o en la puerta). La designación es la siguiente libre del tipo («KM3»).
    /// </summary>
    public static PanelDevice AddDevice(PanelDocument doc, LibraryEntry entry, bool rear, DeviceLocation? location = null, (double X, double Y)? at = null)
    {
        if (!entry.IsDevice) throw new ArgumentException("Un armario no es un aparato.", nameof(entry));
        var kind = entry.Generic?.Kind ?? entry.Item!.Kind;
        var model = DeviceLibrary.Get(kind);
        var n = 1;
        while (doc.FindTag($"{model.TagPrefix}{n}") is not null) n++;
        var d = DeviceLibrary.Create(kind, $"{model.TagPrefix}{n}");
        if (entry.Item is { } it) ManufacturerCatalog.Apply(d, it);
        d.Rear = rear;
        if (location is { } loc and not DeviceLocation.Field) d.Location = loc;
        doc.Devices.Add(d);
        if (at is { } p)
        {
            d.X = Math.Round(p.X, 1);
            d.Y = Math.Round(p.Y, 1);
        }
        else AutoLayout.PlaceInFreeSpot(doc, d);
        return d;
    }
}
