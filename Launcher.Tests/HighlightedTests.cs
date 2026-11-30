using Launcher;

namespace Launcher.Tests;

public class HighlightedTests
{
    private static string Marked(Highlighted text) =>
        string.Concat(text.Pieces().Select(p => p.Match ? $"[{p.Text}]" : p.Text));

    [Fact]
    public void AWordTypedIsMarkedWhereItStartsAWord() =>
        Assert.Equal("Q4 [Bon]us plan", Marked(Highlighted.Of("Q4 Bonus plan", "bon")));

    [Fact]
    public void InsideAWordIsntMarked() =>
        // The search finds words by their start, so "port" didn't find "Report".
        Assert.Equal("Report on the [Port]", Marked(Highlighted.Of("Report on the Port", "port")));

    [Fact]
    public void EveryWordTypedIsMarkedEverywhere() =>
        Assert.Equal("[Bonus] [brea]kdown: [bonus] [brea]k", Marked(Highlighted.Of("Bonus breakdown: bonus break", "brea bonus")));

    [Fact]
    public void WordsAreSplitAsTheSearchSplitsThem() =>
        Assert.Equal("Release [BP]-[26].[2] notes", Marked(Highlighted.Of("Release BP-26.2 notes", "bp-26.2")));

    [Fact]
    public void OfTwoWordsThatFitTheLongerIsMarked() =>
        Assert.Equal("[Bonuses]", Marked(Highlighted.Of("Bonuses", "bon bonuses")));

    [Fact]
    public void NothingTypedMarksNothing() =>
        Assert.Equal("Bonus", Marked(Highlighted.Of("Bonus", "")));

    [Fact]
    public void TheLeadIsKeptApart()
    {
        var heading = Highlighted.Of("Re: Bonus", "bonus", lead: "Abena Mensah");
        Assert.Equal("Abena Mensah", heading.Lead);
        Assert.Equal("Re: [Bonus]", Marked(heading));
    }
}
