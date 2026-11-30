using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Launcher;

/// <summary>
/// A row's second line, where it is, read nearest first: the folder it's in, a shade darker, then where that is
/// ("Records in Facilities Global\Facilities Ghana\Space Management"). The end of "where that is" is the part next to
/// the folder, so when the line is too long, the middle gives way first
/// ("Records in Facilities Global\…\Space Management"; see <see cref="FileLocation.WithinShortenings"/>); only past
/// that is the line cut at its end. A TextBlock alone can only cut its end.
/// </summary>
public sealed partial class LocationText : Panel
{
    public static readonly DependencyProperty LocationProperty = DependencyProperty.Register(
        nameof(Location), typeof(FileLocation), typeof(LocationText),
        new PropertyMetadata(null, (d, _) => ((LocationText)d).InvalidateMeasure()));

    public static readonly DependencyProperty TextStyleProperty = DependencyProperty.Register(
        nameof(TextStyle), typeof(Style), typeof(LocationText),
        new PropertyMetadata(null, (d, e) => ((LocationText)d)._text.Style = (Style)e.NewValue));

    public static readonly DependencyProperty FolderForegroundProperty = DependencyProperty.Register(
        nameof(FolderForeground), typeof(Brush), typeof(LocationText),
        new PropertyMetadata(null, (d, e) => ((LocationText)d)._folder.Foreground = (Brush)e.NewValue));

    private readonly TextBlock _text = new() { TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Run _folder = new();
    private readonly Run _within = new();

    public LocationText()
    {
        _text.Inlines.Add(_folder);
        _text.Inlines.Add(_within);
        Children.Add(_text);
    }

    public FileLocation? Location
    {
        get => (FileLocation?)GetValue(LocationProperty);
        set => SetValue(LocationProperty, value);
    }

    /// <summary>The line's font, size and colour.</summary>
    public Style TextStyle
    {
        get => (Style)GetValue(TextStyleProperty);
        set => SetValue(TextStyleProperty, value);
    }

    /// <summary>The folder's colour, a shade darker than the rest of the line.</summary>
    public Brush FolderForeground
    {
        get => (Brush)GetValue(FolderForegroundProperty);
        set => SetValue(FolderForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var location = Location;
        Set(_folder, location?.Folder ?? "");
        // The longest form that fits, measured at its natural width; the shortest if none does.
        var unbounded = new Size(double.PositiveInfinity, availableSize.Height);
        foreach (var within in location?.WithinShortenings() ?? [])
        {
            Set(_within, within.Length > 0 ? " in " + within : "");
            if (double.IsInfinity(availableSize.Width)) break;
            _text.Measure(unbounded);
            if (_text.DesiredSize.Width <= availableSize.Width) break;
        }
        _text.Measure(availableSize);
        return _text.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _text.Arrange(new Rect(0, 0, finalSize.Width, _text.DesiredSize.Height));
        return finalSize;
    }

    private static void Set(Run run, string text)
    {
        if (run.Text != text) run.Text = text;
    }
}
