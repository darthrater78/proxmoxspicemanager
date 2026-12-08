using System.Windows;
using System.Windows.Media;
using ProxmoxSpiceManager.Models;

namespace ProxmoxSpiceManager.Services;

public static class ThemeManager
{
    public static Theme Current { get; private set; } = Themes.All["Catppuccin Mocha"];

    public static string CurrentAccent { get; private set; } = Themes.DefaultAccent;

    public static void Apply(string themeName, string? accent = null)
    {
        if (!Themes.All.TryGetValue(themeName, out var theme))
            return;

        Current = theme;
        if (accent != null && Themes.Accents.ContainsKey(accent))
            CurrentAccent = accent;

        var res = Application.Current.Resources;
        res["ThemeBase"] = new SolidColorBrush(theme.Base);
        res["ThemeMantle"] = new SolidColorBrush(theme.Mantle);
        res["ThemeCrust"] = new SolidColorBrush(theme.Crust);
        res["ThemeSurface0"] = new SolidColorBrush(theme.Surface0);
        res["ThemeSurface1"] = new SolidColorBrush(theme.Surface1);
        res["ThemeSurface2"] = new SolidColorBrush(theme.Surface2);
        // Slots used as text, made to reach 4.5:1 on the surfaces text sits on
        Color[] surfaces = [theme.Base, theme.Mantle, theme.Surface0];
        SolidColorBrush Text(Color c) => new(Themes.Legible(c, surfaces));
        res["ThemeOverlay0"] = Text(theme.Overlay0);
        res["ThemeOverlay1"] = Text(theme.Overlay1);
        // Also on Surface1: node band names, Cancel buttons
        res["ThemeText"] = new SolidColorBrush(Themes.Legible(theme.Text, [.. surfaces, theme.Surface1]));
        res["ThemeSubtext0"] = Text(theme.Subtext0);
        // Also on node bands (Surface1)
        res["ThemeSubtext1"] = new SolidColorBrush(Themes.Legible(theme.Subtext1, [.. surfaces, theme.Surface1]));
        res["ThemeBlue"] = new SolidColorBrush(theme.Blue);
        res["ThemeSapphire"] = new SolidColorBrush(theme.Sapphire);
        res["ThemeGreen"] = Text(theme.Green);
        res["ThemeTeal"] = new SolidColorBrush(theme.Teal);
        res["ThemeYellow"] = Text(theme.Yellow);
        res["ThemePeach"] = new SolidColorBrush(theme.Peach);
        res["ThemeRed"] = Text(theme.Red);
        res["ThemeMauve"] = new SolidColorBrush(theme.Mauve);
        res["ThemeLavender"] = new SolidColorBrush(theme.Lavender);

        // The accent is a fill: it keeps the theme's own shade unless neither near-black nor
        // white text reaches 4.5:1 on it (Nord's red), then moves away from its text just enough
        var accentFill = Themes.AccentColor(theme, CurrentAccent);
        var onAccent = Themes.OnAccent(accentFill);
        res["ThemeAccent"] = new SolidColorBrush(Themes.Legible(accentFill, onAccent));
        res["ThemeOnAccent"] = new SolidColorBrush(onAccent);
        // Text on a button filled with a theme colour: near-black or white, whichever reads on
        // it, as on the accent (the theme's Crust is light in light themes). Same as FILL_SLOTS
        // in the Linux app.
        foreach (var key in new[] { "Blue", "Sapphire", "Green", "Teal", "Yellow", "Peach", "Red" })
        {
            // The shade drawn, after the text adjustment above
            var fill = ((SolidColorBrush)res["Theme" + key]).Color;
            res["ThemeOn" + key] = new SolidColorBrush(Themes.OnAccent(fill));
        }
    }
}
