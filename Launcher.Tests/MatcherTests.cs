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
    [InlineData("ntpd", "Notepad", Matcher.Guess)]
    [InlineData("outlpok", "Outlook", Matcher.Guess)]
    public void Each_kind_of_match_lands_in_its_tier(string query, string name, int tier)
    {
        var score = Matcher.Score(query, name);
        var tiers = new[] { Matcher.Exact, Matcher.Prefix, Matcher.WordPrefix, Matcher.Words, Matcher.Initials, Matcher.Substring, Matcher.Guess, 0 };
        var at = Array.IndexOf(tiers, tier);
        var above = at == 0 ? int.MaxValue : tiers[at - 1];
        Assert.InRange(score, tiers[at + 1] + 1, above - 1);
    }

    [Theory]
    [InlineData("xyz", "Notepad")]
    [InlineData("dapeton", "Notepad")]
    [InlineData("z", "Calculator")]
    [InlineData("cak", "Calculator")]
    [InlineData("putlook", "Outlook")]
    [InlineData("outpqok", "Outlook")]
    [InlineData("ouylpok", "Outlook")]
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

    [Theory]
    [InlineData("outlpok", "Outlook")] // a wrong letter
    [InlineData("outllook", "Outlook")] // an extra one
    [InlineData("otulook", "Outlook")] // two swapped
    [InlineData("outlookk", "Outlook")] // past the end
    [InlineData("calcl", "Calculator")] // in the start of a name
    [InlineData("termnial", "Windows Terminal")] // in the start of a word in it
    [InlineData("visul studio", "Visual Studio Code")] // across words
    [InlineData("visaul stuido", "Visual Studio Code")] // two typos, in eight letters or more
    public void A_typo_still_finds_the_name(string query, string name) => Assert.True(Matcher.Score(query, name) > 0);

    [Theory]
    [InlineData("ntpd", "Notepad")]
    [InlineData("ab", "Axxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxb")]
    [InlineData("outlpok", "Outlook")]
    [InlineData("visaul stuido", "Visual Studio Code")]
    public void Guesses_rank_below_every_match_found_as_typed(string query, string name)
    {
        var score = Matcher.Score(query, name);
        Assert.True(score > 0);
        Assert.False(Matcher.IsAsTyped(score));
    }

    [Fact]
    public void A_typo_close_to_a_name_beats_letters_scattered_across_another() =>
        Assert.True(Matcher.Score("teasm", "Microsoft Teams") > Matcher.Score("teasm", "Intel® Graphics Command Center"));

    [Theory]
    [InlineData("ntpd", "Notepad")] // letters dropped inside a word
    [InlineData("utlook", "Outlook")] // the first one dropped
    [InlineData("pwsh", "PowerShell")] // on into the next word, at its start
    public void Letters_dropped_from_a_name_beat_a_typo(string query, string name) =>
        Assert.True(Matcher.Score(query, name) > Matcher.Score("outlpok", "Outlook"));

    [Fact]
    public void Letters_landing_where_words_start_beat_letters_inside_them() =>
        Assert.True(Matcher.Score("vsco", "Visual Studio Code") > Matcher.Score("vsco", "Advisor Console"));

    [Fact]
    public void Letters_in_order_are_found_where_they_fit_best_not_just_first() =>
        // Taken leftmost, "c" would be inside "Account"; best, it's where "Control" starts, as in the shorter name.
        Assert.True(Matcher.Score("cset", "Account Control Settings") >= Matcher.Score("cset", "Control Settings") - 40);

    [Fact]
    public void Typos_can_be_left_out() =>
        Assert.Equal(0, Matcher.Score("outlpok", "Outlook", forgiveTypos: false));

    [Fact]
    public void One_typo_beats_two() =>
        Assert.True(Matcher.Score("visul studio", "Visual Studio Code") > Matcher.Score("visaul stuido", "Visual Studio Code"));

    [Fact]
    public void A_typo_in_the_names_start_beats_one_in_a_later_word() =>
        Assert.True(Matcher.Score("termnial", "Terminal") > Matcher.Score("termnial", "Windows Terminal"));
}
