namespace Simulador.Core.Editing;

/// <summary>
/// Algo colocado en un editor (aparato, canaleta, carril, símbolo, muro…) que se puede bloquear con clic derecho
/// para que no se mueva o no cambie de tamaño sin querer. El bloqueo se guarda en el archivo con el objeto.
/// </summary>
public interface ILockable
{
    /// <summary>No se puede mover (arrastrar, flechas, X/Y en Propiedades) ni girar.</summary>
    bool LockPosition { get; set; }

    /// <summary>No se puede cambiar su tamaño (ancho, alto, largo…).</summary>
    bool LockSize { get; set; }
}

/// <summary>Órdenes del menú de clic derecho.</summary>
public enum LockCommand
{
    /// <summary>Activa o quita el bloqueo de la posición.</summary>
    TogglePosition,
    /// <summary>Activa o quita el bloqueo del tamaño.</summary>
    ToggleSize,
    /// <summary>Bloquea posición y tamaño.</summary>
    LockAll,
    /// <summary>Quita los dos bloqueos.</summary>
    UnlockAll,
}

public static class ObjectLock
{
    public static bool IsLocked(this ILockable o) => o.LockPosition || o.LockSize;

    /// <summary>Aplica la orden a todos los objetos (la selección). Devuelve el texto para deshacer y la barra de estado.</summary>
    public static string Apply(IReadOnlyCollection<ILockable> items, LockCommand command)
    {
        if (items.Count == 0) return "";
        switch (command)
        {
            case LockCommand.TogglePosition:
            {
                var on = !items.All(i => i.LockPosition);
                foreach (var i in items) i.LockPosition = on;
                return on ? "Bloquear posición" : "Desbloquear posición";
            }
            case LockCommand.ToggleSize:
            {
                var on = !items.All(i => i.LockSize);
                foreach (var i in items) i.LockSize = on;
                return on ? "Bloquear tamaño" : "Desbloquear tamaño";
            }
            case LockCommand.LockAll:
                foreach (var i in items) i.LockPosition = i.LockSize = true;
                return "Bloquear todo";
            default:
                foreach (var i in items) i.LockPosition = i.LockSize = false;
                return "Desbloquear";
        }
    }

    public static string Apply(ILockable item, LockCommand command) => Apply([item], command);

    /// <summary>Texto corto para la barra de estado al intentar mover o cambiar algo bloqueado.</summary>
    public static string Describe(ILockable o, string name) => (o.LockPosition, o.LockSize) switch
    {
        (true, true) => $"{name} está bloqueado: no se mueve ni cambia de tamaño. Clic derecho › Desbloquear para cambiarlo.",
        (true, false) => $"{name} tiene la posición bloqueada: no se mueve. Clic derecho › Bloquear posición para soltarlo.",
        (false, true) => $"{name} tiene el tamaño bloqueado. Clic derecho › Bloquear tamaño para soltarlo.",
        _ => "",
    };
}

/// <summary>
/// Copia de lo bloqueado antes de una operación automática (redistribuir, ordenar…) para devolverlo a su sitio y
/// a su tamaño después.
/// </summary>
public sealed class LockSnapshot<T> where T : class, ILockable
{
    private readonly List<(T Item, Action Restore)> _saved = [];

    /// <param name="capture">Guarda lo que hay que devolver: recibe el objeto y devuelve la acción que lo restaura.</param>
    public LockSnapshot(IEnumerable<T> items, Func<T, Action> capture)
    {
        foreach (var i in items)
            if (i.IsLocked()) _saved.Add((i, capture(i)));
    }

    public int Count => _saved.Count;
    public IEnumerable<T> Items => _saved.Select(s => s.Item);

    public void Restore()
    {
        foreach (var (_, restore) in _saved) restore();
    }
}
