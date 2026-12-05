using Simulador.Core.Editing;
using System.Text.Json;
using System.Text.Json.Serialization;
using Simulador.Electrico.Engine.Model;

namespace Simulador.Tableros.Model;

/// <summary>
/// Tablero (cuadro o panel de automatización) completo. Se guarda como JSON con extensión <c>.tablero</c>.
/// Todas las medidas en milímetros. La placa de montaje tiene su origen en la esquina superior izquierda,
/// con X hacia la derecha e Y hacia abajo, igual que se ve de frente.
/// </summary>
public sealed class PanelDocument
{
    public string Name { get; set; } = "Tablero sin título";
    public string Description { get; set; } = "";
    public Enclosure Enclosure { get; set; } = new();
    public List<DinRail> Rails { get; set; } = [];
    public List<Duct> Ducts { get; set; } = [];
    public List<PanelDevice> Devices { get; set; } = [];
    /// <summary>Conductores dentro del tablero (de borne a borne). Se generan desde el esquema.</summary>
    public List<PanelWire> Wires { get; set; } = [];
    /// <summary>Cables que salen del tablero hacia el campo (motores, captadores, acometida).</summary>
    public List<FieldCable> Cables { get; set; } = [];
    /// <summary>Cómo se hacen las regletas al leer el esquema (bornes por cable, puentes, reserva).</summary>
    public StripSettings Strips { get; set; } = new();
    /// <summary>Puentes entre bornes de regleta. Se rehacen con el cableado.</summary>
    public List<StripBridge> Bridges { get; set; } = [];
    /// <summary>Copia del esquema eléctrico del que sale el tablero (para actualizarlo y regenerar el cableado).</summary>
    public Schematic? Schematic { get; set; }
    /// <summary>Informe de la importación desde un plano PDF (lo encontrado y lo supuesto). Vacío si no viene de un PDF.</summary>
    public List<string> ImportNotes { get; set; } = [];
    /// <summary>Plano eléctrico importado (aparatos, bornes e hilos) con el que se enlazan los aparatos. null = sin plano.</summary>
    public PlanReference? Plan { get; set; }
    /// <summary>
    /// Reserva de cable en cada conexión (mm): el lazo que se deja junto al borne (el hilo pasa un poco más allá y
    /// vuelve) para poder rehacer la punta o cambiar el aparato sin tender un hilo nuevo. 0 = sin reserva.
    /// </summary>
    public double WireReserve { get; set; } = DefaultWireReserve;
    public const double DefaultWireReserve = 80;
    /// <summary>Cómo se escriben y se piden los calibres: mm² (IEC) o AWG/kcmil.</summary>
    public GaugeUnit GaugeUnit { get; set; } = GaugeUnit.Mm2;
    /// <summary>Qué se pone en las puntas que van a bornes: punteras, horquillas u ojales.</summary>
    public TerminalStyle TerminalStyle { get; set; } = TerminalStyle.Puntera;
    /// <summary>Calibre (mm²) que el usuario fija para cada tipo de hilo. Sin entrada = el calculado desde el esquema.</summary>
    public Dictionary<WireKind, double> SectionByKind { get; set; } = [];
    /// <summary>Calibre (mm²) que el usuario fija para un potencial (número de hilo). Manda sobre el del tipo.</summary>
    public Dictionary<string, double> SectionByWire { get; set; } = [];

    public PanelDevice? FindDevice(Guid id) => Devices.FirstOrDefault(d => d.Id == id);
    public PanelDevice? FindTag(string tag) => Devices.FirstOrDefault(d => string.Equals(d.Tag, tag, StringComparison.OrdinalIgnoreCase));
    public DinRail? FindRail(Guid id) => Rails.FirstOrDefault(r => r.Id == id);

    public IEnumerable<PanelDevice> OnPlate => Devices.Where(d => d.Location == DeviceLocation.Plate);
    public IEnumerable<PanelDevice> OnDoor => Devices.Where(d => d.Location == DeviceLocation.Door);

    // Armario de doble frente: cada cosa está en la cara delantera (Rear = false) o en la trasera.
    public IEnumerable<PanelDevice> PlateOf(bool rear) => OnPlate.Where(d => d.Rear == rear);
    public IEnumerable<PanelDevice> DoorOf(bool rear) => OnDoor.Where(d => d.Rear == rear);
    public IEnumerable<DinRail> RailsOf(bool rear) => Rails.Where(r => r.Rear == rear);
    public IEnumerable<Duct> DuctsOf(bool rear) => Ducts.Where(k => k.Rear == rear);
    public IEnumerable<PanelDevice> InField => Devices.Where(d => d.Location == DeviceLocation.Field);
    /// <summary>Lo montado en el techo, el suelo o un lateral de la envolvente (prensaestopas, ventiladores, rejillas).</summary>
    public IEnumerable<PanelDevice> OnWalls => Devices.Where(d => d.Location.IsWall());
    public IEnumerable<PanelDevice> OnWall(DeviceLocation face) => Devices.Where(d => d.Location == face);

    /// <summary>
    /// Caudal de ventilación forzada (m³/h): la suma de los ventiladores colocados (techo, laterales o puerta) o,
    /// si no hay ninguno, el valor que se escribe a mano en la envolvente.
    /// </summary>
    [JsonIgnore]
    public double FanFlow
    {
        get
        {
            var placed = Devices.Where(d => d.Location != DeviceLocation.Field && d.AirFlow > 0).Sum(d => d.AirFlow);
            return placed > 0 ? placed : Enclosure.FanFlow;
        }
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static PanelDocument FromJson(string json) =>
        JsonSerializer.Deserialize<PanelDocument>(json, Json) ?? throw new InvalidDataException("Archivo de tablero vacío.");

    public PanelDocument Clone() => FromJson(ToJson());
}

public enum EnclosureKind { MuralMetalico, ArmarioDePie, CajaPoliester }

/// <summary>Envolvente (caja o armario) y condiciones para el cálculo térmico.</summary>
public sealed class Enclosure
{
    public EnclosureKind Kind { get; set; } = EnclosureKind.MuralMetalico;
    public double Width { get; set; } = 600;
    public double Height { get; set; } = 800;
    public double Depth { get; set; } = 250;
    /// <summary>Distancia de la placa de montaje a cada borde de la envolvente.</summary>
    public double PlateMargin { get; set; } = 25;
    /// <summary>Grado de protección (texto libre: IP54, IP65…).</summary>
    public string Ip { get; set; } = "IP55";
    /// <summary>Temperatura del aire alrededor del tablero (°C).</summary>
    public double AmbientC { get; set; } = 30;
    /// <summary>Temperatura máxima admisible dentro (°C).</summary>
    public double MaxInsideC { get; set; } = 40;
    /// <summary>Caudal del ventilador con filtro (m³/h). 0 = sin ventilación forzada.</summary>
    public double FanFlow { get; set; }
    /// <summary>Lados libres: un armario mural tiene la espalda contra la pared.</summary>
    public bool AgainstWall { get; set; } = true;
    /// <summary>
    /// Doble frente: dos placas espalda con espalda (delantera y trasera), cada una con su puerta. El fondo se reparte
    /// entre las dos caras.
    /// </summary>
    public bool DoubleFront { get; set; }

    /// <summary>Envolvente de catálogo: marca, serie y referencia (null = genérica o a medida).</summary>
    public string? Brand { get; set; }
    public string? Series { get; set; }
    public string? Reference { get; set; }
    /// <summary>Medida de la placa de montaje del catálogo (mm). null = la envolvente menos <see cref="PlateMargin"/> por lado.</summary>
    public double? PlateW { get; set; }
    public double? PlateH { get; set; }
    /// <summary>Hojas de la puerta: 1 o 2 (armarios anchos, con bisagras a los dos lados).</summary>
    public int Doors { get; set; } = 1;
    /// <summary>Color de la chapa (ARGB). null = gris claro de serie.</summary>
    public uint? Color { get; set; }
    /// <summary>Zócalo de 100 mm debajo (armarios de pie).</summary>
    public bool Plinth { get; set; }

    [JsonIgnore] public double PlateWidth => Math.Max(50, Math.Min(Width - 10, PlateW ?? Width - 2 * PlateMargin));
    [JsonIgnore] public double PlateHeight => Math.Max(50, Math.Min(Height - 10, PlateH ?? Height - 2 * PlateMargin));
    /// <summary>Distancia del borde izquierdo de la envolvente a la placa (la placa va centrada).</summary>
    [JsonIgnore] public double PlateLeft => (Width - PlateWidth) / 2;
    /// <summary>Distancia del techo de la envolvente a la placa.</summary>
    [JsonIgnore] public double PlateTop => (Height - PlateHeight) / 2;
    /// <summary>Ancho de la hoja donde van los mandos: la izquierda si hay dos.</summary>
    [JsonIgnore] public double LeafWidth => Doors > 1 ? Width / 2 : Width;
    [JsonIgnore] public EnclosureModel? CatalogModel => EnclosureCatalog.Find(Brand, Reference);

    /// <summary>Se ha cambiado la medida a mano: deja de ser el modelo de catálogo.</summary>
    public void ClearCatalog()
    {
        Brand = Series = Reference = null;
        PlateW = PlateH = null;
        Color = null;
        Doors = 1;
        Plinth = false;
    }
    /// <summary>Hueco libre delante de la placa (fondo útil para los aparatos).</summary>
    [JsonIgnore] public double UsableDepth => DoubleFront ? Math.Max(20, Depth / 2 - 35) : Math.Max(20, Depth - 35);

    public static string KindName(EnclosureKind k) => k switch
    {
        EnclosureKind.ArmarioDePie => "Armario de pie metálico",
        EnclosureKind.CajaPoliester => "Caja de poliéster",
        _ => "Armario mural metálico",
    };
}

/// <summary>Carril DIN de 35 mm, horizontal. (X, Y) = esquina superior izquierda sobre la placa.</summary>
public sealed class DinRail : ILockable
{
    public const double RailHeight = 35;

    public Guid Id { get; set; } = Guid.NewGuid();
    public double X { get; set; }
    public double Y { get; set; }
    public double Length { get; set; } = 500;
    /// <summary>En la placa trasera (armario de doble frente).</summary>
    public bool Rear { get; set; }

    /// <summary>Bloqueado con clic derecho: no se mueve (ni lo mueve «Distribuir»).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LockPosition { get; set; }
    /// <summary>Bloqueado con clic derecho: no cambia de tamaño.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LockSize { get; set; }

    [JsonIgnore] public double CenterY => Y + RailHeight / 2;
}

/// <summary>Forma de la canaleta: ranurada (la de siempre), de dedos estrechos, cerrada o bandeja metálica.</summary>
public enum DuctStyle { Ranurada, RanuradaFina, Cerrada, BandejaPerforada, BandejaRejilla }

/// <summary>Corte de la punta de una canaleta (o de su tapa) en una esquina.</summary>
public enum DuctCut { Recto, Diagonal }

/// <summary>Canaleta ranurada. (X, Y) = esquina superior izquierda; Length a lo largo, Width de ancho en la placa.</summary>
public sealed class Duct : ILockable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public double X { get; set; }
    public double Y { get; set; }
    public double Length { get; set; } = 500;
    public bool Vertical { get; set; }
    public double Width { get; set; } = 40;
    public double Depth { get; set; } = 60;
    /// <summary>En la placa trasera (armario de doble frente).</summary>
    public bool Rear { get; set; }
    /// <summary>Modelo de fabricante (marca y referencia, ver <see cref="DuctCatalog"/>). null = genérica gris.</summary>
    public string? Reference { get; set; }
    public DuctStyle Style { get; set; }
    /// <summary>Color (ARGB). null = gris RAL 7030 de serie.</summary>
    public uint? Color { get; set; }
    /// <summary>
    /// Corte de cada punta (inicio = X/Y, fin = X/Y + largo) cuando se une en esquina con otra canaleta: recto o en
    /// diagonal (inglete a 45°). El de la canaleta y el de la tapa se eligen por separado (ver <see cref="DuctJoints"/>).
    /// </summary>
    public DuctCut StartCut { get; set; }
    public DuctCut EndCut { get; set; }
    public DuctCut CoverStartCut { get; set; }
    public DuctCut CoverEndCut { get; set; }

    /// <summary>Bloqueado con clic derecho: no se mueve (ni lo mueve «Distribuir»).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LockPosition { get; set; }
    /// <summary>Bloqueado con clic derecho: no cambia de tamaño.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LockSize { get; set; }

    [JsonIgnore] public DuctModel? Model => DuctCatalog.Find(Reference);
    [JsonIgnore] public double W => Vertical ? Width : Length;
    [JsonIgnore] public double H => Vertical ? Length : Width;
    [JsonIgnore] public double CenterX => X + W / 2;
    [JsonIgnore] public double CenterY => Y + H / 2;

    public string SizeText => $"{Width:0}×{Depth:0} mm";
}

/// <summary>
/// Dónde va un aparato. Los cuatro últimos son caras de la envolvente (por fuera): ahí se colocan prensaestopas,
/// ventiladores y rejillas. En una cara, (X, Y) se mide desde la esquina superior izquierda de la cara tal como se ve
/// en el desarrollo de la caja (vista «Techo, suelo y laterales»): el techo con la espalda arriba, el suelo con el
/// frente arriba, y los laterales con el frente junto a la placa.
/// </summary>
public enum DeviceLocation { Plate, Door, Field, Roof, Floor, LeftSide, RightSide }

public static class DeviceLocationExtensions
{
    public static bool IsWall(this DeviceLocation l) => l is DeviceLocation.Roof or DeviceLocation.Floor or DeviceLocation.LeftSide or DeviceLocation.RightSide;

    public static string Name(this DeviceLocation l) => l switch
    {
        DeviceLocation.Door => "Puerta",
        DeviceLocation.Field => "Fuera del tablero (campo)",
        DeviceLocation.Roof => "Techo",
        DeviceLocation.Floor => "Suelo (base)",
        DeviceLocation.LeftSide => "Lateral izquierdo",
        DeviceLocation.RightSide => "Lateral derecho",
        _ => "Placa de montaje",
    };

    /// <summary>Ancho y alto (mm) de la cara en el desarrollo: techo y suelo ancho × fondo; laterales fondo × alto.</summary>
    public static (double W, double H) FaceSize(this DeviceLocation l, Enclosure e) => l switch
    {
        DeviceLocation.Roof or DeviceLocation.Floor => (e.Width, e.Depth),
        DeviceLocation.LeftSide or DeviceLocation.RightSide => (e.Depth, e.Height),
        _ => (e.Width, e.Height),
    };
}

public enum TerminalSide { Top, Bottom }

/// <summary>Borne de un aparato tal como se ve en el tablero.</summary>
public sealed class DeviceTerminal
{
    public string Label { get; set; } = "";
    public TerminalSide Side { get; set; }
    /// <summary>Posición a lo ancho del aparato (0 = izquierda, 1 = derecha).</summary>
    public double Slot { get; set; } = 0.5;
}

/// <summary>
/// Aparato del tablero. Reúne todos los elementos del esquema con la misma designación (bobina y contactos de KM1
/// son un solo contactor). En la placa (X, Y) es la esquina superior izquierda; en la puerta, también, medida desde
/// la esquina superior izquierda de la puerta.
/// </summary>
public sealed class PanelDevice : ILockable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Tag { get; set; } = "";
    /// <summary>Clave del modelo genérico (<see cref="DeviceLibrary"/>): "contactor", "magnetotermico"…</summary>
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Referencia comercial que quiera poner el usuario (fabricante y código).</summary>
    public string Reference { get; set; } = "";
    public DeviceLocation Location { get; set; } = DeviceLocation.Plate;
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 18;
    public double Height { get; set; } = 85;
    public double Depth { get; set; } = 70;
    /// <summary>Potencia disipada en servicio (W), para el cálculo térmico.</summary>
    public double HeatW { get; set; }
    /// <summary>Se monta en carril DIN.</summary>
    public bool OnRail { get; set; } = true;
    public List<DeviceTerminal> Terminals { get; set; } = [];
    /// <summary>Accesorios que van con el aparato (bloque de contactos auxiliares…), para la lista de materiales.</summary>
    public List<string> Accessories { get; set; } = [];
    /// <summary>Corriente asignada (A), cuando se conoce (para la sección de los conductores).</summary>
    public double RatedA { get; set; }
    /// <summary>En la cara trasera (placa o puerta trasera) de un armario de doble frente.</summary>
    public bool Rear { get; set; }
    /// <summary>Caudal de aire (m³/h) de un ventilador con filtro; 0 en lo demás.</summary>
    public double AirFlow { get; set; }
    /// <summary>Designación del aparato del plano con el que está enlazado (ver <see cref="PlanLinker"/>). null = sin enlazar.</summary>
    public string? PlanTag { get; set; }
    /// <summary>Bloqueado con clic derecho: no se mueve (ni lo mueve «Distribuir»).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LockPosition { get; set; }
    /// <summary>Bloqueado con clic derecho: no cambia de tamaño.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LockSize { get; set; }

    /// <summary>
    /// Giro del modelo 3D en grados alrededor de X (a lo ancho), Y (hacia fuera de la placa) y Z (vertical), en ese
    /// orden. Sirve para los modelos de fabricante que vienen con otra cara contra la placa. Ancho, alto y fondo son
    /// los del modelo ya girado.
    /// </summary>
    public double RotX { get; set; }
    public double RotY { get; set; }
    public double RotZ { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsRotated => RotX % 360 != 0 || RotY % 360 != 0 || RotZ % 360 != 0;

    public DeviceTerminal? Terminal(string label) =>
        Terminals.FirstOrDefault(t => t.Label == label) ?? Terminals.FirstOrDefault(t => string.Equals(t.Label, label, StringComparison.OrdinalIgnoreCase));

    /// <summary>Punto del borne en coordenadas de la placa (o de la puerta).</summary>
    public (double X, double Y) TerminalPoint(DeviceTerminal t) =>
        (X + Width * Math.Clamp(t.Slot, 0, 1), t.Side == TerminalSide.Top ? Y : Y + Height);

    public bool Overlaps(PanelDevice o) =>
        Rear == o.Rear && X < o.X + o.Width - 0.01 && o.X < X + Width - 0.01 && Y < o.Y + o.Height - 0.01 && o.Y < Y + Height - 0.01;
}

public enum WireKind { Potencia, Neutro, Mando, MandoDc, Tierra }

/// <summary>Regletas automáticas.</summary>
public sealed class StripSettings
{
    /// <summary>
    /// Un borne por cable de campo y puentes entre los bornes vecinos del mismo hilo (en vez de varios cables en un
    /// borne). Los tableros nuevos lo traen puesto; los guardados antes, no, hasta que se elige en Editar › Regletas.
    /// </summary>
    public bool Bridges { get; set; }
    /// <summary>Bornes de reserva al final de la regleta X1.</summary>
    public int Spares { get; set; }
}

/// <summary>Puente enchufable entre dos bornes vecinos de una regleta.</summary>
public sealed record StripBridge(string Strip, string A, string B);

/// <summary>Un extremo de conductor: aparato (por designación) y su borne.</summary>
public sealed record WireEnd(string Tag, string Terminal)
{
    public override string ToString() => $"{Tag}:{Terminal}";
}

/// <summary>Conductor interior del tablero, de un borne a otro.</summary>
public sealed class PanelWire
{
    /// <summary>Número de hilo (el de su potencial: 1, 2, 3… o L1, N…).</summary>
    public string Number { get; set; } = "";
    public WireEnd From { get; set; } = new("", "");
    public WireEnd To { get; set; } = new("", "");
    public WireKind Kind { get; set; }
    public double Section { get; set; } = 1;
    /// <summary>Sección calculada desde el esquema (mm²), antes de aplicar el calibre que pide el usuario. 0 = aún sin calcular.</summary>
    public double AutoSection { get; set; }
    public string Color { get; set; } = "Rojo";
    /// <summary>Longitud por las canaletas más la reserva de las puntas (mm). Lo rellena <see cref="DuctRouter"/>.</summary>
    public double Length { get; set; }
    /// <summary>Parte de <see cref="Length"/> que es reserva de cable (los lazos de las dos puntas, mm).</summary>
    public double Reserve { get; set; }
}

/// <summary>Cable de campo: sale de una regleta del tablero hacia un receptor o captador de fuera.</summary>
public sealed class FieldCable
{
    public string Tag { get; set; } = "";
    public string Target { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Conductores activos (sin el de protección).</summary>
    public int Cores { get; set; }
    public bool WithPe { get; set; }
    public double Section { get; set; } = 1.5;
    /// <summary>Bornes de la regleta a los que llega (X1:1, X1:2…).</summary>
    public List<string> Terminals { get; set; } = [];

    public string Designation => $"{Cores + (WithPe ? 1 : 0)}{(WithPe ? "G" : "x")}{Num(Section)}";

    public static string Num(double v) => v.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));
}
