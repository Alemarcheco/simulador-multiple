using System.IO.Compression;
using System.Runtime.InteropServices;

namespace Simulador.Tableros.Import;

/// <summary>
/// Vigila la carpeta de descargas y avisa cuando termina de bajar un modelo 3D (.stp, .step, .edz, .ema o un .zip que
/// los traiga), para importarlo a la librería sin que el usuario tenga que buscarlo. Los navegadores descargan a un
/// archivo temporal (.crdownload, .part, .tmp) y al acabar lo renombran: se espera a que el archivo final exista, deje
/// de crecer y se pueda abrir. Cada archivo se avisa una sola vez.
/// </summary>
public sealed class DownloadWatcher : IDisposable
{
    public static readonly string[] Extensions = [".stp", ".step", ".edz", ".ema", ".zip"];

    /// <summary>Lo que dejan los navegadores mientras la descarga sigue en curso.</summary>
    private static readonly string[] PartialExtensions = [".crdownload", ".part", ".partial", ".download", ".tmp", ".opdownload"];

    private readonly object _lock = new();
    private readonly Dictionary<string, (long Size, int Stable)> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _fsw;
    private Timer? _timer;

    /// <summary>Carpeta vigilada (null si está parada).</summary>
    public string? Folder { get; private set; }

    public bool IsRunning => _fsw is not null;

    /// <summary>Marca del último portal que se abrió: se propone al importar modelos STEP que no la digan.</summary>
    public string? BrandHint { get; set; }

    /// <summary>Un archivo terminó de descargarse y se puede importar (se llama desde otro hilo).</summary>
    public event Action<string>? FileReady;

    /// <summary>Un archivo descargado que no es un modelo 3D (p. ej. un .zip con PDF): se informa y no se importa.</summary>
    public event Action<string, string>? FileIgnored;

    /// <summary>Carpeta «Descargas» del usuario (la de Windows aunque la haya movido a otro disco).</summary>
    public static string DefaultFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                var id = new Guid("374DE290-123F-4565-9164-39C4925E467B"); // FOLDERID_Downloads
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) == 0 && p != IntPtr.Zero)
                {
                    var path = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    if (!string.IsNullOrEmpty(path)) return path;
                }
            }
            catch { /* se usa la de siempre */ }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid rfid, uint flags, IntPtr token, out IntPtr path);

    /// <summary>¿Puede ser un modelo 3D por su nombre? (no mira el contenido).</summary>
    public static bool IsCandidate(string path)
    {
        var name = Path.GetFileName(path);
        if (name.StartsWith("~$", StringComparison.Ordinal) || name.StartsWith('.')) return false;
        if (PartialExtensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase))) return false;
        return Extensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Un .zip se importa solo si trae modelos 3D o datos de pieza (STEP, EDZ, EPLAN o un zip dentro); devuelve el
    /// motivo si no. Los demás tipos siempre valen.
    /// </summary>
    public static string? WhyNotImport(string path)
    {
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            string[] useful = [".stp", ".step", ".edz", ".ema", ".xml", ".zip"];
            return zip.Entries.Any(e => useful.Any(x => e.FullName.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
                ? null
                : "el .zip no trae modelos STEP ni datos de pieza";
        }
        catch (InvalidDataException) { return "no es un .zip válido"; }
    }

    /// <summary>Empieza a vigilar la carpeta (la de descargas si no se dice otra).</summary>
    public void Start(string? folder = null, int pollMs = 1000)
    {
        Stop();
        folder ??= DefaultFolder();
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException($"No existe la carpeta {folder}");
        Folder = folder;
        // Lo que ya estaba en la carpeta no se importa: solo lo que se descargue a partir de ahora.
        lock (_lock)
            foreach (var f in Directory.EnumerateFiles(folder))
                if (IsCandidate(f)) _seen.Add(Key(f));
        _fsw = new FileSystemWatcher(folder)
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            IncludeSubdirectories = false,
            InternalBufferSize = 64 * 1024,
        };
        _fsw.Created += (_, e) => Notify(e.FullPath);
        _fsw.Changed += (_, e) => Notify(e.FullPath);
        _fsw.Renamed += (_, e) => Notify(e.FullPath);
        _fsw.EnableRaisingEvents = true;
        _timer = new Timer(_ => CheckPending(), null, pollMs, pollMs);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        if (_fsw is not null)
        {
            _fsw.EnableRaisingEvents = false;
            _fsw.Dispose();
            _fsw = null;
        }
        lock (_lock) _pending.Clear();
        Folder = null;
    }

    public void Dispose() => Stop();

    /// <summary>Apunta un archivo que apareció o cambió; se avisará cuando deje de crecer.</summary>
    public void Notify(string path)
    {
        if (!IsCandidate(path)) return;
        lock (_lock)
        {
            if (_seen.Contains(Key(path))) return;
            _pending[path] = (-1, 0);
        }
    }

    /// <summary>Revisa los pendientes: avisa de los que ya terminaron (mismo tamaño dos veces seguidas y se pueden abrir).</summary>
    public void CheckPending()
    {
        List<string> ready = [];
        lock (_lock)
        {
            foreach (var (path, (size, stable)) in _pending.ToList())
            {
                long now;
                try
                {
                    var fi = new FileInfo(path);
                    if (!fi.Exists) { _pending.Remove(path); continue; }
                    now = fi.Length;
                }
                catch { continue; }
                if (now <= 0 || now != size) { _pending[path] = (now, 0); continue; }
                if (stable + 1 < 2) { _pending[path] = (now, stable + 1); continue; }
                if (!CanOpen(path)) continue;
                _pending.Remove(path);
                var key = Key(path);
                if (_seen.Add(key)) ready.Add(path);
            }
        }
        foreach (var path in ready)
        {
            string? why;
            try { why = WhyNotImport(path); }
            catch (Exception ex) { why = ex.Message; }
            if (why is null) FileReady?.Invoke(path);
            else FileIgnored?.Invoke(path, why);
        }
    }

    /// <summary>Modelos 3D descargados en las últimas horas (para «Importar lo descargado hoy»).</summary>
    public static List<string> Recent(string folder, TimeSpan window)
    {
        if (!Directory.Exists(folder)) return [];
        var since = DateTime.Now - window;
        return Directory.EnumerateFiles(folder)
            .Where(IsCandidate)
            .Where(f => File.GetLastWriteTime(f) >= since || File.GetCreationTime(f) >= since)
            .Where(f => { try { return WhyNotImport(f) is null; } catch { return false; } })
            .OrderBy(File.GetLastWriteTime)
            .ToList();
    }

    /// <summary>Marca un archivo como ya importado (para no avisarlo otra vez).</summary>
    public void MarkSeen(string path)
    {
        lock (_lock) _seen.Add(Key(path));
    }

    private static string Key(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return $"{fi.FullName}|{fi.Length}";
        }
        catch { return path; }
    }

    private static bool CanOpen(string path)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return true;
        }
        catch { return false; }
    }
}
