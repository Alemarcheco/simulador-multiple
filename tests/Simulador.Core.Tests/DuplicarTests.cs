using Simulador.Core.Editing;

namespace Simulador.Core.Tests;

public class DuplicarTests
{
    public sealed class Pieza
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Nombre { get; set; } = "";
        public List<int> Datos { get; set; } = [];
    }

    [Fact]
    public void LaCopiaEsIndependienteYTieneOtroId()
    {
        var a = new Pieza { Nombre = "KM1", Datos = [1, 2] };
        var b = Duplicar.Clonar(a);
        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal("KM1", b.Nombre);
        b.Datos.Add(3);
        Assert.Equal(2, a.Datos.Count);
    }

    [Theory]
    [InlineData("KM1", "KM2")]
    [InlineData("S", "S1")]
    [InlineData("-Q9", "-Q10")]
    public void SiguienteNombreLibre(string nombre, string esperado) =>
        Assert.Equal(esperado, Duplicar.SiguienteNombre(nombre, _ => false));

    [Fact]
    public void SaltaLosNombresUsados()
    {
        var usados = new HashSet<string> { "KM1", "KM2", "KM3" };
        Assert.Equal("KM4", Duplicar.SiguienteNombre("KM1", usados.Contains));
    }

    [Fact]
    public void ElPortapapelesDevuelveCopiasNuevas()
    {
        Portapapeles.Poner("prueba", new Pieza { Nombre = "A" });
        var x = Portapapeles.Sacar<Pieza>("prueba")!;
        var y = Portapapeles.Sacar<Pieza>("prueba")!;
        Assert.NotSame(x, y);
        Assert.Equal("A", y.Nombre);
    }
}
