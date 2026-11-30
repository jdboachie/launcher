using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Launcher;

/// <summary>
/// Sets a TextBlock's text with what matches the search highlighted, as a highlighter pen marks it
/// (<see cref="GetMatchBackground">MatchBackground</see> behind, <see cref="GetMatchForeground">MatchForeground</see>
/// on it). A lead, if any, goes first in semibold and in <see cref="GetStrong">Strong</see>'s colour (an email's
/// sender), then a space; its matches are highlighted too.
/// </summary>
public static class HighlightText
{
    public static readonly DependencyProperty TextProperty = Attached("Text", typeof(Highlighted));
    public static readonly DependencyProperty StrongProperty = Attached("Strong", typeof(Brush));
    public static readonly DependencyProperty MatchBackgroundProperty = Attached("MatchBackground", typeof(Brush));
    public static readonly DependencyProperty MatchForegroundProperty = Attached("MatchForeground", typeof(Brush));

    private static DependencyProperty Attached(string name, Type type) =>
        DependencyProperty.RegisterAttached(name, type, typeof(HighlightText), new PropertyMetadata(null, (d, _) => Fill((TextBlock)d)));

    public static Highlighted? GetText(TextBlock block) => (Highlighted?)block.GetValue(TextProperty);
    public static void SetText(TextBlock block, Highlighted? value) => block.SetValue(TextProperty, value);
    public static Brush? GetStrong(TextBlock block) => (Brush?)block.GetValue(StrongProperty);
    public static void SetStrong(TextBlock block, Brush? value) => block.SetValue(StrongProperty, value);
    public static Brush? GetMatchBackground(TextBlock block) => (Brush?)block.GetValue(MatchBackgroundProperty);
    public static void SetMatchBackground(TextBlock block, Brush? value) => block.SetValue(MatchBackgroundProperty, value);
    public static Brush? GetMatchForeground(TextBlock block) => (Brush?)block.GetValue(MatchForegroundProperty);
    public static void SetMatchForeground(TextBlock block, Brush? value) => block.SetValue(MatchForegroundProperty, value);

    private static void Fill(TextBlock block)
    {
        block.Inlines.Clear();
        block.TextHighlighters.Clear();
        if (GetText(block) is not { } text) return;

        var highlighter = new TextHighlighter { Background = GetMatchBackground(block), Foreground = GetMatchForeground(block) };
        var offset = 0;
        if (text.Lead.Length > 0)
        {
            var lead = new Run { Text = text.Lead, FontWeight = FontWeights.SemiBold };
            if (GetStrong(block) is { } strong) lead.Foreground = strong;
            block.Inlines.Add(lead);
            block.Inlines.Add(new Run { Text = " " });
            foreach (var (start, length) in text.LeadMatches ?? [])
                highlighter.Ranges.Add(new TextRange { StartIndex = start, Length = length });
            offset = text.Lead.Length + 1;
        }
        block.Inlines.Add(new Run { Text = text.Text });
        foreach (var (start, length) in text.Matches)
            highlighter.Ranges.Add(new TextRange { StartIndex = offset + start, Length = length });
        if (highlighter.Ranges.Count > 0) block.TextHighlighters.Add(highlighter);
    }
}
