using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Hangar;

/// <summary>
/// Hangar's own accent, taken from its icon, instead of whatever accent Windows has. Fluent's controls are pointed at
/// it too, so a button and a tick are one colour. Text on it meets WCAG AA in both themes; high contrast keeps the system colours.
/// </summary>
internal static class BrandAccent
{
    private static readonly string[] Solid = ["AccentFillColorDefaultBrush", "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush",
        "SystemAccentColorBrush", "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundStrokeChecked",
        "CheckBoxCheckBackgroundStrokeCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPressed"];
    private static readonly string[] Hover = ["AccentFillColorSecondaryBrush", "CheckBoxCheckBackgroundFillCheckedPointerOver"];
    private static readonly string[] Pressed = ["AccentFillColorTertiaryBrush", "CheckBoxCheckBackgroundFillCheckedPressed"];
    // The colours Fluent's templates derive their accent brushes from.
    private static readonly string[] Colours = ["SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
        "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3"];
    // Buttons, sliders, radio buttons and progress bars read Windows' accent through these keys.
    private static readonly ResourceKey[] SystemBrushes = [SystemColors.AccentColorBrushKey, SystemColors.AccentColorLight1BrushKey,
        SystemColors.AccentColorLight2BrushKey, SystemColors.AccentColorLight3BrushKey, SystemColors.AccentColorDark1BrushKey,
        SystemColors.AccentColorDark2BrushKey, SystemColors.AccentColorDark3BrushKey];
    private static readonly ResourceKey[] SystemAccents = [SystemColors.AccentColorKey, SystemColors.AccentColorLight1Key,
        SystemColors.AccentColorLight2Key, SystemColors.AccentColorLight3Key, SystemColors.AccentColorDark1Key,
        SystemColors.AccentColorDark2Key, SystemColors.AccentColorDark3Key];
    private const string OnAccent = "TextOnAccentFillColorPrimaryBrush";

    public static void Follow(Application app)
    {
        Apply(app);
        SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(() => Apply(app), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    public static void Apply(Application app)
    {
        var r = app.Resources;
        if (SystemParameters.HighContrast)
        {
            foreach (var k in (string[])[.. Solid, .. Hover, .. Pressed, .. Colours, OnAccent]) r.Remove(k);
            foreach (var k in (ResourceKey[])[.. SystemBrushes, .. SystemAccents]) r.Remove(k);
            return;
        }
        bool light = app.ThemeMode == ThemeMode.Light || (app.ThemeMode != ThemeMode.Dark && WindowsIsLight());
        Color accent = light ? Color.FromRgb(0x48, 0x5E, 0x6C) : Color.FromRgb(0xA3, 0xC3, 0xD7);
        void Set(string[] keys, byte alpha) { foreach (var k in keys) r[k] = new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)); }
        Set(Solid, 0xFF); Set(Hover, 0xE6); Set(Pressed, 0xCC);
        foreach (var k in Colours) r[k] = accent;
        foreach (var k in SystemAccents) r[k] = accent;
        foreach (var k in SystemBrushes) r[k] = new SolidColorBrush(accent);
        r[OnAccent] = new SolidColorBrush(light ? Colors.White : Color.FromRgb(0x0F, 0x1C, 0x24));
    }

    private static bool WindowsIsLight() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not 0;
}
