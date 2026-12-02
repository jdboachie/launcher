using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Launcher;

/// <summary>A row in the results. One per app for the life of the app, so its icon is read only once; files get a row per search.</summary>
public sealed class ResultItem : INotifyPropertyChanged
{
    private ImageSource? _icon;
    private ImageSource? _thumbnail;
    private string _detail;
    private bool _isRunning;
    private string? _error;

    public ResultItem(AppEntry entry, string? glyph = null, string? detail = null, FontFamily? glyphFont = null)
    {
        Entry = entry;
        Glyph = glyph ?? "";
        GlyphFont = glyphFont ?? (FontFamily)Application.Current.Resources["SymbolThemeFontFamily"];
        _detail = detail ?? (entry.Kind == EntryKind.App ? "Application" : "Command");
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppEntry Entry { get; private set; }

    public string Id => Entry.Id;

    public string Name => Entry.Name;

    public string Glyph { get; }

    /// <summary>The font the glyph is in: the system's icon font, or another (Settings has one of its own).</summary>
    public FontFamily GlyphFont { get; }

    /// <summary>The glyph shows where there's no icon: always for commands, and for a file until its icon is read.</summary>
    public Visibility GlyphVisibility => Glyph.Length > 0 && _icon is null && _thumbnail is null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// A picture of what's in an image or video file (see <see cref="FileThumbnails"/>), shown in place of the icon,
    /// with the icon as a badge on it, as Spotlight shows a file. Null for rows without one.
    /// </summary>
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            Changed(nameof(Thumbnail));
            Changed(nameof(ThumbnailVisibility));
            Changed(nameof(IconVisibility));
            Changed(nameof(GlyphVisibility));
        }
    }

    public Visibility ThumbnailVisibility => _thumbnail is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The icon at full size: for every row but one with a <see cref="Thumbnail"/>, where it's the badge.</summary>
    public Visibility IconVisibility => _thumbnail is null ? Visibility.Visible : Visibility.Collapsed;

    public string Detail
    {
        get => _detail;
        set
        {
            if (_detail == value) return;
            _detail = value;
            Changed(nameof(Detail));
            Changed(nameof(Caption));
        }
    }

    /// <summary>
    /// Where it is, on the line under its name: a file's folder, or a setting's page. Null for rows that say what they
    /// are on the right instead (apps, commands).
    /// </summary>
    public FileLocation? Location { get; init; }

    public Visibility LocationVisibility => Location is null || _error is not null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// An email's first line, as Spotlight shows one: who it's from, set apart, then its subject, with the words
    /// typed set apart in it (see <see cref="HighlightText"/>). Null for other rows, which show <see cref="Name"/>.
    /// </summary>
    public Highlighted? Heading { get; init; }

    public Visibility HeadingVisibility => Heading is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The name alone, as every row but an email (<see cref="Heading"/>) has it.</summary>
    public Visibility PlainVisibility => Heading is null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The line under the name for an email: the start of its text, the words typed set apart. Null for rows without one.</summary>
    public Highlighted? Preview { get; init; }

    public Visibility PreviewVisibility => Preview is null || _error is not null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// Why it couldn't be opened, when it couldn't (see <see cref="FailedLaunch"/>): said under its name in place of
    /// where it is, with a mark on its icon, and "Try again" on the right, for Enter. Null otherwise.
    /// </summary>
    public string? Error
    {
        get => _error;
        set
        {
            if (_error == value) return;
            _error = value;
            Changed(nameof(Error));
            Changed(nameof(ErrorVisibility));
            Changed(nameof(LocationVisibility));
            Changed(nameof(PreviewVisibility));
            Changed(nameof(Caption));
        }
    }

    public Visibility ErrorVisibility => _error is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>What the right of the first line says: <see cref="Detail"/>, or what Enter does for one that failed.</summary>
    public string Caption => _error is null ? _detail : "Try again";

    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Changed(nameof(Icon));
            Changed(nameof(GlyphVisibility));
        }
    }

    /// <summary>Whether the app has windows open: drawn like the taskbar's short grey line under the icon.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (_isRunning == value) return;
            _isRunning = value;
            Changed(nameof(RunningVisibility));
        }
    }

    public Visibility RunningVisibility => _isRunning ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>An app renamed in Start keeps its row (and icon) under its new name.</summary>
    public void Update(AppEntry entry)
    {
        if (entry == Entry) return;
        Entry = entry;
        Changed(nameof(Name));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
