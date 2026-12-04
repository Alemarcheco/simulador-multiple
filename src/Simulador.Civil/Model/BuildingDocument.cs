using System.Text.Json;
using System.Text.Json.Serialization;
using Simulador.Civil.Model.Electrical;
using Simulador.Core.Building;

namespace Simulador.Civil.Model;

/// <summary>Nombre y uso que el usuario da a una habitación; se asocia al recinto que contiene el punto ancla.</summary>
public sealed record SpaceTag(string LevelId, Point2 Anchor, string Name, string Use);

/// <summary>Tipo de edificación (sirve para plantillas y, más adelante, para las reglas del asistente).</summary>
public enum BuildingType { Vivienda, Hotel, Industria, Comercio, Otro }

/// <summary>
/// Documento editable del módulo Edificación. Implementa <see cref="IBuildingModel"/> para que los demás módulos
/// coloquen sus elementos encima. Todas las modificaciones pasan por <see cref="Edit"/> para tener deshacer.
/// </summary>
public sealed class BuildingDocument : IBuildingModel
{
    private readonly List<Level> _levels = [];
    private readonly List<Wall> _walls = [];
    private readonly List<Opening> _openings = [];
    private readonly List<Slab> _slabs = [];
    private readonly List<Stair> _stairs = [];
    private readonly List<SpaceTag> _tags = [];
    private readonly List<PlacedFixture> _fixtures = [];
    private readonly List<Route> _routes = [];
    private readonly List<Underlay> _underlays = [];
    private readonly List<Column> _columns = [];
    private readonly List<Beam> _beams = [];
    private List<Space> _spaces = [];
    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();

    public string Name { get; set; } = "Edificio sin nombre";
    public BuildingType Type { get; set; } = BuildingType.Vivienda;
    /// <summary>Lugar y orientación del edificio, para el estudio de soleamiento.</summary>
    public SiteLocation Site { get; set; } = SiteLocation.Default;

    /// <summary>Reglas del asistente y precios unitarios; se guardan con el proyecto.</summary>
    public AdvisorSettings Advisor { get; set; } = new();

    public IReadOnlyList<Level> Levels => _levels;
    public IReadOnlyList<Wall> Walls => _walls;
    public IReadOnlyList<Opening> Openings => _openings;
    public IReadOnlyList<Slab> Slabs => _slabs;
    public IReadOnlyList<Stair> Stairs => _stairs;
    public IReadOnlyList<SpaceTag> SpaceTags => _tags;
    public IReadOnlyList<Space> Spaces => _spaces;
    public IReadOnlyList<PlacedFixture> Fixtures => _fixtures;
    public IReadOnlyList<Route> Routes => _routes;
    /// <summary>Columnas (pilares) de cada nivel.</summary>
    public IReadOnlyList<Column> Columns => _columns;
    /// <summary>Vigas bajo el techo de cada nivel.</summary>
    public IReadOnlyList<Beam> Beams => _beams;
    /// <summary>Circuitos, apagadores y canalizaciones de la instalación eléctrica. Se modifica dentro de <see cref="Edit"/>.</summary>
    public ElectricalInstallation Electrical { get; private set; } = new();
    /// <summary>Planos de referencia (DXF o escaneados) bajo cada nivel. No entran en deshacer/rehacer.</summary>
    public IReadOnlyList<Underlay> Underlays => _underlays;

    public event EventHandler? Changed;

    public BuildingDocument()
    {
        _levels.Add(new Level("N0", "Planta baja", 0, 3.0));
    }

    // ---------------------------------------------------------------- calcos

    /// <summary>Añade un plano de referencia. Los calcos no pasan por deshacer: son una ayuda, no parte del edificio.</summary>
    public Underlay AddUnderlay(Underlay u)
    {
        var id = u.Id;
        for (int n = _underlays.Count + 1; string.IsNullOrEmpty(id) || _underlays.Any(x => x.Id == id); n++) id = $"C{n}";
        u = u with { Id = id };
        _underlays.Add(u);
        OnChanged();
        return u;
    }

    public void ReplaceUnderlay(Underlay u)
    {
        int i = _underlays.FindIndex(x => x.Id == u.Id);
        if (i < 0) return;
        _underlays[i] = u;
        OnChanged();
    }

    public void RemoveUnderlay(string id)
    {
        if (_underlays.RemoveAll(x => x.Id == id) > 0) OnChanged();
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    // ---------------------------------------------------------------- edición

    /// <summary>Aplica un cambio guardando el estado anterior para poder deshacerlo.</summary>
    public void Edit(Action<Editor> change)
    {
        _undo.Push(Snapshot());
        _redo.Clear();
        change(new Editor(this));
        OnChanged();
    }

    /// <summary>
    /// Cambio sin nuevo punto de deshacer: para seguir moviendo con el ratón lo que se acaba de crear con <see cref="Edit"/>
    /// (Ctrl + arrastrar deja una copia que se mueve hasta soltar; se deshace de una vez).
    /// </summary>
    public void EditLive(Action<Editor> change)
    {
        change(new Editor(this));
        OnChanged();
    }

    /// <summary>¿Se puede copiar este elemento? (luminarias, contactos, columnas, vigas, muros y escaleras).</summary>
    public bool CanCopy(string? id) => id is not null &&
        (_fixtures.Any(f => f.Id == id) || _columns.Any(c => c.Id == id) || _beams.Any(b => b.Id == id) ||
         _walls.Any(w => w.Id == id) || _stairs.Any(s => s.Id == id));

    /// <summary>Copia inmutable del elemento (para el portapapeles), o null si no se copia.</summary>
    public object? Find(string? id) =>
        (object?)_fixtures.FirstOrDefault(f => f.Id == id) ?? (object?)_columns.FirstOrDefault(c => c.Id == id) ??
        (object?)_beams.FirstOrDefault(b => b.Id == id) ?? (object?)_walls.FirstOrDefault(w => w.Id == id) ??
        _stairs.FirstOrDefault(s => s.Id == id);

    public void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(Snapshot());
        LoadJson(_undo.Pop(), keepUnderlays: true);
        OnChanged();
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(Snapshot());
        LoadJson(_redo.Pop(), keepUnderlays: true);
        OnChanged();
    }

    private void OnChanged()
    {
        RecomputeSpaces();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Operaciones de edición. Solo se obtiene dentro de <see cref="Edit"/>.</summary>
    public sealed class Editor
    {
        private readonly BuildingDocument _d;
        internal Editor(BuildingDocument d) => _d = d;

        public string NewId(string prefix)
        {
            var used = _d._walls.Select(w => w.Id).Concat(_d._openings.Select(o => o.Id)).Concat(_d._slabs.Select(s => s.Id))
                .Concat(_d._stairs.Select(s => s.Id)).Concat(_d._fixtures.Select(f => f.Id)).Concat(_d._routes.Select(r => r.Id))
                .Concat(_d._levels.Select(l => l.Id)).Concat(_d._columns.Select(c => c.Id)).Concat(_d._beams.Select(b => b.Id)).ToHashSet();
            for (int i = 1; ; i++)
                if (!used.Contains(prefix + i)) return prefix + i;
        }

        /// <summary>Siguiente designación libre de componente (X1, X2…) para un prefijo dado.</summary>
        public string NewComponentId(string prefix)
        {
            var used = _d._fixtures.Select(f => f.ComponentId).ToHashSet();
            for (int i = 1; ; i++)
                if (!used.Contains(prefix + i)) return prefix + i;
        }

        public void Clear()
        {
            _d._levels.Clear(); _d._walls.Clear(); _d._openings.Clear(); _d._slabs.Clear();
            _d._stairs.Clear(); _d._tags.Clear(); _d._fixtures.Clear(); _d._routes.Clear();
            _d._columns.Clear(); _d._beams.Clear(); _d.Electrical = new ElectricalInstallation();
        }

        /// <summary>Instalación eléctrica para modificarla con deshacer.</summary>
        public ElectricalInstallation Electrical => _d.Electrical;

        public Column AddColumn(string levelId, Point2 center, double width = 0.30, double depth = 0.30, double rotation = 0, string material = "concreto")
        {
            var c = new Column(NewId("K"), levelId, center, width, depth, rotation, material);
            _d._columns.Add(c);
            return c;
        }

        public Beam AddBeam(string levelId, Point2 a, Point2 b, double width = 0.25, double depth = 0.45, string material = "concreto")
        {
            var v = new Beam(NewId("T"), levelId, a, b, width, depth, material);
            _d._beams.Add(v);
            return v;
        }

        public void ReplaceRoute(Route old, Route @new) => _d._routes[_d._routes.IndexOf(old)] = @new;
        public void Replace(Column old, Column @new) => _d._columns[_d._columns.IndexOf(old)] = @new;
        public void Replace(Beam old, Beam @new) => _d._beams[_d._beams.IndexOf(old)] = @new;

        /// <summary>Sustituye un elemento colocado (mismo id) y rehace sus rutas para que lo sigan.</summary>
        public void Replace(PlacedFixture old, PlacedFixture @new)
        {
            _d._fixtures[_d._fixtures.IndexOf(old)] = @new;
            for (int i = 0; i < _d._routes.Count; i++)
            {
                var r = _d._routes[i];
                if (r.FromFixtureId != @new.Id && r.ToFixtureId != @new.Id) continue;
                var from = _d._fixtures.First(f => f.Id == r.FromFixtureId);
                var to = _d._fixtures.First(f => f.Id == r.ToFixtureId);
                _d._routes[i] = r with { Segments = RouteBuilder.Build(_d, from, to, RouteBuilder.GuessStyle(r)) };
            }
        }

        public Level AddLevel(string name, double elevation, double height, string? id = null)
        {
            var l = new Level(id ?? NewId("N"), name, elevation, height);
            _d._levels.Add(l);
            return l;
        }

        public Wall AddWall(string levelId, Point2 a, Point2 b, double thickness = 0.15, double height = 2.8, string material = "bloque")
        {
            var w = new Wall(NewId("M"), levelId, a, b, thickness, height, material);
            _d._walls.Add(w);
            return w;
        }

        /// <summary>Muros cerrados a lo largo de un polígono.</summary>
        public IReadOnlyList<Wall> AddWallLoop(string levelId, IReadOnlyList<Point2> pts, double thickness = 0.15, double height = 2.8)
        {
            var walls = new List<Wall>();
            for (int i = 0; i < pts.Count; i++) walls.Add(AddWall(levelId, pts[i], pts[(i + 1) % pts.Count], thickness, height));
            return walls;
        }

        public Opening AddDoor(Wall wall, double offset, double width = 0.8, double height = 2.1)
        {
            var o = new Opening(NewId("P"), wall.Id, OpeningKind.Door, offset, width, height, 0);
            _d._openings.Add(o);
            return o;
        }

        public Opening AddWindow(Wall wall, double offset, double width = 1.2, double height = 1.2, double sill = 0.9)
        {
            var o = new Opening(NewId("V"), wall.Id, OpeningKind.Window, offset, width, height, sill);
            _d._openings.Add(o);
            return o;
        }

        public Slab AddSlab(string levelId, IReadOnlyList<Point2> outline, double thickness = 0.15, SlabKind kind = SlabKind.Floor)
        {
            var s = new Slab(NewId("L"), levelId, outline, thickness, kind);
            _d._slabs.Add(s);
            return s;
        }

        public Stair AddStair(string levelId, Point2 start, double angle, double width, double rise,
            StairShape shape = StairShape.Straight, bool turnLeft = true)
        {
            var s = new Stair(NewId("E"), levelId, start, angle, width, rise, shape, turnLeft);
            _d._stairs.Add(s);
            return s;
        }

        public void TagSpace(string levelId, Point2 anchor, string name, string use)
        {
            _d._tags.RemoveAll(t => t.LevelId == levelId && t.Anchor.DistanceTo(anchor) < 1e-6);
            _d._tags.Add(new SpaceTag(levelId, anchor, name, use));
        }

        /// <summary>Renombra el recinto que contiene <paramref name="point"/> (sustituye la etiqueta que hubiera dentro).</summary>
        public void RenameSpaceAt(string levelId, Point2 point, string name, string use)
        {
            var space = _d._spaces.FirstOrDefault(s => s.LevelId == levelId && Geo.Contains(s.Outline, point));
            if (space is not null)
                _d._tags.RemoveAll(t => t.LevelId == levelId && Geo.Contains(space.Outline, t.Anchor));
            _d._tags.Add(new SpaceTag(levelId, point, name, use));
        }

        public PlacedFixture AddFixture(PlacedFixture f)
        {
            _d._fixtures.Add(f);
            return f;
        }

        public Route AddRoute(Route r)
        {
            _d._routes.Add(r);
            return r;
        }

        public void ReplaceLevel(string levelId, Func<Level, Level> change)
        {
            int i = _d._levels.FindIndex(l => l.Id == levelId);
            _d._levels[i] = change(_d._levels[i]) with { Id = levelId };
        }

        /// <summary>Quita un nivel (debe estar vacío; borra antes su contenido). Siempre queda al menos uno.</summary>
        public void RemoveLevel(string levelId)
        {
            if (_d._levels.Count <= 1) return;
            _d._levels.RemoveAll(l => l.Id == levelId);
            _d._tags.RemoveAll(t => t.LevelId == levelId);
        }

        public void Replace(Wall old, Wall @new) => _d._walls[_d._walls.IndexOf(old)] = @new;
        public void Replace(Opening old, Opening @new) => _d._openings[_d._openings.IndexOf(old)] = @new;
        public void Replace(Stair old, Stair @new) => _d._stairs[_d._stairs.IndexOf(old)] = @new;

        /// <summary>Borra un elemento por id junto con lo que depende de él (huecos de un muro, rutas de un elemento).</summary>
        /// <summary>
        /// Pone una copia de <paramref name="item"/> desplazada <paramref name="offset"/> en el nivel dado y devuelve su Id
        /// (null si no cabe, p. ej. un tomacorriente sin muro cerca). Los elementos de pared se pegan al muro más cercano.
        /// </summary>
        public string? AddCopy(object item, Point2 offset, string levelId)
        {
            switch (item)
            {
                case PlacedFixture f:
                {
                    var placed = PlaceFixtureCopy(f, offset, levelId);
                    if (placed is null) return null;
                    var t = FixtureCatalog.ByKind(f.Kind);
                    var copy = placed with { Id = NewId("F"), ComponentId = NewComponentId(t?.ComponentPrefix ?? Prefix(f.ComponentId)) };
                    _d._fixtures.Add(copy);
                    return copy.Id;
                }
                case Column c:
                {
                    var copy = c with { Id = NewId("K"), LevelId = levelId, Center = c.Center + offset };
                    _d._columns.Add(copy);
                    return copy.Id;
                }
                case Beam b:
                {
                    var copy = b with { Id = NewId("T"), LevelId = levelId, Start = b.Start + offset, End = b.End + offset };
                    _d._beams.Add(copy);
                    return copy.Id;
                }
                case Wall w:
                {
                    var copy = w with { Id = NewId("M"), LevelId = levelId, Start = w.Start + offset, End = w.End + offset };
                    _d._walls.Add(copy);
                    return copy.Id;
                }
                case Stair st:
                {
                    var copy = st with { Id = NewId("E"), LevelId = levelId, Start = st.Start + offset };
                    _d._stairs.Add(copy);
                    return copy.Id;
                }
                default:
                    return null;
            }
        }

        /// <summary>Vuelve a colocar una copia ya creada: el original desplazado <paramref name="offset"/>.</summary>
        public void MoveCopy(string copyId, object original, Point2 offset)
        {
            switch (original)
            {
                case PlacedFixture f when _d._fixtures.FindIndex(x => x.Id == copyId) is var i and >= 0:
                    if (PlaceFixtureCopy(f, offset, _d._fixtures[i].LevelId) is { } placed)
                        _d._fixtures[i] = placed with { Id = copyId, ComponentId = _d._fixtures[i].ComponentId };
                    break;
                case Column c when _d._columns.FindIndex(x => x.Id == copyId) is var i and >= 0:
                    _d._columns[i] = _d._columns[i] with { Center = c.Center + offset };
                    break;
                case Beam b when _d._beams.FindIndex(x => x.Id == copyId) is var i and >= 0:
                    _d._beams[i] = _d._beams[i] with { Start = b.Start + offset, End = b.End + offset };
                    break;
                case Wall w when _d._walls.FindIndex(x => x.Id == copyId) is var i and >= 0:
                    _d._walls[i] = _d._walls[i] with { Start = w.Start + offset, End = w.End + offset };
                    break;
                case Stair st when _d._stairs.FindIndex(x => x.Id == copyId) is var i and >= 0:
                    _d._stairs[i] = _d._stairs[i] with { Start = st.Start + offset };
                    break;
            }
        }

        private PlacedFixture? PlaceFixtureCopy(PlacedFixture f, Point2 offset, string levelId)
        {
            var target = f.Position.Xy + offset;
            if (FixtureCatalog.ByKind(f.Kind) is not { } t)
                return f with { LevelId = levelId, Position = new Point3(target, f.Position.Z) };
            var lvl = _d.GetLevel(f.LevelId);
            var (ghost, _) = FixturePlacer.Locate(_d, t, levelId, target, height: f.Position.Z - lvl.Elevation);
            return ghost;
        }

        private static string Prefix(string id) => System.Text.RegularExpressions.Regex.Replace(id, "[0-9]+$", "");

        public void Delete(string id)
        {
            if (_d._walls.RemoveAll(w => w.Id == id) > 0)
            {
                _d._openings.RemoveAll(o => o.HostWallId == id);
                _d._fixtures.RemoveAll(f => f.HostId == id);
            }
            if (_d._columns.RemoveAll(c => c.Id == id) > 0) _d._fixtures.RemoveAll(f => f.HostId == id);
            if (_d._beams.RemoveAll(b => b.Id == id) > 0) _d._fixtures.RemoveAll(f => f.HostId == id);
            _d._openings.RemoveAll(o => o.Id == id);
            _d._slabs.RemoveAll(s => s.Id == id);
            _d._stairs.RemoveAll(s => s.Id == id);
            _d._fixtures.RemoveAll(f => f.Id == id);
            var fixtureIds = _d._fixtures.Select(f => f.Id).ToHashSet();
            _d._routes.RemoveAll(r => r.Id == id || !fixtureIds.Contains(r.FromFixtureId) || !fixtureIds.Contains(r.ToFixtureId));
            _d.Electrical.Circuits.RemoveAll(c => c.Id == id);
            _d.Electrical.Prune(fixtureIds, _d._routes.Select(r => r.Id).ToHashSet());
        }

        /// <summary>
        /// Copia todo lo de un nivel a un nivel nuevo encima (planta tipo de hotel o edificio de viviendas).
        /// Las escaleras no se copian en el último nivel creado si no hay nivel superior; se copian igualmente para editarlas.
        /// </summary>
        public Level DuplicateLevel(string levelId, string? name = null)
        {
            var src = _d._levels.First(l => l.Id == levelId);
            var top = _d._levels.MaxBy(l => l.Elevation)!;
            var lvl = AddLevel(name ?? $"Planta {_d._levels.Count}", top.Elevation + top.Height, src.Height);

            var wallMap = new Dictionary<string, string>();
            foreach (var w in _d._walls.Where(w => w.LevelId == levelId).ToList())
            {
                var nw = w with { Id = NewId("M"), LevelId = lvl.Id };
                _d._walls.Add(nw);
                wallMap[w.Id] = nw.Id;
            }
            foreach (var o in _d._openings.Where(o => wallMap.ContainsKey(o.HostWallId)).ToList())
                _d._openings.Add(o with { Id = NewId(o.Kind == OpeningKind.Door ? "P" : "V"), HostWallId = wallMap[o.HostWallId] });
            foreach (var s in _d._slabs.Where(s => s.LevelId == levelId).ToList())
                _d._slabs.Add(s with { Id = NewId("L"), LevelId = lvl.Id });
            foreach (var s in _d._stairs.Where(s => s.LevelId == levelId).ToList())
                _d._stairs.Add(s with { Id = NewId("E"), LevelId = lvl.Id });
            foreach (var t in _d._tags.Where(t => t.LevelId == levelId).ToList())
                _d._tags.Add(t with { LevelId = lvl.Id });
            foreach (var c in _d._columns.Where(c => c.LevelId == levelId).ToList())
                _d._columns.Add(c with { Id = NewId("K"), LevelId = lvl.Id });
            foreach (var b in _d._beams.Where(b => b.LevelId == levelId).ToList())
                _d._beams.Add(b with { Id = NewId("T"), LevelId = lvl.Id });
            return lvl;
        }
    }

    // ---------------------------------------------------------------- consultas

    public Level GetLevel(string id) => _levels.First(l => l.Id == id);

    public Point3 GetWallPoint(string wallId, WallFace face, double distance, double height)
    {
        var w = _walls.First(x => x.Id == wallId);
        var level = GetLevel(w.LevelId);
        var dir = w.Direction;
        var normal = dir.Perp() * (face == WallFace.A ? 1 : -1);
        var p = w.Start + dir * distance + normal * (w.Thickness / 2);
        return new Point3(p, level.Elevation + height);
    }

    /// <summary>Muro del nivel más cercano a un punto (y la distancia al eje), o null si está más lejos que <paramref name="maxDistance"/>.</summary>
    public (Wall Wall, double Along, WallFace Face)? NearestWall(string levelId, Point2 p, double maxDistance)
    {
        Wall? best = null;
        double bestD = maxDistance;
        foreach (var w in _walls.Where(w => w.LevelId == levelId))
        {
            double d = Geo.DistanceToSegment(w.Start, w.End, p);
            if (d <= bestD) { bestD = d; best = w; }
        }
        if (best is null) return null;
        double along = Geo.ProjectT(best.Start, best.End, p) * best.Length;
        var face = Point2.Cross(best.End - best.Start, p - best.Start) >= 0 ? WallFace.A : WallFace.B;
        return (best, along, face);
    }

    public Space? SpaceAt(string levelId, Point2 p) =>
        _spaces.Where(s => s.LevelId == levelId && Geo.Contains(s.Outline, p)).MinBy(s => s.Area);

    private void RecomputeSpaces()
    {
        var spaces = new List<Space>();
        foreach (var level in _levels)
        {
            var rooms = SpaceDetector.FindRooms(_walls.Where(w => w.LevelId == level.Id).Select(w => (w.Start, w.End)));
            int n = 1;
            foreach (var poly in rooms.OrderBy(p => Geo.Centroid(p).Y).ThenBy(p => Geo.Centroid(p).X))
            {
                var tag = _tags.FirstOrDefault(t => t.LevelId == level.Id && Geo.Contains(poly, t.Anchor));
                spaces.Add(new Space(
                    $"{level.Id}-R{n}", level.Id,
                    tag?.Name ?? $"Espacio {n}", tag?.Use ?? "sin_uso",
                    poly, Geo.SignedArea(poly), Geo.Perimeter(poly)));
                n++;
            }
        }
        _spaces = spaces;
    }

    // ---------------------------------------------------------------- archivo

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed record FileDto(
        int Version, string Name, BuildingType Type,
        List<Level> Levels, List<Wall> Walls, List<Opening> Openings, List<Slab> Slabs, List<Stair> Stairs,
        List<SpaceTag> SpaceTags, List<PlacedFixture> Fixtures, List<Route> Routes, AdvisorSettings? Advisor = null,
        List<Underlay>? Underlays = null, SiteLocation? Site = null,
        List<Column>? Columns = null, List<Beam>? Beams = null, ElectricalInstallation? Electrical = null);

    public const int FileVersion = 1;
    public const string FileExtension = ".edif.json";

    public string ToJson() => JsonSerializer.Serialize(
        new FileDto(FileVersion, Name, Type, _levels, _walls, _openings, _slabs, _stairs, _tags, _fixtures, _routes, Advisor, _underlays, Site, _columns, _beams, Electrical), JsonOpts);

    /// <summary>Estado para deshacer: sin los calcos, que pueden ser grandes y no se deshacen.</summary>
    private string Snapshot() => JsonSerializer.Serialize(
        new FileDto(FileVersion, Name, Type, _levels, _walls, _openings, _slabs, _stairs, _tags, _fixtures, _routes, Advisor, null, Site, _columns, _beams, Electrical), JsonOpts);

    public static BuildingDocument FromJson(string json)
    {
        var d = new BuildingDocument();
        d.LoadJson(json);
        d.RecomputeSpaces();
        return d;
    }

    private void LoadJson(string json, bool keepUnderlays = false)
    {
        var dto = JsonSerializer.Deserialize<FileDto>(json, JsonOpts) ?? throw new InvalidDataException("Archivo de edificio vacío.");
        if (dto.Version > FileVersion) throw new InvalidDataException($"El archivo es de una versión más nueva ({dto.Version}).");
        Name = dto.Name;
        Type = dto.Type;
        Replace(_levels, dto.Levels); Replace(_walls, dto.Walls); Replace(_openings, dto.Openings);
        Replace(_slabs, dto.Slabs); Replace(_stairs, dto.Stairs); Replace(_tags, dto.SpaceTags);
        Replace(_fixtures, dto.Fixtures); Replace(_routes, dto.Routes);
        Replace(_columns, dto.Columns); Replace(_beams, dto.Beams);
        Electrical = dto.Electrical ?? new ElectricalInstallation();
        Advisor = dto.Advisor ?? new AdvisorSettings();
        Site = dto.Site ?? SiteLocation.Default;
        if (!keepUnderlays) Replace(_underlays, dto.Underlays);
        if (_levels.Count == 0) _levels.Add(new Level("N0", "Planta baja", 0, 3.0));
    }

    private static void Replace<T>(List<T> target, List<T>? src)
    {
        target.Clear();
        if (src is not null) target.AddRange(src);
    }

    /// <summary>Reemplaza todo el contenido (p. ej. al abrir un archivo o cargar una plantilla) vaciando el historial.</summary>
    public void LoadFrom(BuildingDocument other)
    {
        LoadJson(other.ToJson());
        _undo.Clear();
        _redo.Clear();
        OnChanged();
    }
}
