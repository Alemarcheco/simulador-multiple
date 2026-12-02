using System.Text;
using System.Xml.Linq;
using SharpCompress.Archives;
using Simulador.Core.Model3D;

namespace Simulador.Cad3D.Geometry.Scan;

/// <summary>
/// Abre paquetes .edz (EPLAN Data Portal, archivo 7z, o los que crean Simulador multiple y Tableros eléctricos, ZIP)
/// para ver y editar en Diseño 3D el modelo 3D que traen: mallas OBJ (con su .mtl), STL, PLY, GLB/glTF o USDZ, o un
/// STEP (que se abre con OpenCASCADE). También lee marca, referencia y descripción de las propiedades P_ARTICLE_*.
/// Si solo trae macros de EPLAN (.ema), se usa la malla 3D que llevan dentro (<see cref="EplanMacro3D"/>).
/// </summary>
public static class EdzReader
{
    public const string Extension = ".edz";

    /// <summary>Tamaño máximo que se descomprime por archivo interno (protege de paquetes dañados).</summary>
    private const long MaxEntry = 256L * 1024 * 1024;

    private static readonly string[] MeshExtensions = [".obj", ".stl", ".ply", ".glb", ".gltf", ".usdz", ".usdc"];
    private static readonly string[] StepExtensions = [".stp", ".step"];

    public static bool IsEdz(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Lo que hay dentro de un paquete.</summary>
    public sealed record Contents(
        string Brand, string Reference, string Description,
        IReadOnlyList<string> Meshes, IReadOnlyList<string> Steps, bool HasEplanMacros, IReadOnlyList<string> AllFiles)
    {
        /// <summary>Macros de EPLAN (.ema) que traen modelo 3D.</summary>
        public IReadOnlyList<string> Macros3D { get; init; } = [];
        /// <summary>«Marca Referencia», o el nombre del archivo si el paquete no lo dice.</summary>
        public string Title(string fileName)
        {
            var t = $"{Brand} {Reference}".Trim();
            return t.Length > 0 ? t : Path.GetFileNameWithoutExtension(fileName);
        }
    }

    /// <summary>Lo que no hace falta para ver el modelo en los paquetes de EPLAN (7z): fotos, fichas PDF, planos 2D…</summary>
    private static readonly string[] SkipInEplan = [".pdf", ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".dxf", ".dwg", ".fc2", ".ems", ".doc", ".docx", ".xls", ".xlsx", ".zip", ".txt"];

    private static readonly object CacheGate = new();
    private static (string Key, Dictionary<string, byte[]> Files)? _lastUnpack;

    /// <summary>
    /// Archivos del paquete (el último leído queda en memoria: abrir varios modelos del mismo paquete no lo
    /// descomprime cada vez). Los paquetes de EPLAN se leen de principio a fin (en los 7z «sólidos» es mucho más
    /// rápido) y se saltan fotos, PDF y las macros que solo traen el símbolo del esquema.
    /// </summary>
    public static Dictionary<string, byte[]> Unpack(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"no se encuentra {path}");
        var key = $"{Path.GetFullPath(path)}|{File.GetLastWriteTimeUtc(path).Ticks}|{new FileInfo(path).Length}";
        lock (CacheGate)
            if (_lastUnpack is { } hit && hit.Key == key) return hit.Files;
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using var stream = File.OpenRead(path);
        IArchive archive;
        try { archive = ArchiveFactory.OpenArchive(stream); }
        catch (Exception ex) { throw new InvalidDataException($"{Path.GetFileName(path)} no es un paquete .edz válido ({ex.Message})", ex); }
        var eplan = archive.Type == SharpCompress.Common.ArchiveType.SevenZip;
        using (archive)
        {
            void Take(string name, Func<Stream> open)
            {
                if (eplan && SkipInEplan.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase))) return;
                using var s = open();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                var data = ms.ToArray();
                // De las macros solo interesan las que traen 3D (los paquetes grandes traen miles de símbolos 2D).
                files[name] = EplanMacro3D.IsMacro(name) && !EplanMacro3D.HasMesh(data) ? [] : data;
            }
            if (eplan || archive.IsSolid)
            {
                // En un 7z «sólido» se lee de principio a fin: abrir cada archivo aparte lo descomprimiría todo otra vez.
                using var reader = archive.ExtractAllEntries();
                while (reader.MoveToNextEntry())
                {
                    var e = reader.Entry;
                    if (e.IsDirectory || e.Key is null || e.Size > MaxEntry) continue;
                    Take(Normalize(e.Key), reader.OpenEntryStream);
                }
            }
            else
                foreach (var e in archive.Entries)
                {
                    if (e.IsDirectory || e.Key is null || e.Size > MaxEntry) continue;
                    Take(Normalize(e.Key), e.OpenEntryStream);
                }
        }
        lock (CacheGate) _lastUnpack = (key, files);
        return files;
    }

    public static Contents Inspect(string path) => Inspect(Unpack(path));

    public static Contents Inspect(Dictionary<string, byte[]> files)
    {
        string brand = "", reference = "", description = "", partNr = "";
        foreach (var (name, data) in files.Where(f => f.Key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            XDocument xml;
            try { xml = XDocument.Parse(Decode(data)); }
            catch { continue; }
            foreach (var el in xml.Descendants())
            {
                var p = Properties(el);
                if (!p.ContainsKey("P_ARTICLE_PARTNR") && !p.ContainsKey("P_ARTICLE_TYPENR")) continue;
                brand = Get(p, "P_ARTICLE_MANUFACTURER");
                partNr = Get(p, "P_ARTICLE_PARTNR");
                reference = Get(p, "P_ARTICLE_TYPENR");
                if (reference.Length == 0) reference = Get(p, "P_ARTICLE_ORDERNR");
                description = Get(p, "P_ARTICLE_DESCR1");
                if (description.Length == 0) description = Get(p, "P_ARTICLE_NOTE");
                break;
            }
            if (partNr.Length > 0 || reference.Length > 0) break;
        }
        if (reference.Length == 0 && partNr.Length > 0) reference = partNr.Contains('.') ? partNr[(partNr.IndexOf('.') + 1)..] : partNr;
        if (brand.Length == 0 && partNr.Contains('.')) brand = partNr[..partNr.IndexOf('.')];

        bool Has(string k, string[] exts) => exts.Any(e => k.EndsWith(e, StringComparison.OrdinalIgnoreCase));
        var meshes = files.Keys.Where(k => Has(k, MeshExtensions)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        // Un .gltf trae aparte su .bin; si hay .glb y .gltf del mismo modelo vale con uno.
        var steps = files.Keys.Where(k => Has(k, StepExtensions)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        var ema = files.Keys.Any(k => k.EndsWith(".ema", StringComparison.OrdinalIgnoreCase));
        var macros = files.Where(f => EplanMacro3D.IsMacro(f.Key) && f.Value.Length > 0).Select(f => f.Key)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        return new Contents(brand, reference, description, meshes, steps, ema, files.Keys.ToList()) { Macros3D = macros };
    }

    /// <summary>
    /// Malla de un paquete, con Z arriba, en milímetros (<see cref="ScanMesh.MetersPerUnit"/> = 0,001) y el frente del
    /// aparato mirando a −Y (hacia quien mira en la vista «Frente»).
    /// </summary>
    /// <param name="entry">Archivo de dentro del paquete; vacío = el primero que haya.</param>
    public static ScanMesh ReadMesh(string path, string? entry = null, UpAxis up = UpAxis.Automatico)
    {
        var files = Unpack(path);
        var c = Inspect(files);
        var pick = !string.IsNullOrWhiteSpace(entry) ? Normalize(entry) : c.Meshes.FirstOrDefault() ?? c.Macros3D.FirstOrDefault();
        if (pick is null || !files.TryGetValue(pick, out var data))
            throw new InvalidDataException(NoMeshMessage(c, Path.GetFileName(path)));
        if (EplanMacro3D.IsMacro(pick))
        {
            var model = EplanMacro3D.Read(data) ?? throw new InvalidDataException($"{Path.GetFileName(pick)} no trae modelo 3D (solo el símbolo del esquema).");
            var (w, h, d) = MacroSize(files, pick);
            return FromMacro(model, w, h, d);
        }
        var dir = Path.GetDirectoryName(pick)?.Replace('\\', '/') ?? "";
        Func<string, byte[]?> sibling = name =>
        {
            var n = Normalize(Uri.UnescapeDataString(name));
            if (files.TryGetValue(dir.Length > 0 ? dir + "/" + n : n, out var b) || files.TryGetValue(n, out b)) return b;
            var fn = Path.GetFileName(n);
            return files.FirstOrDefault(f => string.Equals(Path.GetFileName(f.Key), fn, StringComparison.OrdinalIgnoreCase)).Value;
        };
        // Los paquetes guardan el modelo como lo usa Tableros: X ancho, Y hacia fuera de la placa (hacia quien mira),
        // Z alto, en mm. Se lee tal cual (Z arriba) y se pasa Y → −Y para que el frente se vea en la vista «Frente».
        var mesh = ScanReader.Read(data, Path.GetExtension(pick), up == UpAxis.Automatico ? UpAxis.Z : up, sibling);
        if (up == UpAxis.Automatico)
        {
            mesh.Transform(v => new Vec3(v.X, -v.Y, v.Z));
            mesh.FlipWinding();
        }
        mesh.MetersPerUnit ??= 0.001;
        return mesh;
    }

    /// <summary>
    /// Malla de una macro de EPLAN con Z arriba, el frente hacia −Y (vista «Frente») y en mm. Las medidas de la ficha
    /// (si se conocen) ayudan a saber qué eje es el ancho, el alto y el fondo.
    /// </summary>
    public static ScanMesh FromMacro(EplanMacro3D.Model m, double width = 0, double height = 0, double depth = 0)
    {
        var (front, up) = EplanMacro3D.Orientation(m, width, height, depth);
        var f = EplanMacro3D.Dir(front);
        var u = EplanMacro3D.Dir(up);
        var back = -f;                                  // eje Y del simulador: hacia dentro (el frente mira a −Y)
        var x = System.Numerics.Vector3.Cross(back, u); // X = Y × Z: giro sin espejo
        var mesh = new ScanMesh { Colors = [], MetersPerUnit = 0.001 };
        foreach (var (a, b, c, col) in m.Triangles)
            foreach (var i in new[] { a, b, c })
            {
                var p = m.Positions[i];
                mesh.Indices.Add(mesh.Vertices.Count);
                mesh.Vertices.Add(new Vec3(System.Numerics.Vector3.Dot(p, x), System.Numerics.Vector3.Dot(p, back), System.Numerics.Vector3.Dot(p, u)));
                mesh.Colors!.Add(col);
            }
        // Que las caras miren hacia fuera (las macros no siempre las ordenan igual).
        if (mesh.Volume() < 0) mesh.FlipWinding();
        return mesh;
    }

    /// <summary>Medidas (ancho, alto, fondo) de la pieza del paquete que usa esta macro; 0 si no se sabe.</summary>
    private static (double W, double H, double D) MacroSize(Dictionary<string, byte[]> files, string macro)
    {
        var fn = Path.GetFileName(macro);
        foreach (var (name, data) in files.Where(f => f.Key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            XDocument xml;
            try { xml = XDocument.Parse(Decode(data)); }
            catch { continue; }
            foreach (var el in xml.Descendants())
            {
                var p = Properties(el);
                var uses = new[] { "P_ARTICLE_MACRO", "P_ARTICLE_GROUPSYMBOLMACRO" }
                    .Any(k => p.TryGetValue(k, out var v) && v.Replace('\\', '/').EndsWith("/" + fn, StringComparison.OrdinalIgnoreCase));
                if (!uses) continue;
                double N(string k) => double.TryParse(Get(p, k).Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
                return (N("P_ARTICLE_WIDTH"), N("P_ARTICLE_HEIGHT"), N("P_ARTICLE_DEPTH"));
            }
        }
        return (0, 0, 0);
    }

    /// <summary>Explicación de por qué un paquete no trae un modelo que se pueda abrir como malla.</summary>
    public static string NoMeshMessage(Contents c, string fileName) =>
        c.Steps.Count > 0 ? $"{fileName} solo trae un modelo STEP: se abre con el motor OpenCASCADE."
        : c.Macros3D.Count > 0 ? $"{fileName} trae su modelo 3D en macros de EPLAN (.ema)."
        : c.HasEplanMacros ? $"{fileName} no trae modelo 3D: sus macros de EPLAN (.ema) solo tienen el símbolo del esquema. Sirve para la librería de Tableros (medidas y datos), no para verlo en 3D."
        : c.AllFiles.Any(f => f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            ? $"{fileName} solo trae datos de piezas (referencias y medidas), sin modelo 3D. Sirve para la librería de Tableros."
            : $"{fileName} no trae ningún modelo 3D (OBJ, STL, PLY, GLB, USDZ, STEP o macro 3D de EPLAN).";

    /// <summary>Copia un archivo del paquete a <paramref name="folder"/> (para abrir un STEP con OpenCASCADE).</summary>
    public static string Extract(string path, string entry, string folder)
    {
        var files = Unpack(path);
        if (!files.TryGetValue(Normalize(entry), out var data)) throw new FileNotFoundException($"{entry} no está en el paquete");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, Path.GetFileName(Normalize(entry)));
        File.WriteAllBytes(target, data);
        return target;
    }

    /// <summary>Carpeta donde se sacan los STEP de los paquetes para abrirlos.</summary>
    public static string ExtractFolder(string edzPath)
    {
        var name = Path.GetFileNameWithoutExtension(edzPath);
        var safe = new string(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SimuladorMultiple", "EdzAbiertos", safe);
    }

    private static string Normalize(string key) => key.Replace('\\', '/').TrimStart('/');

    private static string Decode(byte[] data)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        return Encoding.UTF8.GetString(data).TrimStart('﻿');
    }

    private static Dictionary<string, string> Properties(XElement el)
    {
        var p = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in el.Attributes())
            if (a.Name.LocalName.StartsWith("P_ARTICLE_", StringComparison.OrdinalIgnoreCase)) p[a.Name.LocalName] = a.Value;
        foreach (var c in el.Elements())
        {
            var n = c.Name.LocalName;
            if (n.StartsWith("P_ARTICLE_", StringComparison.OrdinalIgnoreCase) && !c.HasElements) p[n] = c.Value.Trim();
            var key = (string?)c.Attribute("name") ?? (string?)c.Attribute("id") ?? (string?)c.Attribute("key");
            if (key is not null && key.StartsWith("P_ARTICLE_", StringComparison.OrdinalIgnoreCase))
                p[key] = ((string?)c.Attribute("value") ?? c.Value).Trim();
        }
        return p;
    }

    private static string Get(Dictionary<string, string> p, string key)
    {
        if (!p.TryGetValue(key, out var v)) return "";
        // EPLAN guarda los textos multilingües como «es_ES@texto;en_US@text;».
        if (v.Contains('@'))
        {
            var parts = v.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('@', 2)).Where(x => x.Length == 2).ToList();
            var pick = parts.FirstOrDefault(x => x[0].StartsWith("es", StringComparison.OrdinalIgnoreCase))
                       ?? parts.FirstOrDefault(x => x[0].StartsWith("en", StringComparison.OrdinalIgnoreCase)) ?? parts.FirstOrDefault();
            if (pick is not null) return pick[1].Trim();
        }
        return v.Trim();
    }
}
