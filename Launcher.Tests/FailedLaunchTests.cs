using Launcher;

namespace Launcher.Tests;

public class FailedLaunchTests
{
    private static readonly SearchState Run = SearchState.Everything.Enter(SearchMode.Run, null);
    private static readonly SearchState Files = SearchState.Everything.Enter(SearchMode.Files, null);

    private static FailedLaunch Of(bool atOnce, bool open) =>
        FailedLaunch.Of("run:mstcs", "Couldn't find “mstcs”", atOnce, open, pickedFrom: (Run, "mstcs"), now: (Files, "budget"));

    [Fact]
    public void SoonAfterItsBackWhereItWasPicked()
    {
        var failed = Of(atOnce: true, open: false);
        Assert.True(failed.Shows(Run, "mstcs"));
        Assert.False(failed.Shows(SearchState.Everything, ""));
    }

    [Fact]
    public void WithTheLauncherOpenItsWhereYouAreNow()
    {
        var failed = Of(atOnce: true, open: true);
        Assert.True(failed.Shows(Files, "budget"));
        Assert.False(failed.Shows(Run, "mstcs"));
    }

    [Fact]
    public void LaterItLeadsTheEmptyListNextTime()
    {
        var failed = Of(atOnce: false, open: false);
        Assert.True(failed.Shows(SearchState.Everything, ""));
        Assert.False(failed.Shows(Run, "mstcs"));
    }

    [Theory]
    [InlineData("mstcs", true)]
    [InlineData(" mstcs ", true)]
    [InlineData("mstc", false)]
    [InlineData("mstsc", false)]
    public void ItShowsUntilWhatsTypedChanges(string query, bool shows) =>
        Assert.Equal(shows, Of(atOnce: true, open: false).Shows(Run, query));

    [Fact]
    public void TheSameFiltersAreTheSameSearch()
    {
        var from = SearchState.Everything.Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com");
        var again = SearchState.Everything.Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com");
        var failed = FailedLaunch.Of("mail:1", "Couldn't open “Bonus”", atOnce: true, open: false, (from, "bonus"), (SearchState.Everything, ""));
        Assert.True(failed.Shows(again, "bonus"));
        Assert.False(failed.Shows(again.Enter(SearchMode.Mail, MailRole.To).Pick("Kofi", "kofi@contoso.com"), "bonus"));
    }

    [Fact]
    public void ItsRowLeadsTheListInPlaceOfItsOwn() =>
        Assert.Equal(["run:mstcs!", "a", "b"], FailedLaunch.Lead(["a", "run:mstcs", "b"], "run:mstcs!", r => r.TrimEnd('!'), "run:mstcs"));

    [Fact]
    public void ItsRowLeadsAListThatDoesntHaveIt() =>
        Assert.Equal(["x", "a"], FailedLaunch.Lead(["a"], "x", r => r, "x"));
}
