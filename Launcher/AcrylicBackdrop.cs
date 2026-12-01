using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Launcher;

/// <summary>
/// Desktop acrylic that's always drawn as active, so it never flashes solid as the window opens or loses focus. It
/// goes solid where Windows says it should: in a contrast theme, or with transparency effects turned off.
/// </summary>
internal sealed class AcrylicBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _configuration;
    private FrameworkElement? _content;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        _content = root.Content as FrameworkElement;
        _configuration = new SystemBackdropConfiguration { IsInputActive = true, Theme = ThemeOf(_content) };
        if (_content is not null) _content.ActualThemeChanged += Content_ActualThemeChanged;

        _configuration.IsHighContrast = GetDefaultSystemBackdropConfiguration(target, root).IsHighContrast;

        _controller = new DesktopAcrylicController { Kind = DesktopAcrylicKind.Base };
        _controller.AddSystemBackdropTarget(target);
        _controller.SetSystemBackdropConfiguration(_configuration);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        base.OnTargetDisconnected(target);
        if (_content is not null) _content.ActualThemeChanged -= Content_ActualThemeChanged;
        _controller?.RemoveSystemBackdropTarget(target);
        _controller?.Dispose();
        _controller = null;
        _configuration = null;
        _content = null;
    }

    /// <summary>
    /// Follows a contrast theme being turned on or off (the acrylic then draws as a solid colour), and the theme,
    /// but not the window losing focus: it stays drawn as active.
    /// </summary>
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
        if (_configuration is null) return;
        // The theme from the content, as the text's colours are; its change event can come after this one.
        _configuration.Theme = ThemeOf(_content);
        try
        {
            _configuration.IsHighContrast = GetDefaultSystemBackdropConfiguration(target, xamlRoot).IsHighContrast;
        }
        catch (ArgumentException)
        {
            // Windows turns the question down for some targets mid-change (as the theme switches); the contrast
            // setting is unchanged then, and an exception here would leave the backdrop on the old theme.
        }
    }

    private void Content_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (_configuration is not null) _configuration.Theme = ThemeOf(sender);
    }

    private static SystemBackdropTheme ThemeOf(FrameworkElement? element) => element?.ActualTheme switch
    {
        ElementTheme.Dark => SystemBackdropTheme.Dark,
        ElementTheme.Light => SystemBackdropTheme.Light,
        _ => SystemBackdropTheme.Default,
    };
}
