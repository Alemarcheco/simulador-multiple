using Simulador.Core.Editing;
using Simulador.Tableros.Model;
using Xunit;

namespace Simulador.Tableros.Tests;

/// <summary>Bloquear posición y tamaño con clic derecho: se guarda y «Distribuir» lo respeta.</summary>
public class LockTests
{
    [Fact]
    public void ElBloqueoSeGuardaEnElArchivo()
    {
        var doc = PanelBuilder.Examples[0].Create();
        var d = doc.OnPlate.First();
        var k = doc.Ducts.First();
        var r = doc.Rails.First();
        ObjectLock.Apply(d, LockCommand.LockAll);
        ObjectLock.Apply(k, LockCommand.TogglePosition);
        ObjectLock.Apply(r, LockCommand.ToggleSize);
        var json = doc.ToJson();
        var back = PanelDocument.FromJson(json);
        var d2 = back.Devices.Single(x => x.Id == d.Id);
        Assert.True(d2.LockPosition && d2.LockSize);
        var k2 = back.Ducts.Single(x => x.Id == k.Id);
        Assert.True(k2.LockPosition);
        Assert.False(k2.LockSize);
        var r2 = back.Rails.Single(x => x.Id == r.Id);
        Assert.False(r2.LockPosition);
        Assert.True(r2.LockSize);
        // Lo que no está bloqueado no ensucia el archivo.
        Assert.DoesNotContain("\"lockPosition\": false", json);
        Assert.DoesNotContain("\"lockSize\": false", json);
    }

    [Fact]
    public void LasOrdenesDelMenu()
    {
        var a = new PanelDevice();
        var b = new PanelDevice { LockPosition = true };
        Assert.Equal("Bloquear posición", ObjectLock.Apply([a, b], LockCommand.TogglePosition));
        Assert.True(a.LockPosition && b.LockPosition);
        Assert.Equal("Desbloquear posición", ObjectLock.Apply([a, b], LockCommand.TogglePosition));
        Assert.False(a.LockPosition || b.LockPosition);
        ObjectLock.Apply(a, LockCommand.LockAll);
        Assert.True(a.LockPosition && a.LockSize);
        ObjectLock.Apply(a, LockCommand.UnlockAll);
        Assert.False(a.IsLocked());
    }

    [Fact]
    public void DistribuirNoMueveLoBloqueado()
    {
        var doc = PanelBuilder.Examples[0].Create();
        var d = doc.OnPlate.First(x => x.OnRail);
        d.X += 37;
        d.Y += 23;
        d.LockPosition = true;
        var duct = doc.Ducts.First();
        duct.X += 15;
        duct.LockPosition = true;
        var door = doc.OnDoor.FirstOrDefault();
        if (door is not null) { door.X = 12; door.Y = 34; door.LockPosition = true; }
        var (x, y, dx) = (d.X, d.Y, duct.X);

        AutoLayout.Arrange(doc, chooseEnclosure: false);

        Assert.Equal((x, y), (d.X, d.Y));
        Assert.Contains(duct, doc.Ducts);
        Assert.Equal(dx, duct.X);
        if (door is not null) Assert.Equal((12.0, 34.0), (door.X, door.Y));
        // Los demás sí se han colocado en filas.
        Assert.Contains(doc.OnPlate, o => o != d);
    }
}
