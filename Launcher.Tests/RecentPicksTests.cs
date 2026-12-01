using Launcher;

namespace Launcher.Tests;

public class RecentPicksTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0);

    private static readonly AppEntry Teams = new("teams", "Microsoft Teams");
    private static readonly AppEntry Budget = new(@"C:\Users\jo\Documents\Budget.xlsx", "Budget.xlsx", EntryKind.File);
    private static readonly AppEntry Projects = new(@"C:\Users\jo\Projects", "Projects", EntryKind.Folder);
    private static readonly AppEntry NightLight = new("ms-settings:nightlight", "Night light", EntryKind.Setting);
    private static readonly AppEntry RecycleBin = new("shell:RecycleBinFolder", "Recycle Bin", EntryKind.Place);

    private static string[] Ids(RecentPicks picks, int count = 3) => picks.Latest(count, _ => true).Select(p => p.Id).ToArray();

    [Fact]
    public void WhatsPickedAfterSearchingIsRecent()
    {
        var picks = new RecentPicks();
        picks.Record("bud", Budget, Now);
        Assert.Equal([Budget.Id], Ids(picks));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void WhatsPickedWithNothingTypedIsntASearch(string query)
    {
        var picks = new RecentPicks();
        picks.Record(query, Budget, Now);
        Assert.Empty(Ids(picks));
    }

    [Theory]
    [InlineData(EntryKind.Command)]
    [InlineData(EntryKind.Mail)]
    [InlineData(EntryKind.Person)]
    public void OnlyThingsToOpenAgainAreKept(EntryKind kind)
    {
        var picks = new RecentPicks();
        picks.Record("shut", new AppEntry("power:shutdown", "Shut down", kind), Now);
        Assert.Empty(Ids(picks));
    }

    [Fact]
    public void AppsFilesFoldersSettingsAndPlacesAreKept()
    {
        var picks = new RecentPicks();
        foreach (var entry in new[] { Teams, Budget, Projects, NightLight, RecycleBin }) picks.Record("x", entry, Now);
        Assert.Equal(5, Ids(picks, 10).Length);
    }

    [Fact]
    public void TheNewestComeFirst()
    {
        var picks = new RecentPicks();
        picks.Record("bud", Budget, Now.AddMinutes(-2));
        picks.Record("night", NightLight, Now.AddMinutes(-1));
        picks.Record("teams", Teams, Now);
        Assert.Equal([Teams.Id, NightLight.Id, Budget.Id], Ids(picks));
    }

    [Fact]
    public void SomethingPickedAgainMovesUpAndShowsOnce()
    {
        var picks = new RecentPicks();
        picks.Record("bud", Budget, Now.AddMinutes(-2));
        picks.Record("teams", Teams, Now.AddMinutes(-1));
        picks.Record("budget", Budget, Now);
        Assert.Equal([Budget.Id, Teams.Id], Ids(picks));
    }

    [Fact]
    public void OnlyAsManyAsAskedForAreGiven()
    {
        var picks = new RecentPicks();
        foreach (var entry in new[] { Teams, Budget, Projects, NightLight }) picks.Record("x", entry, Now);
        Assert.Equal(3, Ids(picks, 3).Length);
    }

    [Fact]
    public void WhatsGoneSinceIsSkipped()
    {
        var picks = new RecentPicks();
        picks.Record("bud", Budget, Now.AddMinutes(-2));
        picks.Record("proj", Projects, Now.AddMinutes(-1));
        picks.Record("teams", Teams, Now);
        Assert.Equal([Teams.Id, Budget.Id], picks.Latest(3, p => p.Id != Projects.Id).Select(p => p.Id));
    }

    [Fact]
    public void APickKeepsWhatItsRowNeeds()
    {
        var picks = new RecentPicks();
        picks.Record("bud", Budget, Now);
        Assert.Equal(new RecentPick(Budget.Id, Budget.Name, EntryKind.File, Now), picks.Latest(1, _ => true).Single());
    }

    [Fact]
    public void OnlyTheLatestFewAreKept()
    {
        var picks = new RecentPicks();
        for (var i = 0; i < RecentPicks.Kept + 5; i++) picks.Record("x", new AppEntry($"app{i}", $"App {i}"), Now.AddMinutes(i));
        var kept = picks.Latest(100, _ => true);
        Assert.Equal(RecentPicks.Kept, kept.Count);
        Assert.Equal("app24", kept[0].Id);
    }

    [Fact]
    public void TheyreSavedAndReadBack()
    {
        var path = Path.Combine(Path.GetTempPath(), $"recent-{Guid.NewGuid()}.json");
        try
        {
            var picks = new RecentPicks();
            picks.Record("bud", Budget, Now.AddMinutes(-1));
            picks.Record("teams", Teams, Now);
            picks.Save(path);
            Assert.Equal(picks.Latest(5, _ => true), RecentPicks.Load(path).Latest(5, _ => true));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AFileThatCantBeReadIsNoRecentPicks()
    {
        var path = Path.Combine(Path.GetTempPath(), $"recent-{Guid.NewGuid()}.json");
        File.WriteAllText(path, "{ not json");
        try
        {
            Assert.Empty(RecentPicks.Load(path).Latest(5, _ => true));
            Assert.Empty(RecentPicks.Load(path + ".missing").Latest(5, _ => true));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheyLeadTheAppsWithoutRepeatingThem()
    {
        AppEntry outlook = new("outlook", "Outlook");
        Assert.Equal(["budget", "teams", "outlook"],
            RecentPicks.Lead(["budget", "teams"], [Teams, outlook], e => e.Id));
    }
}
