using System.Globalization;
using System.Text;
using System.Xml.Linq;
using SharpCompress.Archives;
using Simulador.Core.Model3D;
using Simulador.Tableros.Model;

namespace Simulador.Tableros.Import;

/// <summary>
/// Lee librerías de fabricante en paquete .edz: el formato de EPLAN Data Portal (archivo 7z) o los paquetes que
/// genera Simulador multiple, que usan la misma estructura. Dentro busca cualquier XML con piezas descritas con las
/// propiedades de EPLAN (<c>P_ARTICLE_PARTNR</c>, <c>P_ARTICLE_MANUFACTURER</c>, <c>P_ARTICLE_TYPENR</c>,
/// <c>P_ARTICLE_DESCR1</c>, <c>P_ARTICLE_WIDTH/HEIGHT/DEPTH</c>…), ya vengan como atributos, como elementos hijos o
/// como pares nombre/valor, y el modelo 3D que las acompañe (.obj con su .mtl, o .stl).
/// Si la pieza no trae malla ni STEP, se usa el modelo 3D de su macro de EPLAN (.ema, ver <see cref="EplanMacro3D"/>).
/// </summary>
public static class EdzImporter
{
    /// <summary>Tamaño máximo que se descomprime por archivo interno (protege de paquetes dañados).</summary>
    private const long MaxEntry = 64L * 1024 * 1024;

    public sealed record Result(List<CatalogItem> Items, List<string> Notes);

    public static Result Read(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream, Path.GetFileName(path));
    }

    public static Result Read(Stream stream, string fileName)
    {
        var (files, macros, hadMacros) = Unpack(stream);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<CatalogItem>();
        var notes = new List<string>();
        foreach (var (name, data) in files.Where(f => f.Key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            XDocument xml;
            try { xml = XDocument.Parse(Decode(data)); }
            catch (Exception ex) { notes.Add($"{name}: XML no válido ({ex.Message})."); continue; }
            foreach (var part in Parts(xml))
            {
                var item = ToItem(part, files, macros, used, fileName, notes);
                if (item is not null) items.Add(item);
            }
        }
        // Macros 3D que no cita ninguna pieza del paquete: también se ofrecen, con la medida de su malla.
        foreach (var (path, macro) in macros.Where(m => !used.Contains(m.Key)))
        {
            var mesh = MacroMesh(macro, 0, 0, 0, false);
            if (mesh is null) continue;
            var reference = Path.GetFileNameWithoutExtension(path);
            var (w, h, d) = StepImporter.Size(mesh, false);
            var kind = GuessKind(reference + " " + macro.Name);
            var model = DeviceLibrary.Get(kind);
            items.Add(new CatalogItem(BrandFromMacroPath(path), reference, kind, model.Name, w, h, d, model.HeatW, DeviceLocation.Plate,
                model.OnRail, true, $"Macro 3D de EPLAN {Path.GetFileName(path)} (paquete {fileName})") { Mesh = mesh });
        }
        if (items.Count == 0)
            notes.Add(files.Keys.Any(k => k.EndsWith(".ema", StringComparison.OrdinalIgnoreCase)) || hadMacros
                ? $"{fileName}: sus macros de EPLAN (.ema) solo traen el símbolo del esquema, sin modelo 3D ni datos de pieza."
                : $"{fileName}: no se encontraron piezas con datos P_ARTICLE_* ni modelos 3D.");
        else if (items.All(i => i.Mesh is null))
            notes.Add($"{fileName}: trae {items.Count} pieza(s) con sus medidas pero sin modelo 3D: se dibujan con el aspecto genérico de cada tipo.");
        return new Result(items, notes);
    }

    /// <summary>En EPLAN Data Portal las macros van en items/macro/&lt;Fabricante&gt;/…: la marca es esa carpeta.</summary>
    private static string BrandFromMacroPath(string path)
    {
        var parts = path.Split('/');
        var i = Array.FindIndex(parts, p => p.Equals("macro", StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 2 < parts.Length ? parts[i + 1] : "Sin marca";
    }

    /// <summary>Extensiones que se leen del paquete; lo demás (fotos, PDF, DXF…) se salta para no llenar la memoria.</summary>
    private static readonly string[] Wanted = [".xml", ".obj", ".mtl", ".stl", ".stp", ".step", ".ema"];

    /// <summary>
    /// Lee el paquete de principio a fin (en los 7z «sólidos» de EPLAN, leerlos por orden es mucho más rápido) y guarda
    /// solo lo que hace falta. Las macros .ema se convierten en malla al momento; las que solo traen el símbolo 2D se
    /// descartan (los paquetes grandes de EPLAN traen miles).
    /// </summary>
    private static (Dictionary<string, byte[]> Files, Dictionary<string, EplanMacro3D.Model> Macros, bool HadMacros) Unpack(Stream stream)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var macros = new Dictionary<string, EplanMacro3D.Model>(StringComparer.OrdinalIgnoreCase);
        var hadMacros = false;
        using var archive = ArchiveFactory.OpenArchive(stream);
        foreach (var (key, open) in Entries(archive))
        {
            if (!Wanted.Any(x => key.EndsWith(x, StringComparison.OrdinalIgnoreCase))) continue;
            byte[] data;
            using (var s = open())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                data = ms.ToArray();
            }
            if (EplanMacro3D.IsMacro(key))
            {
                hadMacros = true;
                try
                {
                    if (EplanMacro3D.Read(data) is { } m) macros[key] = m;
                }
                catch { /* macro dañada: se ignora */ }
                continue;
            }
            files[key] = data;
        }
        return (files, macros, hadMacros);
    }

    /// <summary>Una macro de EPLAN suelta (.ema): si trae modelo 3D, una ficha con la medida de la malla.</summary>
    public static Result ReadMacro(string path)
    {
        var name = Path.GetFileName(path);
        var m = EplanMacro3D.Read(File.ReadAllBytes(path));
        if (m is null || MacroMesh(m, 0, 0, 0, false) is not { } mesh)
            return new([], [$"{name}: esta macro de EPLAN solo trae el símbolo del esquema, sin modelo 3D."]);
        var reference = Path.GetFileNameWithoutExtension(path);
        var (w, h, d) = StepImporter.Size(mesh, false);
        var kind = GuessKind(reference + " " + m.Name);
        var model = DeviceLibrary.Get(kind);
        var brand = StepImporter.GuessBrand(reference) is { Length: > 0 } b ? b : "Mis piezas";
        return new([new CatalogItem(brand, reference, kind, model.Name, w, h, d, model.HeatW, DeviceLocation.Plate, model.OnRail, true,
            $"Macro 3D de EPLAN {name}") { Mesh = mesh }], []);
    }

    /// <summary>
    /// Archivos del paquete en orden. Los 7z de EPLAN se leen de principio a fin (en un 7z «sólido» abrir cada
    /// archivo por separado lo descomprime todo otra vez); los ZIP, uno a uno.
    /// </summary>
    private static IEnumerable<(string Key, Func<Stream> Open)> Entries(IArchive archive)
    {
        if (archive.Type == SharpCompress.Common.ArchiveType.SevenZip || archive.IsSolid)
        {
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                var e = reader.Entry;
                if (e.IsDirectory || e.Key is null || e.Size > MaxEntry) continue;
                yield return (Normalize(e.Key), reader.OpenEntryStream);
            }
            yield break;
        }
        foreach (var e in archive.Entries)
        {
            if (e.IsDirectory || e.Key is null || e.Size > MaxEntry) continue;
            yield return (Normalize(e.Key), e.OpenEntryStream);
        }
    }

    /// <summary>¿Es un archivo 7z (como los .edz de EPLAN Data Portal)?</summary>
    public static bool IsSevenZip(string path)
    {
        Span<byte> head = stackalloc byte[6];
        using var f = File.OpenRead(path);
        return f.Read(head) == 6 && head.SequenceEqual(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C });
    }

    /// <summary>
    /// Guarda las fichas leídas como paquete .edz del simulador (ZIP con un XML y una malla .obj por pieza), que se
    /// vuelve a leer sin tener que abrir el paquete original.
    /// </summary>
    public static void WriteCompact(IReadOnlyList<CatalogItem> items, string path, string originalName)
    {
        var inv = CultureInfo.InvariantCulture;
        string A(string s) => System.Security.SecurityElement.Escape(s) ?? "";
        var xml = new StringBuilder();
        xml.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        xml.AppendLine($"<!-- Importado en Simulador multiple desde {A(originalName)}. -->");
        xml.AppendLine("<partsmanagement>");
        var meshes = new List<(string Name, DeviceMesh Mesh)>();
        foreach (var it in items)
        {
            xml.Append($"  <part P_ARTICLE_PARTNR=\"{A(it.Brand)}.{A(it.Reference)}\" P_ARTICLE_MANUFACTURER=\"{A(it.Brand)}\" P_ARTICLE_TYPENR=\"{A(it.Reference)}\"");
            xml.Append($" P_ARTICLE_DESCR1=\"{A(it.Description)}\" P_ARTICLE_WIDTH=\"{it.Width.ToString(inv)}\" P_ARTICLE_HEIGHT=\"{it.Height.ToString(inv)}\" P_ARTICLE_DEPTH=\"{it.Depth.ToString(inv)}\"");
            xml.Append($" P_ARTICLE_POWER_DISSIPATION=\"{it.HeatW.ToString(inv)}\">\n");
            var model = "";
            if (it.Mesh is { } mesh)
            {
                model = $"3D/{meshes.Count + 1}.obj";
                meshes.Add((model, mesh));
            }
            var keys = string.Join(";", it.Keys ?? []);
            xml.AppendLine($"    <simulador kind=\"{it.Kind}\" location=\"{it.Location}\" onRail=\"{(it.OnRail ? "true" : "false")}\" verified=\"{(it.Verified ? "true" : "false")}\" source=\"{A(it.Source)}\" keys=\"{A(keys)}\" model3d=\"{model}\" />");
            xml.AppendLine("  </part>");
        }
        xml.AppendLine("</partsmanagement>");
        var tmp = path + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
        using (var zip = System.IO.Compression.ZipFile.Open(tmp, System.IO.Compression.ZipArchiveMode.Create))
        {
            void Put(string name, string text)
            {
                using var w = new StreamWriter(zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(text);
            }
            Put("items/piezas.xml", xml.ToString());
            foreach (var (name, mesh) in meshes)
            {
                var (obj, mtl) = StepImporter.ToObj(mesh);
                Put(name, obj);
                Put(Path.ChangeExtension(name, ".mtl"), mtl);
            }
        }
        File.Move(tmp, path, overwrite: true);
    }

    private static string Normalize(string key) => key.Replace('\\', '/').TrimStart('/');

    private static string Decode(byte[] data)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        return Encoding.UTF8.GetString(data).TrimStart('﻿');
    }

    /// <summary>Elementos que describen una pieza: los que tienen P_ARTICLE_PARTNR o P_ARTICLE_TYPENR de algún modo.</summary>
    private static IEnumerable<(XElement Element, Dictionary<string, string> Props)> Parts(XDocument xml)
    {
        foreach (var el in xml.Descendants())
        {
            var props = Properties(el);
            if (props.ContainsKey("P_ARTICLE_PARTNR") || props.ContainsKey("P_ARTICLE_TYPENR")) yield return (el, props);
        }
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
            // <property name="P_ARTICLE_X" value="…"/> o <property id="P_ARTICLE_X">…</property>
            var key = (string?)c.Attribute("name") ?? (string?)c.Attribute("id") ?? (string?)c.Attribute("key");
            if (key is not null && key.StartsWith("P_ARTICLE_", StringComparison.OrdinalIgnoreCase))
                p[key] = ((string?)c.Attribute("value") ?? c.Value).Trim();
        }
        return p;
    }

    private static CatalogItem? ToItem((XElement Element, Dictionary<string, string> Props) part, Dictionary<string, byte[]> files,
        Dictionary<string, EplanMacro3D.Model> macros, HashSet<string> used, string fileName, List<string> notes)
    {
        var (el, p) = part;
        var sim = el.Element("simulador");
        var brand = Get(p, "P_ARTICLE_MANUFACTURER");
        var partNr = Get(p, "P_ARTICLE_PARTNR");
        var reference = Get(p, "P_ARTICLE_TYPENR");
        if (reference.Length == 0) reference = Get(p, "P_ARTICLE_ORDERNR");
        if (reference.Length == 0) reference = partNr.Contains('.') ? partNr[(partNr.IndexOf('.') + 1)..] : partNr;
        if (brand.Length == 0) brand = partNr.Contains('.') ? partNr[..partNr.IndexOf('.')] : "Sin marca";
        if (reference.Length == 0) return null;
        var description = Get(p, "P_ARTICLE_DESCR1");
        if (description.Length == 0) description = Get(p, "P_ARTICLE_NOTE");
        double w = Num(p, "P_ARTICLE_WIDTH"), h = Num(p, "P_ARTICLE_HEIGHT"), d = Num(p, "P_ARTICLE_DEPTH");
        var hasSize = w > 0 && h > 0 && d > 0;

        var kind = (string?)sim?.Attribute("kind") is { } k && DeviceLibrary.Get(k).Kind == k ? k : GuessKind(description + " " + reference);
        var model = DeviceLibrary.Get(kind);
        var location = Enum.TryParse<DeviceLocation>((string?)sim?.Attribute("location"), true, out var loc) ? loc
            : Get(p, "P_ARTICLE_MOUNTINGSITE").Contains("puerta", StringComparison.OrdinalIgnoreCase)
              || Get(p, "P_ARTICLE_MOUNTINGSITE").Contains("door", StringComparison.OrdinalIgnoreCase) ? DeviceLocation.Door : model.Location;
        var onRail = bool.TryParse((string?)sim?.Attribute("onRail"), out var r) ? r
            : Get(p, "P_ARTICLE_MOUNTINGSPACE").Contains("DIN", StringComparison.OrdinalIgnoreCase) || model.OnRail;
        if (!hasSize)
        {
            notes.Add($"{brand} {reference}: el paquete no trae medidas; se usan las típicas de «{model.Name}».");
            (w, h, d) = (model.Width, model.Height, model.Depth);
        }
        var heat = Num(p, "P_ARTICLE_POWER_DISSIPATION") is var q && q > 0 ? q : model.HeatW;
        // Medidas de la ficha: las de EPLAN Data Portal vienen del fabricante; en los paquetes del simulador lo dice «verified».
        var verified = hasSize && (!bool.TryParse((string?)sim?.Attribute("verified"), out var v) || v);
        var source = (string?)sim?.Attribute("source") is { Length: > 0 } s ? $"{s} (paquete {fileName})" : $"Paquete {fileName}";
        var keys = ((string?)sim?.Attribute("keys") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Append(partNr).Where(x => x.Length > 0 && !string.Equals(x, reference, StringComparison.OrdinalIgnoreCase)).Distinct().ToArray();

        var mesh = FindMesh((string?)sim?.Attribute("model3d"), reference, files, notes)
                   ?? FindStep(sim, reference, files, notes, location == DeviceLocation.Door || location.IsWall());
        if (mesh is null && FindMacro(p, reference, macros) is { } macroPath)
        {
            mesh = MacroMesh(macros[macroPath], hasSize ? w : 0, hasSize ? h : 0, hasSize ? d : 0, location == DeviceLocation.Door || location.IsWall());
            if (mesh is not null)
            {
                used.Add(macroPath);
                source += $" · modelo 3D de la macro {Path.GetFileName(macroPath)}";
            }
        }
        if (mesh is not null && !hasSize)
            (w, h, d) = StepImporter.Size(mesh, location == DeviceLocation.Door || location.IsWall());
        return new CatalogItem(brand, reference, kind, description.Length > 0 ? description : model.Name, w, h, d, heat, location, onRail,
            verified, source, keys) { Mesh = mesh };
    }

    /// <summary>
    /// Macro 3D de la pieza: la de P_ARTICLE_MACRO (o la del grupo), con la ruta de EPLAN «$(MD_MACROS)\Marca\…\x.ema»
    /// que en el paquete está en items/macro/Marca/…/x.ema. Si no la cita, una macro con la referencia en el nombre.
    /// </summary>
    private static string? FindMacro(Dictionary<string, string> p, string reference, Dictionary<string, EplanMacro3D.Model> macros)
    {
        if (macros.Count == 0) return null;
        foreach (var prop in new[] { "P_ARTICLE_MACRO", "P_ARTICLE_GROUPSYMBOLMACRO" })
        {
            if (!p.TryGetValue(prop, out var raw) || raw.Trim().Length == 0) continue;
            var rel = raw.Trim().Replace('\\', '/');
            if (rel.StartsWith("$(", StringComparison.Ordinal) && rel.IndexOf(')') is var close and > 0) rel = rel[(close + 1)..];
            rel = rel.TrimStart('/');
            var hit = macros.Keys.FirstOrDefault(k => k.EndsWith("/" + rel, StringComparison.OrdinalIgnoreCase) || k.Equals(rel, StringComparison.OrdinalIgnoreCase))
                      ?? macros.Keys.FirstOrDefault(k => string.Equals(Path.GetFileName(k), Path.GetFileName(rel), StringComparison.OrdinalIgnoreCase));
            if (hit is not null) return hit;
        }
        var refKey = new string(reference.Where(char.IsLetterOrDigit).ToArray());
        if (refKey.Length >= 3)
        {
            var byName = macros.Keys.FirstOrDefault(k => new string(Path.GetFileNameWithoutExtension(k).Where(char.IsLetterOrDigit).ToArray())
                .Contains(refKey, StringComparison.OrdinalIgnoreCase));
            if (byName is not null) return byName;
        }
        return macros.Count == 1 ? macros.Keys.First() : null;
    }

    /// <summary>Malla de una macro de EPLAN girada a los ejes del aparato (X ancho, Y hacia fuera, Z arriba).</summary>
    internal static DeviceMesh? MacroMesh(EplanMacro3D.Model m, double width, double height, double depth, bool door)
    {
        var raw = new DeviceMesh();
        foreach (var (a, b, c, col) in m.Triangles) raw.Add(m.Positions[a], m.Positions[b], m.Positions[c], col);
        raw.Seal();
        if (raw.Triangles.Count == 0) return null;
        if (raw.Triangles.Count > StepImporter.MaxTriangles) raw = raw.Simplified(StepImporter.MaxTriangles);
        var (front, up) = EplanMacro3D.Orientation(m, width, height, depth);
        var mesh = StepImporter.Orient(raw, front, up, door);
        return mesh.Triangles.Count > 0 ? mesh : null;
    }

    private static DeviceMesh? FindMesh(string? hint, string reference, Dictionary<string, byte[]> files, List<string> notes)
    {
        var candidates = new List<string>();
        if (hint is { Length: > 0 }) candidates.Add(Normalize(hint));
        var models = files.Keys.Where(k => k.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) || k.EndsWith(".stl", StringComparison.OrdinalIgnoreCase)).ToList();
        var refKey = new string(reference.Where(char.IsLetterOrDigit).ToArray());
        candidates.AddRange(models.Where(k => new string(Path.GetFileNameWithoutExtension(k).Where(char.IsLetterOrDigit).ToArray())
            .Contains(refKey, StringComparison.OrdinalIgnoreCase)));
        if (models.Count == 1) candidates.Add(models[0]);
        foreach (var c in candidates.Distinct())
        {
            if (!files.TryGetValue(c, out var data)) continue;
            try
            {
                DeviceMesh mesh;
                if (c.EndsWith(".stl", StringComparison.OrdinalIgnoreCase)) mesh = DeviceMesh.FromStl(data);
                else
                {
                    var mtlName = Path.ChangeExtension(c, ".mtl");
                    var mtl = files.TryGetValue(mtlName, out var m) ? Encoding.UTF8.GetString(m) : null;
                    mesh = DeviceMesh.FromObj(Encoding.UTF8.GetString(data), mtl);
                }
                if (mesh.Triangles.Count > 0) return mesh;
            }
            catch (Exception ex) { notes.Add($"{c}: no se pudo leer el modelo 3D ({ex.Message})."); }
        }
        return null;
    }

    /// <summary>Paquetes que solo traen el STEP del fabricante: se lee y se gira (con front/up si el paquete los da).</summary>
    private static DeviceMesh? FindStep(XElement? sim, string reference, Dictionary<string, byte[]> files, List<string> notes, bool door)
    {
        var steps = files.Keys.Where(StepImporter.IsStep).ToList();
        if (steps.Count == 0) return null;
        var hint = (string?)sim?.Attribute("step") is { Length: > 0 } h ? Normalize(h) : null;
        var refKey = new string(reference.Where(char.IsLetterOrDigit).ToArray());
        var pick = hint is not null && files.ContainsKey(hint) ? hint
            : steps.FirstOrDefault(k => new string(Path.GetFileNameWithoutExtension(k).Where(char.IsLetterOrDigit).ToArray())
                .Contains(refKey, StringComparison.OrdinalIgnoreCase)) ?? (steps.Count == 1 ? steps[0] : null);
        if (pick is null) return null;
        try
        {
            var c = StepImporter.Prepare(files[pick], Path.GetFileName(pick));
            if ((string?)sim?.Attribute("front") is { } f && StepImporter.Axes.Contains(f)) c.Front = f;
            else c.Front = StepImporter.AutoOrientation(c.Raw, door).Front;
            if ((string?)sim?.Attribute("up") is { } u && StepImporter.Axes.Contains(u)) c.Up = u;
            var mesh = StepImporter.Orient(c.Raw, c.Front, c.Up, door);
            return mesh.Triangles.Count > 0 ? mesh : null;
        }
        catch (Exception ex) { notes.Add($"{pick}: no se pudo leer el STEP ({ex.Message})."); return null; }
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

    private static double Num(Dictionary<string, string> p, string key)
    {
        var s = Get(p, key).Replace(',', '.');
        var digits = new string(s.TakeWhile(ch => char.IsDigit(ch) || ch is '.' or '-').ToArray());
        return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    /// <summary>Tipo genérico a partir de la descripción (cuando el paquete no lo dice).</summary>
    public static string GuessKind(string text)
    {
        var t = text.ToLowerInvariant();
        (string Kind, string[] Words)[] rules =
        [
            ("filtro_salida", ["outlet filter", "exhaust filter", "austrittsfilter", "filtro de salida", "rejilla de salida", "pfa "]),
            ("ventilador", ["filterfan", "filter fan", "fan-and-filter", "fan and filter", "filterlüfter", "lüfter", "ventilador", "toptherm", "sk 32"]),
            ("rejilla", ["louver", "louvre", "lüftungsgitter", "rejilla"]),
            ("prensaestopas", ["cable gland", "kabelverschraubung", "prensaestopas", "skintop", "blueglobe", "gland"]),
            ("seta", ["emergencia", "emergency", "e-stop", "mushroom"]),
            ("piloto", ["piloto", "pilot", "indicator light", "señalización"]),
            ("selector", ["selector"]),
            ("pulsador", ["pulsador", "push button", "pushbutton"]),
            ("diferencial", ["diferencial", "rcd", "rccb"]),
            ("magnetotermico", ["magnetotérmico", "interruptor automático", "circuit breaker", "mcb", "breaker"]),
            ("guardamotor", ["guardamotor", "motor protect"]),
            ("contactor", ["contactor"]),
            ("rele_termico", ["térmico", "overload"]),
            ("temporizador", ["temporiz", "timer", "timing"]),
            ("rele", ["relé", "rele", "relay"]),
            ("fuente", ["fuente", "power supply", "alimentación"]),
            ("variador", ["variador", "drive", "inverter"]),
            ("fusible", ["fusible", "fuse"]),
            ("regleta", ["borne", "terminal block"]),
            ("barra_pe", ["tierra", "ground", "busbar"]),
            ("instrumento", ["indicador", "medidor", "meter"]),
            ("controlador", ["hmi", "pantalla", "display", "panel pc", "monitor"]),
            ("plc", ["plc", "controlador", "controller", "e/s", "i/o", "módulo", "module"]),
        ];
        foreach (var (kind, words) in rules)
            if (words.Any(w => t.Contains(w))) return kind;
        return "aparato";
    }
}
