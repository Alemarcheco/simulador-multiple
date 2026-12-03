namespace Simulador.Core.Modules;

/// <summary>Nombres de los menús de la barra superior, en el orden en que aparecen.</summary>
public static class MenuNames
{
    public const string File = "Archivo";
    public const string Edit = "Editar";
    public const string View = "Ver";
    public const string Tools = "Herramientas";

    public static readonly IReadOnlyList<string> Order = [File, Edit, View, Tools];
}

/// <summary>
/// Una orden de la barra de menús superior (Archivo, Editar, Ver…). Los simuladores ponen ahí lo que se usa
/// poco (Nuevo, Abrir, Guardar, Ejemplos, Exportar, Deshacer…) para dejar la barra de herramientas libre.
/// Sin dependencia de interfaz gráfica: la ventana principal construye el menú real.
/// </summary>
/// <param name="Header">Texto de la orden, p. ej. "Guardar como…".</param>
/// <param name="Run">Qué hace al pulsarla (nulo si sólo abre un submenú).</param>
public sealed record MenuCommand(string Header, Action? Run = null)
{
    /// <summary>Menú donde aparece (ver <see cref="MenuNames"/>). Por defecto, Archivo.</summary>
    public string Menu { get; init; } = MenuNames.File;

    /// <summary>Atajo de teclado que se muestra a la derecha, p. ej. "Ctrl+S" (sólo informativo).</summary>
    public string? Shortcut { get; init; }

    /// <summary>Explicación al pasar el ratón.</summary>
    public string? ToolTip { get; init; }

    /// <summary>Submenú (p. ej. la lista de ejemplos).</summary>
    public IReadOnlyList<MenuCommand>? Items { get; init; }

    /// <summary>Dibuja una línea de separación antes de esta orden.</summary>
    public bool SeparatorBefore { get; init; }

    /// <summary>Si devuelve false, la orden aparece desactivada.</summary>
    public Func<bool>? IsEnabled { get; init; }

    /// <summary>
    /// Botón de la barra de accesos rápidos (Nuevo, Abrir, Guardar, Copiar…) que hace esta misma orden.
    /// Si no se pone atajo, se usa el habitual de Windows (Ctrl+S, Ctrl+C…) y funciona en toda la pestaña.
    /// </summary>
    public QuickAction Quick { get; init; }

    /// <summary>Atajo que se muestra: el propio o, si no tiene, el habitual de su botón de acceso rápido.</summary>
    public string? EffectiveShortcut => Shortcut ?? QuickActions.Shortcut(Quick);

    /// <summary>Crea un submenú con las entradas dadas.</summary>
    public static MenuCommand Submenu(string header, IEnumerable<MenuCommand> items, string menu = MenuNames.File) =>
        new(header) { Items = items.ToList(), Menu = menu };
}

/// <summary>Botones de la barra de accesos rápidos, en el orden en que aparecen.</summary>
public enum QuickAction
{
    None,
    New,
    Open,
    Save,
    SaveAs,
    Undo,
    Redo,
    Cut,
    Copy,
    Paste,
    Delete,
}

/// <summary>Nombre, explicación y atajo de teclado de cada botón de acceso rápido.</summary>
public static class QuickActions
{
    public static readonly IReadOnlyList<QuickAction> All =
    [
        QuickAction.New, QuickAction.Open, QuickAction.Save, QuickAction.SaveAs,
        QuickAction.Undo, QuickAction.Redo,
        QuickAction.Cut, QuickAction.Copy, QuickAction.Paste, QuickAction.Delete,
    ];

    /// <summary>El atajo habitual de Windows para esa acción.</summary>
    public static string? Shortcut(QuickAction action) => action switch
    {
        QuickAction.New => "Ctrl+N",
        QuickAction.Open => "Ctrl+O",
        QuickAction.Save => "Ctrl+S",
        QuickAction.SaveAs => "Ctrl+Shift+S",
        QuickAction.Undo => "Ctrl+Z",
        QuickAction.Redo => "Ctrl+Y",
        QuickAction.Cut => "Ctrl+X",
        QuickAction.Copy => "Ctrl+C",
        QuickAction.Paste => "Ctrl+V",
        QuickAction.Delete => "Supr",
        _ => null,
    };

    public static string Name(QuickAction action) => action switch
    {
        QuickAction.New => "Nuevo",
        QuickAction.Open => "Abrir",
        QuickAction.Save => "Guardar",
        QuickAction.SaveAs => "Guardar como",
        QuickAction.Undo => "Deshacer",
        QuickAction.Redo => "Rehacer",
        QuickAction.Cut => "Cortar",
        QuickAction.Copy => "Copiar",
        QuickAction.Paste => "Pegar",
        QuickAction.Delete => "Borrar",
        _ => "",
    };

    public static string Description(QuickAction action) => action switch
    {
        QuickAction.New => "Empieza un trabajo vacío en esta pestaña",
        QuickAction.Open => "Abre un archivo guardado",
        QuickAction.Save => "Guarda los cambios en el mismo archivo",
        QuickAction.SaveAs => "Guarda una copia con otro nombre o en otra carpeta",
        QuickAction.Undo => "Vuelve atrás el último cambio",
        QuickAction.Redo => "Vuelve a hacer lo que se deshizo",
        QuickAction.Cut => "Quita lo seleccionado y lo guarda para pegarlo",
        QuickAction.Copy => "Guarda una copia de lo seleccionado para pegarla",
        QuickAction.Paste => "Pone lo último que se copió o cortó",
        QuickAction.Delete => "Borra lo seleccionado",
        _ => "",
    };
}

/// <summary>
/// Lo implementa una vista (control) de un simulador que aporta órdenes a la barra de menús.
/// La ventana principal pregunta a las vistas que estén a la vista en la pestaña activa cada vez
/// que se abre un menú, así que una vista con sub-pestañas (Esquemático, PCB…) muestra sólo las suyas.
/// </summary>
public interface IMenuSource
{
    IEnumerable<MenuCommand> GetMenuCommands();
}
