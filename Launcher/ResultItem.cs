using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Launcher;

/// <summary>A row in the results. One per app for the life of the app, so its icon is read only once; files get a row per search.</summary>
public sealed class ResultItem : INotifyPropertyChanged
{
    private ImageSource? _icon;
    private string _detail;
    private bool _isRunning;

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
    public Visibility GlyphVisibility => Glyph.Length > 0 && _icon is null ? Visibility.Visible : Visibility.Collapsed;

    public string Detail
    {
        get => _detail;
        set
        {
            if (_detail == value) return;
            _detail = value;
            Changed(nameof(Detail));
        }
    }

    /// <summary>
    /// Where it is, on the line under its name: a file's folder, or a setting's page. Null for rows that say what they
    /// are on the right instead (apps, commands).
    /// </summary>
    public FileLocation? Location { get; init; }

    public Visibility LocationVisibility => Location is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// The line under the name for a row that isn't somewhere, an email: who it's from, a shade darker as a file's
    /// folder is (<see cref="SubtitleLead"/>), then the start of its text (<see cref="SubtitleTrail"/>,
    /// " · Thanks, everyone…"). Null for rows without one.
    /// </summary>
    public (string Lead, string Trail)? Subtitle { get; init; }

    public string SubtitleLead => Subtitle?.Lead ?? "";

    public string SubtitleTrail => Subtitle?.Trail ?? "";

    public Visibility SubtitleVisibility => Subtitle is null ? Visibility.Collapsed : Visibility.Visible;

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
