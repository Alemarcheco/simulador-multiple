using System.Globalization;
using System.Text;

namespace Simulador.Tests.Common;

/// <summary>Macros de EPLAN (.ema) de prueba, compartidas por las pruebas de Core, Tableros y Diseño 3D.</summary>
public static class EplanMacroFixture
{
    /// <summary>
    /// Macro de prueba con la estructura de las de EPLAN Data Portal: una caja de 30 (X, alto) × 20 (Y, ancho) ×
    /// 10 (Z, fondo) mm, con la espalda en Z = −50, como un aparato de carril girado.
    /// </summary>
    public static string CubeMacro(string name = "PRUEBA_3D", bool with3D = true)
    {
        var inv = CultureInfo.InvariantCulture;
        double[] lo = [0, 0, -50], hi = [30, 20, -40];
        var v = new List<string>();
        for (var i = 0; i < 8; i++)
            v.Add(string.Join("/", new[] { (i & 1) == 0 ? lo[0] : hi[0], (i & 2) == 0 ? lo[1] : hi[1], (i & 4) == 0 ? lo[2] : hi[2] }.Select(x => x.ToString(inv))));
        int[][] tris =
        [
            [0, 2, 1], [1, 2, 3], [4, 5, 6], [5, 7, 6], [0, 1, 4], [1, 5, 4],
            [2, 6, 3], [3, 6, 7], [0, 4, 2], [2, 4, 6], [1, 3, 5], [3, 7, 5],
        ];
        var sb = new StringBuilder("#,1,1{33,2,16,1>{}{}36,8,");
        sb.Append(string.Join(",", v));
        // Cabecera de la cara: …, color (COLORREF 0x00BBGGRR: rojo puro = 255), «*», nº de triángulos, v,n,v,n,v,n…
        sb.Append(",0,12,0,8,255,*,12,");
        sb.Append(string.Join(",", tris.SelectMany(t => t.SelectMany(i => new[] { i, i + 2 }))));
        sb.Append(",12,").Append(string.Join(",", Enumerable.Repeat("4294967295", 36))).Append('}');
        var mesh = with3D
            ? $"<O161 Build=\"1\" A1=\"161/1\" A63=\"UnitedMesh\"><Stream Id=\"1\">{sb}</Stream></O161><O229 A1=\"229/2\" A63=\"UnitedMesh\"><Stream Id=\"2\">#,1,1{{}}</Stream></O229>"
            : "<O26 A1=\"26/1\"><S89x5 /></O26>";
        return $"""
            <?xml version="1.0" encoding="utf-8" ?>
            <EplanPxfRoot Name="{name}" Type="WindowMacro" Version="2.6"><MacroVariant>{mesh}<O180 A1="180/3" R9="161/1" A2482="0/0/-50" /></MacroVariant></EplanPxfRoot>
            """;
    }
}
