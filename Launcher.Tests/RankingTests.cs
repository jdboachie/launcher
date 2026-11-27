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
}
