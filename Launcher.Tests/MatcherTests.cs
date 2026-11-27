using Launcher;

namespace Launcher.Tests;

public class MatcherTests
{
    [Theory]
    [InlineData("notepad", "Notepad", Matcher.Exact)]
    [InlineData("note", "Notepad", Matcher.Prefix)]
    [InlineData("code", "Visual Studio Code", Matcher.WordPrefix)]
    [InlineData("studio code", "Visual Studio Code", Matcher.Words)]
    [InlineData("vsc", "Visual Studio Code", Matcher.Initials)]
    [InlineData("ps", "PowerShell", Matcher.Initials)]
    [InlineData("shell", "PowerShell", Matcher.WordPrefix)]
    [InlineData("pad", "Notepad", Matcher.Substring)]
    [InlineData("ntpd", "Notepad", Matcher.Fuzzy)]
    public void Each_kind_of_match_lands_in_its_tier(string query, string name, int tier)
    {
        var score = Matcher.Score(query, name);
        var tiers = new[] { Matcher.Exact, Matcher.Prefix, Matcher.WordPrefix, Matcher.Words, Matcher.Initials, Matcher.Substring, Matcher.Fuzzy, 0 };
        var at = Array.IndexOf(tiers, tier);
        var above = at == 0 ? int.MaxValue : tiers[at - 1];
        Assert.InRange(score, tiers[at + 1] + 1, above - 1);
    }

    [Theory]
    [InlineData("xyz", "Notepad")]
    [InlineData("dapeton", "Notepad")]
    [InlineData("z", "Calculator")]
    public void No_match_scores_zero(string query, string name) => Assert.Equal(0, Matcher.Score(query, name));

    [Fact]
    public void Case_and_surrounding_spaces_dont_matter() =>
        Assert.Equal(Matcher.Score("chrome", "Google Chrome"), Matcher.Score("  CHROME ", "Google Chrome"));

    [Fact]
    public void Shorter_names_win_a_prefix_tie() =>
        Assert.True(Matcher.Score("word", "Word") > Matcher.Score("word", "WordPad"));

    [Fact]
    public void A_prefix_beats_a_match_inside_the_name() =>
        Assert.True(Matcher.Score("term", "Terminal") > Matcher.Score("term", "Windows Terminal"));

    [Fact]
    public void Word_starts_include_capitals_after_small_letters() =>
        Assert.Equal([0, 5], Matcher.WordStarts("PowerShell"));
}
