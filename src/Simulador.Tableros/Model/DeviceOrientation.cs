using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Simulador.Tableros.Model;

/// <summary>
/// Giro del modelo 3D de un aparato (<see cref="PanelDevice.RotX"/>, RotY, RotZ). Muchos modelos de fabricante vienen
/// con otra cara contra la placa (el frente mirando arriba, de lado…): con el giro se elige qué cara va contra la
/// superficie de montaje. También recuerda el giro por referencia para que los siguientes salgan ya bien.
/// </summary>
public static class DeviceOrientation
{
    /// <summary>Malla girada y apoyada: X desde 0, Z desde 0 y la cara de atrás (Y mínima) donde estaba la del modelo.</summary>
    public static DeviceMesh Rotate(DeviceMesh mesh, double rx, double ry, double rz)
    {
        var key = (Math.Round(rx, 2), Math.Round(ry, 2), Math.Round(rz, 2));
        var perMesh = Cache.GetOrCreateValue(mesh);
        lock (perMesh)
        {
            if (perMesh.TryGetValue(key, out var hit)) return hit;
            var q = Matrix(rx, ry, rz);
            var center = (mesh.Min + mesh.Max) / 2;
            var rotated = new DeviceMesh();
            foreach (var (a, b, c, col) in mesh.Triangles)
                rotated.Add(Vector3.Transform(a - center, q), Vector3.Transform(b - center, q), Vector3.Transform(c - center, q), col);
            rotated.Seal();
            // Apoyado: empieza en X = 0 y Z = 0, y por detrás donde empezaba el modelo sin girar (la placa o la puerta).
            var shift = new Vector3(-rotated.Min.X, mesh.Min.Y - rotated.Min.Y, -rotated.Min.Z);
            var placed = new DeviceMesh();
            foreach (var (a, b, c, col) in rotated.Triangles) placed.Add(a + shift, b + shift, c + shift, col);
            placed.Seal();
            perMesh[key] = placed;
            return placed;
        }
    }

    private static readonly ConditionalWeakTable<DeviceMesh, Dictionary<(double, double, double), DeviceMesh>> Cache = new();

    /// <summary>Giro alrededor de X, luego Y, luego Z (en ejes fijos), en grados.</summary>
    public static Matrix4x4 Matrix(double rx, double ry, double rz) =>
        Matrix4x4.CreateRotationX((float)(rx * Math.PI / 180))
        * Matrix4x4.CreateRotationY((float)(ry * Math.PI / 180))
        * Matrix4x4.CreateRotationZ((float)(rz * Math.PI / 180));

    /// <summary>Lleva un ángulo a −180…180 (y 90,0000001 a 90).</summary>
    public static double Normalize(double deg)
    {
        deg = Math.Round(deg, 3) % 360;
        if (deg > 180) deg -= 360;
        if (deg <= -180) deg += 360;
        return deg;
    }

    /// <summary>
    /// Modelo 3D completo del aparato (librería de fabricante, .edz, STEP o escaneo); null si se dibuja con las
    /// formas genéricas de su tipo, que ya salen bien colocadas.
    /// </summary>
    public static DeviceMesh? BaseMesh(PanelDevice d) => ManufacturerCatalog.Find(d.Reference)?.Mesh;

    /// <summary>true si el aparato tiene un modelo 3D que se puede girar.</summary>
    public static bool CanRotate(PanelDevice d) => BaseMesh(d) is { Triangles.Count: > 0 };

    /// <summary>
    /// Cambia el giro y ajusta ancho, alto y fondo a la medida del modelo girado (con la escala que tenía), para que
    /// en la placa ocupe lo que ocupa de verdad.
    /// </summary>
    public static void Set(PanelDevice d, double rx, double ry, double rz)
    {
        rx = Normalize(rx); ry = Normalize(ry); rz = Normalize(rz);
        if (BaseMesh(d) is not { Triangles.Count: > 0 } mesh)
        {
            d.RotX = rx; d.RotY = ry; d.RotZ = rz;
            return;
        }
        var before = d.IsRotated ? Rotate(mesh, d.RotX, d.RotY, d.RotZ) : mesh;
        // Escala que llevaba el modelo (la ficha puede dar medidas un poco distintas de las de la malla).
        double s = Scale(d, before);
        d.RotX = rx; d.RotY = ry; d.RotZ = rz;
        var after = d.IsRotated ? Rotate(mesh, rx, ry, rz) : mesh;
        if (!d.IsRotated && ManufacturerCatalog.Find(d.Reference) is { } item)
        {
            // De vuelta a como viene: las medidas de la ficha.
            d.Width = item.Width; d.Height = item.Height; d.Depth = item.Depth;
            return;
        }
        d.Width = Math.Round(Math.Max(1, after.Size.X * s), 1);
        d.Height = Math.Round(Math.Max(1, after.Size.Z * s), 1);
        d.Depth = Math.Round(Math.Max(1, after.Size.Y * s), 1);
    }

    private static double Scale(PanelDevice d, DeviceMesh shown)
    {
        var sizes = new[] { (d.Width, (double)shown.Size.X), (d.Height, (double)shown.Size.Z) }.Where(p => p.Item2 > 1e-3).ToList();
        if (sizes.Count == 0) return 1;
        var s = sizes.Average(p => p.Item1 / p.Item2);
        return s is > 0.05 and < 20 ? s : 1;
    }

    /// <summary>Suma un giro en un eje (p. ej. +90° en X), manteniendo los otros.</summary>
    public static void Turn(PanelDevice d, char axis, double deg)
    {
        switch (axis)
        {
            case 'X': Set(d, d.RotX + deg, d.RotY, d.RotZ); break;
            case 'Y': Set(d, d.RotX, d.RotY + deg, d.RotZ); break;
            default: Set(d, d.RotX, d.RotY, d.RotZ + deg); break;
        }
    }

    // ---------- Giro recordado por referencia ----------

    private static Dictionary<string, double[]>? _saved;
    private static readonly object SavedLock = new();

    /// <summary>Archivo donde se guardan los giros por referencia (en la carpeta del usuario).</summary>
    public static string StorePath
    {
        get => _storePath;
        set { lock (SavedLock) { _storePath = value; _saved = null; } }
    }

    private static string _storePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SimuladorMultiple", "orientaciones-3d.json");

    private static Dictionary<string, double[]> Saved()
    {
        lock (SavedLock)
        {
            if (_saved is not null) return _saved;
            try
            {
                _saved = File.Exists(StorePath)
                    ? JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(StorePath)) ?? []
                    : [];
            }
            catch { _saved = []; }
            _saved = new Dictionary<string, double[]>(_saved, StringComparer.OrdinalIgnoreCase);
            return _saved;
        }
    }

    /// <summary>Giro guardado para una referencia (null si no hay).</summary>
    public static (double X, double Y, double Z)? Remembered(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return null;
        var s = Saved();
        lock (SavedLock)
            return s.TryGetValue(reference.Trim(), out var r) && r.Length == 3 ? (r[0], r[1], r[2]) : null;
    }

    /// <summary>Recuerda el giro del aparato para su referencia (o lo olvida si está sin girar).</summary>
    public static void Remember(PanelDevice d)
    {
        if (string.IsNullOrWhiteSpace(d.Reference)) return;
        var s = Saved();
        lock (SavedLock)
        {
            if (d.IsRotated) s[d.Reference.Trim()] = [d.RotX, d.RotY, d.RotZ];
            else s.Remove(d.Reference.Trim());
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
                File.WriteAllText(StorePath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { /* sin permiso de escritura: se recuerda solo en esta sesión */ }
        }
    }

    /// <summary>Si la referencia tiene un giro recordado, se lo pone al aparato recién creado o cambiado.</summary>
    public static void ApplyRemembered(PanelDevice d)
    {
        d.RotX = d.RotY = d.RotZ = 0;
        if (Remembered(d.Reference) is { } r) Set(d, r.X, r.Y, r.Z);
    }
}
