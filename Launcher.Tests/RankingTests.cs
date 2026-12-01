using Launcher;

namespace Launcher.Tests;

public class RankingTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0);

    private static readonly AppEntry[] Apps =
    [
        new("calc", "Calculator"),
        new("chrome", "Google Chrome"),
        new("code", "Visual Studio Code"),
        new("notepad", "Notepad"),
        new("quit", "Quit Launcher", EntryKind.Command),
    ];

    private static string[] Names(IEnumerable<AppEntry> entries) => entries.Select(e => e.Name).ToArray();

    [Fact]
    public void Empty_query_lists_apps_a_to_z_without_commands() =>
        Assert.Equal(["Calculator", "Google Chrome", "Notepad", "Visual Studio Code"], Names(Ranking.Rank("", Apps, new UsageBook(), Now)));

    [Fact]
    public void Empty_query_puts_used_apps_first()
    {
        var usage = new UsageBook();
        usage.Record("notepad", Now);
        Assert.Equal("Notepad", Ranking.Rank(" ", Apps, usage, Now)[0].Name);
    }

    [Fact]
    public void Only_matches_are_listed() =>
        Assert.Equal(["Visual Studio Code"], Names(Ranking.Rank("vsc", Apps, new UsageBook(), Now)));

    [Fact]
    public void Commands_show_when_searched() =>
        Assert.Equal(["Quit Launcher"], Names(Ranking.Rank("quit", Apps, new UsageBook(), Now)));

    [Fact]
    public void Use_lifts_a_weaker_match_over_a_stronger_one()
    {
        // "c": Calculator is a prefix match, Google Chrome only a word's prefix.
        Assert.Equal("Calculator", Ranking.Rank("c", Apps, new UsageBook(), Now)[0].Name);

        var usage = new UsageBook();
        for (var i = 0; i < 20; i++) usage.Record("chrome", Now);
        Assert.Equal("Google Chrome", Ranking.Rank("c", Apps, usage, Now)[0].Name);
    }

    private static readonly AppEntry[] Office =
    [
        new("paint", "Paint"),
        new("powerpoint", "PowerPoint"),
        new("teams", "Microsoft Teams"),
        new("temp", "Core Temp"),
    ];

    [Fact]
    public void A_name_typed_with_a_typo_is_found() =>
        Assert.Equal(["Microsoft Teams"], Names(Ranking.Rank("teasm", Office, new UsageBook(), Now)));

    [Fact]
    public void Typos_arent_offered_beside_a_name_found_as_typed() =>
        Assert.Equal(["Paint"], Names(Ranking.Rank("paint", Office, new UsageBook(), Now)));

    [Fact]
    public void Letters_in_order_are_a_guess_too_so_typos_are_still_offered_beside_them() =>
        Assert.Equal(["Tea Smart", "Microsoft Teams"], Names(Ranking.Rank("teasm", [new("tea", "Tea Smart"), .. Office], new UsageBook(), Now)));

    [Fact]
    public void A_close_typo_ranks_above_letters_scattered_across_a_name() =>
        Assert.Equal(["Microsoft Teams", "Intel® Graphics Command Center"],
            Names(Ranking.Rank("teasm", [new("intel", "Intel® Graphics Command Center"), .. Office], new UsageBook(), Now)));

    private static readonly Dictionary<string, string[]> Words = new()
    {
        ["chrome"] = ["browser", "web browser"],
        ["notepad"] = ["text editor"],
        ["quit"] = ["exit"],
    };

    private static string[] Find(string query, params AppEntry[] more) =>
        Names(Ranking.Rank(query, [.. Apps, .. more], new UsageBook(), Now, Words));

    [Theory]
    [InlineData("browser")]
    [InlineData("brow")]
    [InlineData("web")]
    public void An_app_is_found_by_its_words(string query) => Assert.Equal(["Google Chrome"], Find(query));

    [Fact]
    public void A_word_of_several_is_found_by_any_word_in_it() => Assert.Equal(["Notepad"], Find("editor"));

    [Fact]
    public void Commands_are_found_by_their_words() => Assert.Equal(["Quit Launcher"], Find("exit"));

    [Fact]
    public void A_name_beats_the_same_match_on_a_word() =>
        Assert.Equal(["Browser", "Google Chrome"], Find("browser", new AppEntry("browser-app", "Browser")));

    [Theory]
    [InlineData("brwsr")] // letters in order
    [InlineData("browsre")] // a typo
    [InlineData("rowser")] // inside a word
    public void Words_are_found_only_as_typed_not_guessed_at(string query) => Assert.Empty(Find(query));
}
