using System.Text.Json;
using System.Text.Json.Serialization;
using Simulador.Core.Editing;

namespace Simulador.Electrico.Engine.Model;

/// <summary>
/// Esquema eléctrico (mando y potencia en la misma hoja). Se guarda como JSON con extensión <c>.selx</c>.
/// Las coordenadas están en unidades de rejilla; los símbolos se dibujan a partir del tipo de elemento.
/// </summary>
public sealed class Schematic
{
    public string Name { get; set; } = "Esquema sin título";
    public string Description { get; set; } = "";
    public List<PlacedElement> Elements { get; set; } = [];
    public List<Wire> Wires { get; set; } = [];

    /// <summary>
    /// Páginas del proyecto, en orden (portada, alimentación, potencia, mando…). Los esquemas antiguos no tienen:
    /// al abrirlos se crea una página de esquema con todo lo que había (ver <see cref="EnsurePages"/>).
    /// </summary>
    public List<SchematicPage> Pages { get; set; } = [];

    /// <summary>Datos del proyecto que salen en la portada y en el cajetín de cada hoja.</summary>
    public ProjectInfo Project { get; set; } = new();

    public PlacedElement? Find(Guid id) => Elements.FirstOrDefault(e => e.Id == id);

    /// <summary>Deja al menos una página de esquema y coloca en ella los elementos que no tienen página válida.</summary>
    public Schematic EnsurePages()
    {
        if (!Pages.Any(p => p.Kind == PageKind.Schematic))
            Pages.Add(new SchematicPage { Name = "Esquema", Description = string.IsNullOrWhiteSpace(Description) ? Name : Description });
        var first = Pages.First(p => p.Kind == PageKind.Schematic).Id;
        var valid = Pages.Where(p => p.Kind == PageKind.Schematic).Select(p => p.Id).ToHashSet();
        foreach (var e in Elements)
            if (e.PageId is not { } id || !valid.Contains(id)) e.PageId = first;
        return this;
    }

    /// <summary>Número de hoja (1, 2, 3…) de la página, contando todas, portada incluida.</summary>
    public int PageNumber(Guid pageId) => Pages.FindIndex(p => p.Id == pageId) + 1;

    public SchematicPage? Page(Guid pageId) => Pages.FirstOrDefault(p => p.Id == pageId);

    /// <summary>Añade una portada al principio si no la hay.</summary>
    public SchematicPage EnsureCover()
    {
        var cover = Pages.FirstOrDefault(p => p.Kind == PageKind.Cover);
        if (cover is not null) return cover;
        cover = new SchematicPage { Kind = PageKind.Cover, Name = "Portada", Description = "Portada" };
        Pages.Insert(0, cover);
        return cover;
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Schematic FromJson(string json) =>
        (JsonSerializer.Deserialize<Schematic>(json, Json) ?? throw new InvalidDataException("Archivo de esquema vacío.")).EnsurePages();

    public Schematic Clone() => FromJson(ToJson());
}

/// <summary>Un símbolo colocado en el esquema.</summary>
public sealed class PlacedElement : ILockable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Tipo del catálogo, p. ej. "bobina_contactor".</summary>
    public string Type { get; set; } = "";
    /// <summary>
    /// Designación IEC 81346 (KM1, KA2, S1, F1…). Todos los elementos con la misma designación forman un mismo
    /// aparato: la bobina KM1 mueve todos los contactos marcados KM1.
    /// </summary>
    public string Tag { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Giro en pasos de 90° (0..3), en sentido horario.</summary>
    public int Rotation { get; set; }
    /// <summary>Parámetros numéricos (tensión, potencia, retardo…). Los que falten toman el valor por defecto.</summary>
    public Dictionary<string, double> Params { get; set; } = [];
    /// <summary>Textos libres: numeración de bornes, rótulo, referencia de fabricante.</summary>
    public Dictionary<string, string> Texts { get; set; } = [];
    /// <summary>Página donde está dibujado (ver <see cref="Schematic.Pages"/>).</summary>
    public Guid? PageId { get; set; }
    /// <summary>Bloqueado con clic derecho: no se mueve ni gira.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LockPosition { get; set; }
    /// <summary>Los símbolos tienen tamaño fijo; se guarda por si acaso (ver <see cref="ILockable"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LockSize { get; set; }

    public double Param(Catalog.ElementType type, string key) =>
        Params.TryGetValue(key, out var v) ? v : type.Default(key);

    public string Text(string key, string fallback = "") =>
        Texts.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : fallback;
}

/// <summary>Conductor entre dos bornes. El trazado se calcula al dibujar.</summary>
public sealed class Wire
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TerminalRef A { get; set; } = new();
    public TerminalRef B { get; set; } = new();
    /// <summary>Número de hilo (lo pone Editar › Numerar hilos). Todos los conductores de un potencial llevan el mismo.</summary>
    public string? Number { get; set; }
}

public sealed class TerminalRef
{
    public Guid Element { get; set; }
    public string Terminal { get; set; } = "";

    public TerminalRef() { }
    public TerminalRef(Guid element, string terminal) { Element = element; Terminal = terminal; }

    public string Key => $"{Element:N}:{Terminal}";
}

public enum PageKind
{
    /// <summary>Hoja de esquema donde se dibujan símbolos y conductores.</summary>
    Schematic,
    /// <summary>Portada con los datos del proyecto.</summary>
    Cover,
}

/// <summary>Una hoja del proyecto eléctrico.</summary>
public sealed class SchematicPage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public PageKind Kind { get; set; } = PageKind.Schematic;
    /// <summary>Nombre corto que se ve en el árbol de páginas (p. ej. "Potencia motor").</summary>
    public string Name { get; set; } = "Esquema";
    /// <summary>Descripción que sale en el cajetín de la hoja.</summary>
    public string Description { get; set; } = "";
    /// <summary>Dibujo de fondo traído de un DXF (null = ninguno). Se ve y se imprime, pero no es circuito.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PageDrawing? Drawing { get; set; }
}

/// <summary>Datos del proyecto que se copian en la portada y en el cajetín de todas las hojas.</summary>
public sealed class ProjectInfo
{
    public string Client { get; set; } = "";
    public string Site { get; set; } = "";
    public string Number { get; set; } = "";
    public string Author { get; set; } = "";
    public string Revision { get; set; } = "0";
    public string Date { get; set; } = "";
    public string Company { get; set; } = "";
    public string Notes { get; set; } = "";
}
