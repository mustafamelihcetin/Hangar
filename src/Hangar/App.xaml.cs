using System.Windows;

namespace Hangar;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // HANGAR_THEME=Light|Dark forces a theme, to check both without changing Windows settings.
        if (Environment.GetEnvironmentVariable("HANGAR_THEME") is "Light" or "Dark")
            ThemeMode = new ThemeMode(Environment.GetEnvironmentVariable("HANGAR_THEME")!);
        base.OnStartup(e);
        BrandAccent.Follow(this);
    }
}
