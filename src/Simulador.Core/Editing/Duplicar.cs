using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Simulador.Core.Editing;

/// <summary>
/// Ayudas comunes para Copiar/Pegar y para Ctrl + arrastrar (dejar una copia) en todos los editores.
/// </summary>
public static class Duplicar
{
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = false };

    /// <summary>
    /// Copia independiente de un elemento (por JSON: lo mismo que se guarda en el archivo). Si tiene una propiedad
    /// <c>Id</c> de tipo Guid, la copia recibe uno nuevo para que no se confunda con el original.
    /// </summary>
    public static T Clonar<T>(T item) where T : class
    {
        var copy = (T)JsonSerializer.Deserialize(JsonSerializer.Serialize(item, item.GetType(), Options), item.GetType(), Options)!;
        if (item.GetType().GetProperty("Id", BindingFlags.Public | BindingFlags.Instance) is { CanWrite: true } id && id.PropertyType == typeof(Guid))
            id.SetValue(copy, Guid.NewGuid());
        return copy;
    }

    /// <summary>
    /// Siguiente nombre libre con el mismo prefijo: "KM1" → "KM2" (o el primero que no exista), "S" → "S1".
    /// Respeta separadores habituales ("-KM1" → "-KM2", "B_3" → "B_4").
    /// </summary>
    public static string SiguienteNombre(string nombre, Func<string, bool> existe)
    {
        var m = Regex.Match(nombre ?? "", @"^(.*?)(\d+)$");
        string prefijo = m.Success ? m.Groups[1].Value : nombre ?? "";
        int n = m.Success && int.TryParse(m.Groups[2].Value, out var k) ? k + 1 : 1;
        for (; n < 100000; n++)
        {
            var candidato = prefijo + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!existe(candidato)) return candidato;
        }
        return prefijo + Guid.NewGuid().ToString("N")[..4];
    }

    /// <summary>Distancia (en píxeles de pantalla) que hay que arrastrar con Ctrl para que salga la copia.</summary>
    public const double UmbralArrastre = 4;
}

/// <summary>
/// Portapapeles interno del programa: guarda una copia de lo último copiado en cada editor (por clave),
/// así se puede pegar en otra pestaña del mismo tipo o después de abrir otro archivo.
/// </summary>
public static class Portapapeles
{
    private static readonly Dictionary<string, object> Items = [];

    public static void Poner(string clave, object item) => Items[clave] = item;

    public static bool Tiene(string clave) => Items.ContainsKey(clave);

    /// <summary>Devuelve una copia nueva de lo guardado (cada pegado es independiente).</summary>
    public static T? Sacar<T>(string clave) where T : class =>
        Items.TryGetValue(clave, out var o) ? Duplicar.Clonar((T)o) : null;

    public static object? Ver(string clave) => Items.TryGetValue(clave, out var o) ? o : null;
}
