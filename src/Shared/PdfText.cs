using System.Text;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace Simulador.Shared;

/// <summary>
/// Texto para los PDF hechos con las fuentes estándar (Helvetica). Archivo compartido (enlazado en cada módulo que
/// escribe PDF).
/// </summary>
internal static class PdfText
{
    /// <summary>
    /// Las fuentes estándar de PDF no traen todos los signos: los que faltan se cambian por equivalentes (× → x,
    /// Ø → diámetro escrito como «D», acentos y eñes → sin acento) para que el PDF se pueda escribir siempre.
    /// </summary>
    public static string Sanitize(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (Has(ch)) { sb.Append(ch); continue; }
            var alt = ch switch
            {
                '×' => "x", 'Ø' or 'ø' => "D", '…' => "...", '·' => "-", '–' or '—' => "-", '≤' => "<=", '≥' => ">=", 'º' or '°' => "o",
                '→' => "->", '←' => "<-",
                _ => new string(ch.ToString().Normalize(NormalizationForm.FormD).Where(c => c < 128).ToArray()),
            };
            foreach (var c in alt) sb.Append(Has(c) ? c : '?');
        }
        return sb.ToString();

        // Solo ASCII: PdfPig mide bien «á», «ñ»… con Helvetica pero los escribe con otra codificación y salen
        // letras cambiadas («triÆngulo»), así que se escriben sin acento.
        static bool Has(char c) => c < 128;
    }

    /// <summary>Ancho del texto (ya saneado) en puntos.</summary>
    public static double Width(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, string text, double size)
    {
        if (text.Length == 0) return 0;
        var letters = page.MeasureText(text, size, new PdfPoint(0, 0), font);
        return letters.Count == 0 ? 0 : letters[^1].GlyphRectangle.Right - letters[0].GlyphRectangle.Left;
    }

    /// <summary>Recorta el texto con «...» para que quepa en <paramref name="max"/> puntos.</summary>
    public static string Fit(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, string text, double size, double max)
    {
        if (Width(page, font, text, size) <= max) return text;
        var lo = 0; var hi = text.Length;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (Width(page, font, text[..mid] + "...", size) <= max) lo = mid; else hi = mid - 1;
        }
        return lo == 0 ? "" : text[..lo].TrimEnd() + "...";
    }
}
