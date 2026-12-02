using Launcher;

namespace Launcher.Tests;

public class SearchModeTests
{
    [Theory]
    [InlineData("mail:", SearchMode.Mail, "")]
    [InlineData("Mail:bonus", SearchMode.Mail, "bonus")]
    [InlineData("email: bonus plan", SearchMode.Mail, "bonus plan")]
    [InlineData("files:report", SearchMode.Files, "report")]
    [InlineData("file:", SearchMode.Files, "")]
    [InlineData("apps:word", SearchMode.Apps, "word")]
    [InlineData("settings:night", SearchMode.Settings, "night")]
    [InlineData("run:cmd /k dir", SearchMode.Run, "cmd /k dir")]
    public void AModesNameAndAColonEntersIt(string text, SearchMode mode, string rest)
    {
        var parsed = SearchModes.Parse(text);
        Assert.NotNull(parsed);
        Assert.Equal(mode, parsed.Value.Mode);
        Assert.Null(parsed.Value.Role);
        Assert.Equal(rest, parsed.Value.Text);
    }

    [Theory]
    [InlineData("from:", MailRole.From, "")]
    [InlineData("From: abena", MailRole.From, "abena")]
    [InlineData("to:kofi o", MailRole.To, "kofi o")]
    public void FromAndToStartAMailFilter(string text, MailRole role, string name)
    {
        var parsed = SearchModes.Parse(text);
        Assert.NotNull(parsed);
        Assert.Equal(SearchMode.Mail, parsed.Value.Mode);
        Assert.Equal(role, parsed.Value.Role);
        Assert.Equal(name, parsed.Value.Text);
    }

    [Theory]
    [InlineData(SearchMode.Apps, null, "apps:")]
    [InlineData(SearchMode.Files, null, "files:")]
    [InlineData(SearchMode.Mail, null, "mail:")]
    [InlineData(SearchMode.Settings, null, "settings:")]
    [InlineData(SearchMode.Mail, MailRole.From, "from:")]
    [InlineData(SearchMode.Mail, MailRole.To, "to:")]
    [InlineData(SearchMode.Run, null, "run:")]
    public void AModeIsTaughtByWhatYouTypeToEnterIt(SearchMode mode, MailRole? role, string shortcut)
    {
        Assert.Equal(shortcut, SearchModes.Shortcut(mode, role));
        var parsed = SearchModes.Parse(shortcut);
        Assert.NotNull(parsed);
        Assert.Equal((mode, role), (parsed.Value.Mode, parsed.Value.Role));
    }

    [Fact]
    public void EveryModeAndFilterIsOffered() => Assert.Equal(
        [(SearchMode.Apps, null), (SearchMode.Files, null), (SearchMode.Mail, null), (SearchMode.Mail, MailRole.From),
            (SearchMode.Mail, MailRole.To), (SearchMode.Settings, null), (SearchMode.Run, null)],
        SearchModes.Offered.Select(o => (o.Mode, o.Role)));

    [Theory]
    [InlineData(SearchMode.Mail, null, "Search mail")]
    [InlineData(SearchMode.Mail, MailRole.From, "Search mail from someone")]
    [InlineData(SearchMode.Mail, MailRole.To, "Search mail to someone")]
    [InlineData(SearchMode.Settings, null, "Search settings")]
    [InlineData(SearchMode.Run, null, "Run a command")]
    public void AnOfferSaysWhatItSearches(SearchMode mode, MailRole? role, string name) =>
        Assert.Equal(name, SearchModes.Offered.Single(o => o.Mode == mode && o.Role == role).Name);

    [Theory]
    [InlineData("ma", SearchMode.Mail, null)]
    [InlineData("MAIL", SearchMode.Mail, null)]
    [InlineData(" em", SearchMode.Mail, null)]
    [InlineData("fi", SearchMode.Files, null)]
    [InlineData("files", SearchMode.Files, null)]
    [InlineData("ap", SearchMode.Apps, null)]
    [InlineData("set", SearchMode.Settings, null)]
    [InlineData("fr", SearchMode.Mail, MailRole.From)]
    [InlineData("to", SearchMode.Mail, MailRole.To)]
    [InlineData("ru", SearchMode.Run, null)]
    public void TypingTheStartOfAModesNameSuggestsIt(string query, SearchMode mode, MailRole? role)
    {
        var suggested = Assert.Single(SearchModes.Suggest(query));
        Assert.Equal((mode, role), (suggested.Mode, suggested.Role));
    }

    [Theory]
    [InlineData("")]
    [InlineData("m")] // one letter starts too much
    [InlineData("mail:")] // already entering it
    [InlineData("mail bonus")]
    [InlineData("mailx")]
    [InlineData("word")]
    public void AnythingElseSuggestsNoMode(string query) => Assert.Empty(SearchModes.Suggest(query));

    [Theory]
    [InlineData("search mail", "Search mail", "Search mail from someone", "Search mail to someone")]
    [InlineData("  Search   MAIL ", "Search mail", "Search mail from someone", "Search mail to someone")]
    [InlineData("search mail f", "Search mail from someone")]
    [InlineData("search f", "Search files")]
    [InlineData("run", "Run a command")]
    [InlineData("search", "Search apps", "Search files", "Search mail", "Search mail from someone", "Search mail to someone", "Search settings")]
    public void TypingAnOffersNameFindsIt(string query, params string[] names) =>
        Assert.Equal(names, SearchModes.Named(query).Select(o => o.Name));

    [Theory]
    [InlineData("se")] // the first word isn't typed in full: it starts too much
    [InlineData("searc")]
    [InlineData("search x")]
    [InlineData("mail")]
    public void AnythingElseNamesNoOffer(string query) => Assert.Empty(SearchModes.Named(query));

    [Theory]
    [InlineData("people:")]
    [InlineData("person:abena")]
    public void ThereIsNoPeopleMode(string text) => Assert.Null(SearchModes.Parse(text));

    [Theory]
    [InlineData("mail")]
    [InlineData("re: bonus")]
    [InlineData(":mail")]
    [InlineData(" mail:")]
    [InlineData("mailbox:")]
    [InlineData(@"c:\users")]
    public void AnythingElseIsASearch(string text) => Assert.Null(SearchModes.Parse(text));

    [Fact]
    public void ABadgeSaysTheModesName() => Assert.Equal("Mail", SearchModes.Name(SearchMode.Mail));
}
