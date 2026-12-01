using Launcher;

namespace Launcher.Tests;

public class ResultsStatusTests
{
    [Fact]
    public void RowsNeedNoMessage() => Assert.Null(ResultsStatus.Empty(rows: 3, query: "word", failure: null));

    [Fact]
    public void NothingFoundForWhatsTypedSaysNoResults() => Assert.Equal("No results", ResultsStatus.Empty(0, "zzz", null));

    [Fact]
    public void NothingTypedAndNothingFoundSaysNothing() => Assert.Null(ResultsStatus.Empty(0, "  ", null));

    [Theory]
    [InlineData("bonus")]
    [InlineData("")]
    public void ASearchThatFailedSaysSoInsteadOfNoResults(string query) =>
        Assert.Equal("Mail can't be searched", ResultsStatus.Empty(0, query, "Mail can't be searched"));

    [Fact]
    public void AFailureWithRowsShownIsLeftToTheFooter() => Assert.Null(ResultsStatus.Empty(2, "bonus", "Mail can't be searched"));

    [Fact]
    public void TheFooterSaysWhatJustFailedFirst() =>
        Assert.Equal("Couldn't open “Word”",
            ResultsStatus.Footer(problem: "Alt+Space is taken", failure: "Couldn't open “Word”", busy: "Searching mail…", hasApps: true));

    [Fact]
    public void ThenAStandingProblem() =>
        Assert.Equal("Alt+Space is taken", ResultsStatus.Footer("Alt+Space is taken", null, "Searching mail…", true));

    [Fact]
    public void ThenWhatItsBusyWith() => Assert.Equal("Searching mail…", ResultsStatus.Footer("", null, "Searching mail…", false));

    [Fact]
    public void ThenReadingTheAppsTheFirstTime() => Assert.Equal("Reading apps…", ResultsStatus.Footer("", null, null, hasApps: false));

    [Fact]
    public void OtherwiseNothing() => Assert.Equal("", ResultsStatus.Footer("", null, null, hasApps: true));
}
