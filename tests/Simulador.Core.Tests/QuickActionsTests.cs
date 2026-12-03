using Simulador.Core.Modules;

namespace Simulador.Core.Tests;

public class QuickActionsTests
{
    [Fact]
    public void CadaBotonTieneNombreExplicacionYAtajo()
    {
        foreach (var action in QuickActions.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(QuickActions.Name(action)));
            Assert.False(string.IsNullOrWhiteSpace(QuickActions.Description(action)));
            Assert.False(string.IsNullOrWhiteSpace(QuickActions.Shortcut(action)));
        }
        Assert.Equal(QuickActions.All.Count, QuickActions.All.Distinct().Count());
    }

    [Fact]
    public void ElAtajoPropioGanaAlHabitual()
    {
        Assert.Equal("Ctrl+S", new MenuCommand("Guardar") { Quick = QuickAction.Save }.EffectiveShortcut);
        Assert.Equal("F5", new MenuCommand("Guardar") { Quick = QuickAction.Save, Shortcut = "F5" }.EffectiveShortcut);
        Assert.Null(new MenuCommand("Informe…").EffectiveShortcut);
    }
}
