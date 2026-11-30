using Launcher;

namespace Launcher.Tests;

public class WebSearchTests
{
    private const string Google = "https://www.google.com/search?q=%s";

    [Fact]
    public void TheWordsGoWhereThePlaceholderIs() =>
        Assert.Equal("https://www.google.com/search?q=kumasi%20seating%20%26%20plan", WebSearch.Url(Google, "  kumasi seating & plan "));

    [Theory]
    [InlineData("")]
    [InlineData("https://www.google.com/search")]
    [InlineData("file:///C:/%s")]
    [InlineData("not a url %s")]
    public void ASettingThatCantSearchOffersNothing(string template) => Assert.Null(WebSearch.Url(template, "words"));

    [Fact]
    public void NothingTypedOffersNothing() => Assert.Null(WebSearch.Url(Google, "   "));

    [Theory]
    [InlineData("https://www.google.com/search?q=x", "google.com")]
    [InlineData("https://duckduckgo.com/?q=x", "duckduckgo.com")]
    public void TheRowSaysWhichSiteSearches(string url, string site) => Assert.Equal(site, WebSearch.Site(url));

    [Fact]
    public void WebSearchIsOnByDefault() => Assert.NotNull(WebSearch.Url(new AppSettings().WebSearch, "words"));
}
