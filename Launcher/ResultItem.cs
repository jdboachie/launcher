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

    public ResultItem(AppEntry entry, string? glyph = null, string? detail = null)
    {
        Entry = entry;
        Glyph = glyph ?? "";
        _detail = detail ?? (entry.Kind == EntryKind.App ? "Application" : "Command");
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppEntry Entry { get; private set; }

    public string Id => Entry.Id;

    public string Name => Entry.Name;

    public string Glyph { get; }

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
