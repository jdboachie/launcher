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
