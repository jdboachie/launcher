using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Launcher;

/// <summary>A row in the results. One per app for the life of the app, so its icon is read only once.</summary>
public sealed class ResultItem : INotifyPropertyChanged
{
    private ImageSource? _icon;
    private string _detail;

    public ResultItem(AppEntry entry, string? glyph = null)
    {
        Entry = entry;
        Glyph = glyph ?? "";
        _detail = entry.Kind == EntryKind.App ? "Application" : "Command";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppEntry Entry { get; private set; }

    public string Id => Entry.Id;

    public string Name => Entry.Name;

    public string Glyph { get; }

    public Visibility GlyphVisibility => Glyph.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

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
        }
    }

    /// <summary>An app renamed in Start keeps its row (and icon) under its new name.</summary>
    public void Update(AppEntry entry)
    {
        if (entry == Entry) return;
        Entry = entry;
        Changed(nameof(Name));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
