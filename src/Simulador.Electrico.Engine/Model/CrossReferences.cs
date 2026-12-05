using Simulador.Electrico.Engine.Catalog;

namespace Simulador.Electrico.Engine.Model;

/// <summary>
/// Referencias cruzadas del proyecto: dónde están los contactos de cada bobina, dónde está la bobina de cada
/// contacto y dónde sigue cada flecha de potencial. Una posición se escribe «/hoja.columna» (p. ej. /3.4).
/// </summary>
public static class CrossReferences
{
    /// <summary>Ancho de cada columna del marco de la hoja, en unidades de rejilla.</summary>
    public const int ColumnWidth = 10;

    public static int Column(PlacedElement e) => (int)Math.Floor(e.X / (double)ColumnWidth) + 1;

    /// <summary>Posición del elemento en el proyecto: «/hoja.columna».</summary>
    public static string Location(Schematic s, PlacedElement e) =>
        e.PageId is { } p ? $"/{s.PageNumber(p)}.{Column(e)}" : $"/?.{Column(e)}";

    private static bool SameTag(PlacedElement a, PlacedElement b) =>
        !string.IsNullOrWhiteSpace(a.Tag) && string.Equals(a.Tag.Trim(), b.Tag.Trim(), StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<PlacedElement> InProjectOrder(Schematic s, IEnumerable<PlacedElement> items) =>
        items.OrderBy(e => e.PageId is { } p ? s.PageNumber(p) : int.MaxValue).ThenBy(e => e.X).ThenBy(e => e.Y);

    /// <summary>Contactos que mueve una bobina (misma designación), en el orden del proyecto.</summary>
    public static IReadOnlyList<(PlacedElement Contact, string Kind, string Where)> ContactsOf(Schematic s, ElementCatalog catalog, PlacedElement coil) =>
        InProjectOrder(s, s.Elements.Where(e => e != coil && SameTag(e, coil) && catalog.TryGet(e.Type, out var t) && t.IsFollowerContact))
            .Select(e => (e, KindText(catalog.Get(e.Type)), Location(s, e)))
            .ToList();

    /// <summary>Bobina que mueve un contacto (la primera con su designación), o null si no hay.</summary>
    public static PlacedElement? CoilOf(Schematic s, ElementCatalog catalog, PlacedElement contact) =>
        InProjectOrder(s, s.Elements.Where(e => e != contact && SameTag(e, contact) && catalog.TryGet(e.Type, out var t) && t.IsCoil)).FirstOrDefault();

    /// <summary>Las otras flechas de potencial con el mismo nombre (donde sigue el conductor).</summary>
    public static IReadOnlyList<PlacedElement> LinkTargets(Schematic s, ElementCatalog catalog, PlacedElement link) =>
        InProjectOrder(s, s.Elements.Where(e => e != link && SameTag(e, link) && catalog.TryGet(e.Type, out var t) && t.Behavior == Behavior.PageLink)).ToList();

    private static string KindText(ElementType t) => t.Behavior switch
    {
        Behavior.ContactNO => "NA",
        Behavior.ContactNC => "NC",
        Behavior.TimedContactNO => "NA temp.",
        Behavior.TimedContactNC => "NC temp.",
        Behavior.MainPoles => "Principal",
        _ => t.Name,
    };
}
