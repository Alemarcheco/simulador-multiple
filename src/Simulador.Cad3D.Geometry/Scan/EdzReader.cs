using System.Text;
using System.Xml.Linq;
using SharpCompress.Archives;

namespace Simulador.Cad3D.Geometry.Scan;

/// <summary>
/// Abre paquetes .edz (EPLAN Data Portal, archivo 7z, o los que crean Simulador multiple y Tableros eléctricos, ZIP)
/// para ver y editar en Diseño 3D el modelo 3D que traen: mallas OBJ (con su .mtl), STL, PLY, GLB/glTF o USDZ, o un
/// STEP (que se abre con OpenCASCADE). También lee marca, referencia y descripción de las propiedades P_ARTICLE_*.
/// Las macros 3D de EPLAN (.ema) son binarias y propietarias: no se pueden leer fuera de EPLAN.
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
        /// <summary>«Marca Referencia», o el nombre del archivo si el paquete no lo dice.</summary>
        public string Title(string fileName)
        {
            var t = $"{Brand} {Reference}".Trim();
            return t.Length > 0 ? t : Path.GetFileNameWithoutExtension(fileName);
        }
    }

    public static Dictionary<string, byte[]> Unpack(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"no se encuentra {path}");
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using var stream = File.OpenRead(path);
        IArchive archive;
        try { archive = ArchiveFactory.OpenArchive(stream); }
        catch (Exception ex) { throw new InvalidDataException($"{Path.GetFileName(path)} no es un paquete .edz válido ({ex.Message})", ex); }
        using (archive)
            foreach (var e in archive.Entries)
            {
                if (e.IsDirectory || e.Key is null || e.Size > MaxEntry) continue;
                using var s = e.OpenEntryStream();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                files[Normalize(e.Key)] = ms.ToArray();
            }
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
        return new Contents(brand, reference, description, meshes, steps, ema, files.Keys.ToList());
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
        var pick = !string.IsNullOrWhiteSpace(entry) ? Normalize(entry) : c.Meshes.FirstOrDefault();
        if (pick is null || !files.TryGetValue(pick, out var data))
            throw new InvalidDataException(NoMeshMessage(c, Path.GetFileName(path)));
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

    /// <summary>Explicación de por qué un paquete no trae un modelo que se pueda abrir como malla.</summary>
    public static string NoMeshMessage(Contents c, string fileName) =>
        c.Steps.Count > 0 ? $"{fileName} solo trae un modelo STEP: se abre con el motor OpenCASCADE."
        : c.HasEplanMacros ? $"{fileName} solo trae macros 3D de EPLAN (.ema), que son de formato cerrado y no se pueden leer fuera de EPLAN. Pide al fabricante el modelo en STEP."
        : $"{fileName} no trae ningún modelo 3D (OBJ, STL, PLY, GLB, USDZ o STEP).";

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
