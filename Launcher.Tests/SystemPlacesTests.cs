using Launcher;

namespace Launcher.Tests;

public class SystemPlacesTests
{
    private static List<string> Found(string query, IEnumerable<SystemPlace>? places = null) =>
        SystemPlaces.Search(places ?? SystemPlaces.Known, query).Select(h => h.Place.Name).ToList();

    [Fact]
    public void FileExplorersPlacesAreKnown()
    {
        var names = SystemPlaces.Known.Select(p => p.Name).ToList();
        Assert.Contains("This PC", names);
        Assert.Contains("Recycle Bin", names);
        Assert.Contains("Network", names);
        Assert.Contains("Home", names);
        Assert.Contains("Gallery", names);
    }

    [Fact]
    public void EachOpensByItsShellName() =>
        Assert.All(SystemPlaces.Known, p => Assert.StartsWith("shell:", p.Target));

    [Theory]
    [InlineData("recycle", "Recycle Bin")]
    [InlineData("bin", "Recycle Bin")]
    [InlineData("this pc", "This PC")]
    [InlineData("pc", "This PC")]
    [InlineData("gall", "Gallery")]
    public void APlaceIsFoundByItsName(string query, string name) => Assert.Equal(name, Found(query).First());

    [Theory]
    [InlineData("trash", "Recycle Bin")]
    [InlineData("my computer", "This PC")]
    [InlineData("computer", "This PC")]
    [InlineData("quick access", "Home")]
    public void APlaceIsFoundByTheWordsPeopleUseForIt(string query, string name) => Assert.Equal(name, Found(query).First());

    [Fact]
    public void ByNameRanksAboveByAnotherWord()
    {
        var byName = SystemPlaces.Search(SystemPlaces.Known, "recycle bin").Single().Score;
        var byWord = SystemPlaces.Search(SystemPlaces.Known, "trash").Single().Score;
        Assert.True(byName > byWord);
    }

    [Fact]
    public void APlaceRanksJustBelowAnAppThatMatchesAsWell() =>
        Assert.Equal(Matcher.Exact - SystemPlaces.Penalty, SystemPlaces.Search(SystemPlaces.Known, "gallery").Single().Score);

    [Fact]
    public void NothingTypedFindsNothing() => Assert.Empty(Found(" "));

    [Fact]
    public void ANameThatDoesntFitFindsNothing() => Assert.Empty(Found("zzz"));

    [Fact]
    public void UseRaisesAPlace()
    {
        var home = SystemPlaces.Known.Single(p => p.Name == "Home").Target;
        var plain = SystemPlaces.Search(SystemPlaces.Known, "home").Single().Score;
        var used = SystemPlaces.Search(SystemPlaces.Known, "home", t => t == home ? 20 : 0).Single().Score;
        Assert.Equal(plain + 20, used);
    }

    [Fact]
    public void InAnotherLanguageItsNameIsTheShellsAndItsEnglishNameStillFindsIt()
    {
        // As in German: "Papierkorb" for the Recycle Bin.
        var german = SystemPlaces.Named(SystemPlaces.Known, t => t == "shell:RecycleBinFolder" ? "Papierkorb" : null);
        Assert.Equal("Papierkorb", Found("papier", german).Single());
        Assert.Equal("Papierkorb", Found("recycle", german).Single());
        Assert.Equal("This PC", german.Single(p => p.Target == "shell:MyComputerFolder").Name);
    }

    [Fact]
    public void InEnglishNothingChanges() =>
        // The shell's names are the English ones: no English name added again as another word.
        Assert.Equal(SystemPlaces.Known, SystemPlaces.Named(SystemPlaces.Known, t => SystemPlaces.Known.Single(p => p.Target == t).Name));
}
