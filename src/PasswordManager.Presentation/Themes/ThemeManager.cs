using System.Windows;

namespace PasswordManager.Presentation.Themes;

/// <summary>
/// Manages runtime switching between the Midnight Vault (dark) and Daylight Vault (light) resource dictionaries.
/// </summary>
public static class ThemeManager
{
    private static readonly Uri DarkThemeUri = new("Themes/DarkTheme.xaml", UriKind.Relative);
    private static readonly Uri LightThemeUri = new("Themes/LightTheme.xaml", UriKind.Relative);

    public static bool IsDark { get; private set; } = true;

    public static event EventHandler<bool>? ThemeChanged;

    public static void Toggle() => ApplyTheme(!IsDark);

    public static void ApplyTheme(bool isDark)
    {
        var app = System.Windows.Application.Current;
        if (app is null) return;

        var dictionaries = app.Resources.MergedDictionaries;
        var targetUri = isDark ? DarkThemeUri : LightThemeUri;
        var existing = dictionaries.FirstOrDefault(d =>
            d.Source is not null &&
            (d.Source.OriginalString.Contains("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
             d.Source.OriginalString.Contains("LightTheme.xaml", StringComparison.OrdinalIgnoreCase)));

        var next = new ResourceDictionary { Source = targetUri };
        if (existing is not null)
        {
            var index = dictionaries.IndexOf(existing);
            dictionaries[index] = next;
        }
        else
        {
            dictionaries.Insert(0, next);
        }

        IsDark = isDark;
        ThemeChanged?.Invoke(null, isDark);
    }
}
