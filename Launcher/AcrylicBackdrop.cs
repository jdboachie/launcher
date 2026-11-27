using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Launcher;

/// <summary>Desktop acrylic that's always drawn as active, so it never flashes solid as the window opens or loses focus.</summary>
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

    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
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
