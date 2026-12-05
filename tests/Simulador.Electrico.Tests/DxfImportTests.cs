using Simulador.Electrico.Engine.Model;
using Xunit;

namespace Simulador.Electrico.Tests;

public sealed class DxfImportTests
{
    private static string Dxf(params string[] pairs) => string.Join("\n", pairs) + "\n";

    private static string Sample() => Dxf(
        "0", "SECTION", "2", "HEADER", "9", "$INSUNITS", "70", "4", "0", "ENDSEC",
        "0", "SECTION", "2", "BLOCKS",
        "0", "BLOCK", "2", "CAJA", "10", "0", "20", "0",
        "0", "LINE", "8", "0", "10", "0", "20", "0", "11", "10", "21", "0",
        "0", "CIRCLE", "8", "0", "10", "5", "20", "5", "40", "2",
        "0", "ENDBLK",
        "0", "ENDSEC",
        "0", "SECTION", "2", "ENTITIES",
        "0", "LINE", "8", "0", "10", "0", "20", "0", "11", "100", "21", "0",
        "0", "ARC", "8", "0", "10", "50", "20", "50", "40", "10", "50", "0", "51", "90",
        "0", "LWPOLYLINE", "8", "0", "90", "3", "70", "0", "10", "0", "20", "10", "42", "1", "10", "20", "20", "10", "10", "20", "20", "30",
        "0", "TEXT", "8", "0", "10", "10", "20", "80", "40", "5", "1", "Planta %%c20", "50", "0",
        "0", "MTEXT", "8", "0", "10", "60", "20", "90", "40", "3", "1", "{\\fArial|b1;Cuadro}\\PGeneral",
        "0", "INSERT", "8", "0", "2", "CAJA", "10", "70", "20", "10", "41", "2", "42", "2", "50", "90",
        "0", "HATCH", "8", "0",
        "0", "ENDSEC", "0", "EOF");

    [Fact]
    public void Lee_lineas_arcos_polilineas_textos_y_bloques()
    {
        var d = DxfImport.Parse(Sample());
        Assert.Equal("mm", d.Units);
        // LINE + tramo recto de la polilínea (el otro es curvo) + la línea del bloque
        Assert.Equal(3, d.Lines.Count);
        // ARC + tramo curvo de la polilínea + círculo del bloque
        Assert.Equal(3, d.Arcs.Count);
        Assert.Contains(d.Texts, t => t.Text == "Planta Ø20");
        Assert.Contains(d.Texts, t => t.Text == "Cuadro");
        Assert.Contains(d.Texts, t => t.Text == "General");
        Assert.Equal(1, d.Skipped["HATCH"]);
    }

    [Fact]
    public void El_bloque_se_inserta_con_su_escala_y_giro()
    {
        var d = DxfImport.Parse(Sample());
        // Línea del bloque (0,0)-(10,0), escala 2, giro 90°, en (70,10) → (70,10)-(70,30).
        Assert.Contains(d.Lines, l => Near(l.X1, 70) && Near(l.Y1, 10) && Near(l.X2, 70) && Near(l.Y2, 30));
        // Círculo (5,5) r 2 → centro (70-10, 10+10) = (60,20), radio 4.
        Assert.Contains(d.Arcs, a => Near(a.Cx, 60) && Near(a.Cy, 20) && Near(a.R, 4) && a.Sweep == 360);
    }

    [Fact]
    public void El_tramo_curvo_de_la_polilinea_es_un_semicirculo()
    {
        var d = DxfImport.Parse(Sample());
        // De (0,10) a (20,10) con bulge 1: semicírculo de centro (10,10) y radio 10.
        Assert.Contains(d.Arcs, a => Near(a.Cx, 10) && Near(a.Cy, 10) && Near(a.R, 10) && Near(a.Sweep, 180));
    }

    [Fact]
    public void Se_ajusta_a_la_hoja_sin_deformar_y_con_Y_hacia_abajo()
    {
        var d = DxfImport.Parse(Dxf(
            "0", "SECTION", "2", "ENTITIES",
            "0", "LINE", "10", "0", "20", "0", "11", "200", "21", "0",
            "0", "LINE", "10", "0", "20", "0", "11", "0", "21", "100",
            "0", "ARC", "10", "0", "20", "0", "40", "50", "50", "0", "51", "90",
            "0", "ENDSEC", "0", "EOF"));
        var page = d.FitTo(1, 1, 108, 68, "prueba.dxf");
        Assert.Equal("prueba.dxf", page.Source);
        var all = page.Lines.SelectMany(l => new[] { (l.X1, l.Y1), (l.X2, l.Y2) }).ToList();
        Assert.True(all.All(p => p.Item1 >= 0.99 && p.Item1 <= 109.01 && p.Item2 >= 0.99 && p.Item2 <= 69.01));
        var horizontal = page.Lines[0];
        var vertical = page.Lines[1];
        var k = Math.Abs(horizontal.X2 - horizontal.X1) / 200;
        Assert.True(Near(Math.Abs(vertical.Y2 - vertical.Y1), 100 * k), "misma escala en X e Y");
        Assert.True(vertical.Y2 < vertical.Y1, "lo que sube en el CAD sube en la hoja");
        // El arco de 0° a 90° (hacia arriba) queda de 270° a 360° con Y hacia abajo.
        Assert.True(Near(page.Arcs[0].Start, 270) && Near(page.Arcs[0].Sweep, 90));
    }

    [Fact]
    public void La_hoja_guarda_el_dibujo_en_el_proyecto()
    {
        var s = new Schematic().EnsurePages();
        s.Pages[0].Drawing = DxfImport.Parse(Sample()).FitTo(1, 1, 100, 60, "planta.dxf");
        var back = Schematic.FromJson(s.ToJson());
        Assert.Equal(s.Pages[0].Drawing!.Count, back.Pages[0].Drawing!.Count);
        Assert.Null(new Schematic().EnsurePages().Pages[0].Drawing);
    }

    [Fact]
    public void La_spline_pasa_por_sus_extremos()
    {
        // Spline cúbica con nudos sujetos: empieza y acaba en el primer y último punto de control.
        var d = DxfImport.Parse(Dxf(
            "0", "SECTION", "2", "ENTITIES",
            "0", "SPLINE", "71", "3", "72", "8", "73", "4",
            "40", "0", "40", "0", "40", "0", "40", "0", "40", "1", "40", "1", "40", "1", "40", "1",
            "10", "0", "20", "0", "10", "10", "20", "20", "10", "30", "20", "20", "10", "40", "20", "0",
            "0", "ENDSEC", "0", "EOF"));
        Assert.True(d.Lines.Count > 10);
        Assert.True(Near(d.Lines[0].X1, 0) && Near(d.Lines[0].Y1, 0));
        Assert.True(Near(d.Lines[^1].X2, 40) && Near(d.Lines[^1].Y2, 0));
        Assert.True(d.Lines.Max(l => l.Y1) is > 10 and < 20, "curva por debajo del polígono de control");
    }

    [Fact]
    public void Limpia_los_codigos_de_formato_del_texto()
    {
        Assert.Equal("Motor 5,5 kW", DxfImport.CleanText("{\\fArial|b0|i0;\\H2.5;Motor 5,5\\~kW}"));
        Assert.Equal("90° ±2", DxfImport.CleanText("90%%d %%p2"));
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6 * Math.Max(1, Math.Abs(b)) + 1e-6;
}
