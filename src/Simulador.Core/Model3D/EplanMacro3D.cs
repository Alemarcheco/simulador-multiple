using System.Globalization;
using System.Numerics;
using System.Text;
using System.Xml;

namespace Simulador.Core.Model3D;

/// <summary>
/// Lee el modelo 3D de una macro de EPLAN (.ema). Aunque EPLAN no publica el formato, las macros de EPLAN Data Portal
/// son XML: los aparatos con 3D guardan su malla en objetos «UnitedMesh», como texto dentro de un &lt;Stream&gt;:
/// <c>#,1,1{…}nº,nºVértices,x/y/z,x/y/z,…</c> y después, por cada cara, <c>…,color,*,nºTriángulos,v,n,v,n,v,n,…</c>
/// (índice de vértice e índice de normal, alternados). El color es un COLORREF de Windows (0x00BBGGRR).
/// En la macro, la placa de montaje es el plano XY y Z sale hacia quien mira (el frente del aparato está en +Z).
/// Las macros que solo traen el símbolo 2D (sin «UnitedMesh») no tienen modelo 3D.
/// </summary>
public static class EplanMacro3D
{
    public const string Extension = ".ema";

    public static bool IsMacro(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Malla de la macro: posiciones en mm (ejes de EPLAN) y triángulos con su color (0xAARRGGBB).</summary>
    public sealed class Model
    {
        public List<Vector3> Positions { get; } = [];
        public List<(int A, int B, int C, uint Color)> Triangles { get; } = [];
        public string Name { get; set; } = "";

        public (Vector3 Min, Vector3 Max) Bounds()
        {
            if (Positions.Count == 0) return (Vector3.Zero, Vector3.Zero);
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            foreach (var t in Triangles)
                foreach (var i in new[] { t.A, t.B, t.C })
                {
                    min = Vector3.Min(min, Positions[i]);
                    max = Vector3.Max(max, Positions[i]);
                }
            return (min, max);
        }
    }

    /// <summary>Comprobación rápida (sin leer el XML): ¿trae la macro una malla 3D?</summary>
    public static bool HasMesh(byte[] data)
    {
        var marker = "UnitedMesh"u8;
        return data.AsSpan().IndexOf(marker) >= 0 || data.AsSpan().IndexOf(Encoding.Unicode.GetBytes("UnitedMesh")) >= 0;
    }

    /// <summary>Lee la malla de la macro (todas las mallas de la primera variante que tenga 3D). null si no trae 3D.</summary>
    public static Model? Read(byte[] data)
    {
        if (!HasMesh(data)) return null;
        using var ms = new MemoryStream(data);
        return Read(ms);
    }

    public static Model? Read(Stream stream)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, IgnoreComments = true, IgnoreWhitespace = true };
        using var xr = XmlReader.Create(stream, settings);
        var model = new Model();
        // Objetos con malla: id, variante de la macro y texto de la malla.
        var meshes = new List<(string Id, int Variant, string Text)>();
        var stack = new Stack<(string Id, bool IsMesh)>();
        var variant = -1;
        string? macroName = null;
        var more = xr.Read();
        for (; more; more = xr.Read())
        {
            if (xr.NodeType == XmlNodeType.EndElement)
            {
                if (stack.Count > 0) stack.Pop();
                continue;
            }
            if (xr.NodeType != XmlNodeType.Element) continue;
            var name = xr.LocalName;
            var empty = xr.IsEmptyElement;
            if (name == "EplanPxfRoot") macroName ??= xr.GetAttribute("Name");
            if (name == "MacroVariant") variant++;
            if (name == "Stream")
            {
                if (empty) continue;
                var owner = stack.Count > 0 ? stack.Peek() : default;
                // Se lee hasta su cierre, sin pasar a la etiqueta siguiente (si no, el bucle se la saltaría).
                var text = new StringBuilder();
                while (xr.Read() && xr.NodeType != XmlNodeType.EndElement)
                    if (xr.NodeType is XmlNodeType.Text or XmlNodeType.CDATA) text.Append(xr.Value);
                if (owner.IsMesh && text.Length > 0) meshes.Add((owner.Id, Math.Max(0, variant), text.ToString()));
                continue;
            }
            var id = xr.GetAttribute("A1") ?? "";
            var isMesh = xr.GetAttribute("A63") == "UnitedMesh";
            if (!empty) stack.Push((id, isMesh));
        }
        meshes.RemoveAll(m => !m.Text.Contains('*'));
        if (meshes.Count == 0) return null;
        model.Name = macroName ?? "";
        var firstVariant = meshes.Min(m => m.Variant);
        foreach (var (_, _, text) in meshes.Where(m => m.Variant == firstVariant)) ParseMesh(text, model);
        return model.Triangles.Count > 0 ? model : null;
    }

    /// <summary>Añade a <paramref name="model"/> la malla escrita en el texto de un &lt;Stream&gt;.</summary>
    public static void ParseMesh(string text, Model model)
    {
        var toks = text.Split(new[] { ',', '{', '}', '>' }, StringSplitOptions.RemoveEmptyEntries);
        var first = Array.FindIndex(toks, t => t.Contains('/'));
        if (first < 1 || !int.TryParse(toks[first - 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n <= 0) return;
        if (first + n > toks.Length) return;
        var baseIndex = model.Positions.Count;
        for (var i = 0; i < n; i++)
        {
            var p = toks[first + i].Split('/');
            if (p.Length != 3) return;
            model.Positions.Add(new Vector3(F(p[0]), F(p[1]), F(p[2])));
        }
        for (var k = first + n; k < toks.Length; k++)
        {
            if (toks[k] != "*" || k + 1 >= toks.Length) continue;
            var color = k > 0 && uint.TryParse(toks[k - 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var cref) ? FromColorRef(cref) : 0xFFB9C0C7u;
            if (!int.TryParse(toks[k + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) || count <= 0) continue;
            if (k + 2 + 6L * count > toks.Length) break;
            for (var j = 0; j < count; j++)
            {
                var o = k + 2 + 6 * j;
                if (!int.TryParse(toks[o], out var a) || !int.TryParse(toks[o + 2], out var b) || !int.TryParse(toks[o + 4], out var c)) continue;
                if ((uint)a >= n || (uint)b >= n || (uint)c >= n || a == b || b == c || a == c) continue;
                model.Triangles.Add((baseIndex + a, baseIndex + b, baseIndex + c, color));
            }
            k += 1 + 6 * count;
        }
    }

    /// <summary>
    /// Frente y arriba de la malla en los ejes de la macro («+Z», «+X»…). Con las medidas de la ficha
    /// (P_ARTICLE_WIDTH/HEIGHT/DEPTH) se busca qué eje de la malla es el ancho, el alto y el fondo; sin ellas, el fondo
    /// es Z (en EPLAN la placa de montaje es el plano XY) y arriba el más largo de X e Y. El frente es el lado del
    /// fondo que no es plano (la espalda apoya en el carril o la placa); en Z, +Z.
    /// </summary>
    public static (string Front, string Up) Orientation(Model m, double width = 0, double height = 0, double depth = 0)
    {
        var (min, max) = m.Bounds();
        var size = max - min;
        float S(int k) => k == 0 ? size.X : k == 1 ? size.Y : size.Z;
        int depthAxis = 2, upAxis = size.X > size.Y * 1.05f ? 0 : 1;
        if (width > 0 && height > 0 && depth > 0)
        {
            var best = double.MaxValue;
            int[][] perms = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
            foreach (var p in perms) // p = ejes de (ancho, alto, fondo)
            {
                var err = Math.Abs(S(p[0]) - width) / width + Math.Abs(S(p[1]) - height) / height + Math.Abs(S(p[2]) - depth) / depth;
                // Ante la duda, el fondo en Z (lo normal en EPLAN).
                if (p[2] != 2) err += 0.05;
                if (err < best) { best = err; upAxis = p[1]; depthAxis = p[2]; }
            }
        }
        var frontPositive = depthAxis == 2 || BackIsAtMin(m, depthAxis, min, max);
        string Name(int k, bool pos) => (pos ? "+" : "-") + "XYZ"[k];
        return (Name(depthAxis, frontPositive), Name(upAxis, true));
    }

    /// <summary>¿Está la espalda (el lado con más superficie plana) en el mínimo del eje?</summary>
    private static bool BackIsAtMin(Model m, int axis, Vector3 min, Vector3 max)
    {
        float C(Vector3 v) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
        float lo = C(min), hi = C(max), tol = Math.Max(0.5f, (hi - lo) * 0.01f);
        double atMin = 0, atMax = 0;
        foreach (var (a, b, c, _) in m.Triangles)
        {
            Vector3 pa = m.Positions[a], pb = m.Positions[b], pc = m.Positions[c];
            var n = Vector3.Cross(pb - pa, pc - pa);
            var len = n.Length();
            if (len <= 0 || Math.Abs(C(n)) < 0.95f * len) continue;
            var cen = C((pa + pb + pc) / 3);
            if (cen - lo < tol) atMin += len / 2;
            else if (hi - cen < tol) atMax += len / 2;
        }
        return atMin >= atMax;
    }

    /// <summary>Dirección de un eje escrito como «+X», «-Z»…</summary>
    public static Vector3 Dir(string axis)
    {
        var s = axis.StartsWith('-') ? -1f : 1f;
        return char.ToUpperInvariant(axis[^1]) switch { 'X' => new Vector3(s, 0, 0), 'Y' => new Vector3(0, s, 0), _ => new Vector3(0, 0, s) };
    }

    private static float F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f;

    /// <summary>COLORREF (0x00BBGGRR) → 0xFFRRGGBB.</summary>
    private static uint FromColorRef(uint c) => 0xFF000000u | ((c & 0xFF) << 16) | (c & 0xFF00) | ((c >> 16) & 0xFF);
}
