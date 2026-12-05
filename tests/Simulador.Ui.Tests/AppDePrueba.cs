using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;

[assembly: AvaloniaTestApplication(typeof(Simulador.Ui.Tests.AppDePrueba))]

namespace Simulador.Ui.Tests;

public sealed class AppDePrueba : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<AppDePrueba>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
