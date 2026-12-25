using System.Windows;
using Kith.Helpers;
using Kith.Models;

namespace Kith.Services;

/// <summary>Swaps Kith's active theme dictionary and updates open window title bars.</summary>
public sealed class ThemeService
{
    public event Action<AppTheme>? ThemeChanged;
    public AppTheme CurrentTheme { get; private set; } = AppTheme.WarmPaper;

    public void ApplyTheme(AppTheme theme)
    {
        var application = Application.Current
            ?? throw new InvalidOperationException("WPF Application.Current is not available.");
        var merged = application.Resources.MergedDictionaries;
        var source = GetThemeSource(theme);
        var activeIndex = -1;
        for (var index = 0; index < merged.Count; index++)
        {
            if (IsKithThemeSource(merged[index].Source?.OriginalString))
            { activeIndex = index; break; }
        }
        var currentSource = activeIndex >= 0 ? merged[activeIndex].Source?.OriginalString : null;
        if (!string.Equals(currentSource, source.OriginalString, StringComparison.OrdinalIgnoreCase))
        {
            var replacement = new ResourceDictionary { Source = source };
            if (activeIndex >= 0) merged[activeIndex] = replacement;
            else merged.Insert(0, replacement);
        }

        var changed = CurrentTheme != theme;
        CurrentTheme = theme;
        foreach (Window window in application.Windows)
            if (window.WindowStyle != WindowStyle.None)
                WindowChromeHelper.ApplyTitleBarTheme(window, theme);
        if (changed) ThemeChanged?.Invoke(theme);
    }

    public void ApplyWindowTitleBar(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.WindowStyle != WindowStyle.None)
            WindowChromeHelper.ApplyTitleBarTheme(window, CurrentTheme);
    }

    private static Uri GetThemeSource(AppTheme theme)
    {
        var filename = theme switch
        {
            AppTheme.EspressoDark => "EspressoDarkTheme.xaml",
            AppTheme.ObsidianCopper => "ObsidianCopperTheme.xaml",
            _ => "WarmPaperTheme.xaml"
        };
        return new Uri($"/Themes/{filename}", UriKind.Relative);
    }

    private static bool IsKithThemeSource(string? source) => source is not null &&
        (source.EndsWith("/Themes/WarmPaperTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
         source.EndsWith("/Themes/EspressoDarkTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
         source.EndsWith("/Themes/ObsidianCopperTheme.xaml", StringComparison.OrdinalIgnoreCase));
}
