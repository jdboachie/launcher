using Launcher;

namespace Launcher.Tests;

public class SettingsCatalogTests
{
    private const string SearchData = """
        <?xml version="1.0" encoding="utf-8"?>
        <PCSettings>
          <SearchableContent>
            <Filename>AAA_NightLight</Filename>
            <ApplicationInformation>
              <FontFamily>Settings Fluent Icons</FontFamily>
              <Glyph>&#xE770;</Glyph>
              <FontFilePath>%WINDIR%\SystemResources\SettingsIcons.ttf</FontFilePath>
            </ApplicationInformation>
            <SettingIdentity>
              <SettingPaths>
                <Path><PageID>SettingsPagePCSystemDisplay</PageID><GroupID>NightLight</GroupID></Path>
              </SettingPaths>
            </SettingIdentity>
            <SettingInformation>
              <Description>@{windows?ms-resource://Windows.UI.SettingsAppThreshold/SearchResources/NightLight/Description}</Description>
              <HighKeywords>@{windows?ms-resource://Windows.UI.SettingsAppThreshold/SearchResources/NightLight/HighKeywords}</HighKeywords>
            </SettingInformation>
          </SearchableContent>
          <SearchableContent>
            <Filename>AAA_Proxy</Filename>
            <ApplicationInformation>
              <FontFamily>Segoe Fluent Icons</FontFamily>
              <Glyph>&#xE774;</Glyph>
            </ApplicationInformation>
            <SettingIdentity>
              <PageID>SettingsPageNetworkProxy</PageID>
            </SettingIdentity>
            <SettingInformation>
              <Description>Change proxy settings.</Description>
              <Keywords>@@shell32.dll,-1@shell32.dll,-2</Keywords>
            </SettingInformation>
          </SearchableContent>
          <SearchableContent>
            <Filename>Classic_{1BDB99DF-3832-49D6-9AE0-52105DB568DA}</Filename>
            <SettingIdentity>
              <PageID>{1206F5F1-0569-412C-8FEC-3204630DFB70}</PageID>
            </SettingIdentity>
            <SettingInformation>
              <Description>@shell32.dll,-24405</Description>
            </SettingInformation>
          </SearchableContent>
          <SearchableContent>
            <Filename>AAA_Unreadable</Filename>
            <SettingIdentity>
              <PageID>SettingsPageAbout</PageID>
            </SettingIdentity>
            <SettingInformation>
              <Description>@{windows?ms-resource://gone}</Description>
            </SettingInformation>
          </SearchableContent>
        </PCSettings>
        """;

    private static string? Resolve(string reference) => reference switch
    {
        _ when reference.EndsWith("NightLight/Description}") => "Night light settings",
        _ when reference.EndsWith("NightLight/HighKeywords}") => "blue light;warm colors; night mode",
        "@shell32.dll,-1" => "internet settings",
        "@shell32.dll,-2" => "lan",
        "@shell32.dll,-24405" => "Credential Manager",
        _ => null,
    };

    private static readonly SettingsPage Display = new("Display", "System", "ms-settings:display", ["SettingsPagePCSystemDisplay"], ["screen"]);
    private static readonly SettingsPage NightLight = new("Night light", "System", "ms-settings:nightlight", [], []);
    private static readonly SettingsPage Proxy = new("Proxy", "Network & internet", "ms-settings:network-proxy", ["SettingsPageNetworkProxy"], []);

    [Fact]
    public void SettingsAreNamedInTheUsersLanguage()
    {
        var settings = SettingsCatalog.ParseSearchData(SearchData, Resolve);
        var night = Assert.Single(settings, s => s.Id == "AAA_NightLight");
        Assert.Equal("Night light settings", night.Name);
        Assert.Equal(["blue light", "warm colors", "night mode"], night.Keywords);
        Assert.Equal(["SettingsPagePCSystemDisplay"], night.PageIds);
    }

    [Fact]
    public void AListOfReferencesIsReadAsOneListOfKeywordsAndANameLosesItsFullStop()
    {
        var proxy = Assert.Single(SettingsCatalog.ParseSearchData(SearchData, Resolve), s => s.Id == "AAA_Proxy");
        Assert.Equal("Change proxy settings", proxy.Name);
        Assert.Equal(["internet settings", "lan"], proxy.Keywords);
    }

    [Fact]
    public void ASettingHasItsGlyphInItsFont()
    {
        var settings = SettingsCatalog.ParseSearchData(SearchData, Resolve);
        Assert.Equal(new SettingIcon("", "Segoe Fluent Icons"), settings.Single(s => s.Id == "AAA_Proxy").Icon);

        // A font of the Settings app's own is found by its file, wherever Windows is.
        var windows = Environment.GetEnvironmentVariable("WINDIR");
        Assert.Equal(new SettingIcon("", $@"{windows}\SystemResources\SettingsIcons.ttf#Settings Fluent Icons"),
            settings.Single(s => s.Id == "AAA_NightLight").Icon);
    }

    [Fact]
    public void APageHasTheIconItsSettingsShare()
    {
        var settings = new[]
        {
            new WindowsSetting("a", "Change brightness", [], ["SettingsPagePCSystemDisplay"], new SettingIcon("", "Segoe Fluent Icons")),
            new WindowsSetting("b", "Night light settings", [], ["SettingsPagePCSystemDisplay"], new SettingIcon("", "Segoe Fluent Icons")),
            new WindowsSetting("c", "Odd one", [], ["SettingsPagePCSystemDisplay"], new SettingIcon("", "Segoe Fluent Icons")),
        };
        var entries = SettingsCatalog.Build([Display, NightLight], settings);
        Assert.Equal(new SettingIcon("", "Segoe Fluent Icons"), entries.Single(e => e.Name == "Display").Icon);
        Assert.Equal("", entries.Single(e => e.Name == "Odd one").Icon?.Glyph);
        // Night light has no settings of its own in the data, so no icon: the row shows the Settings gear.
        Assert.Null(entries.Single(e => e.Name == "Night light").Icon);
    }

    [Fact]
    public void ControlPanelsAndUnreadableSettingsAreLeftOut()
    {
        var ids = SettingsCatalog.ParseSearchData(SearchData, Resolve).Select(s => s.Id);
        Assert.Equal(["AAA_NightLight", "AAA_Proxy"], ids);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml")]
    [InlineData("<PCSettings><SearchableContent /></PCSettings>")]
    public void BrokenSearchDataReadsAsNoSettings(string xml) => Assert.Empty(SettingsCatalog.ParseSearchData(xml, Resolve));

    [Fact]
    public void ASettingOpensItsPage()
    {
        var entries = SettingsCatalog.Build([Display, Proxy], SettingsCatalog.ParseSearchData(SearchData, Resolve));
        var night = Assert.Single(entries, e => e.Name == "Night light settings");
        Assert.Equal("ms-settings:display", night.Target);
        Assert.Equal(@"System\Display", night.Detail);
        Assert.Equal(SettingKind.Setting, night.Kind);

        var page = Assert.Single(entries, e => e.Name == "Proxy");
        Assert.Equal("Network & internet", page.Detail);
        Assert.Equal(SettingKind.Page, page.Kind);
    }

    [Fact]
    public void SettingsOnPagesNotListedAreLeftOut()
    {
        var entries = SettingsCatalog.Build([Proxy], SettingsCatalog.ParseSearchData(SearchData, Resolve));
        Assert.DoesNotContain(entries, e => e.Name == "Night light settings");
    }

    [Fact]
    public void ASettingNamedLikeAPageIsLeftOut()
    {
        var settings = new[] { new WindowsSetting("a", "Proxy", [], ["SettingsPageNetworkProxy"]), new WindowsSetting("b", "proxy", [], ["SettingsPageNetworkProxy"]) };
        var entries = SettingsCatalog.Build([Proxy], settings);
        Assert.Single(entries);
    }

    [Fact]
    public void EveryPageHasItsOwnAddress()
    {
        var uris = SettingsPages.All.Select(p => p.Uri).ToList();
        Assert.Equal(uris.Count, uris.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(uris, u => Assert.StartsWith("ms-settings:", u));
    }

    [Fact]
    public void EachPageIdBelongsToOnePage()
    {
        var ids = SettingsPages.All.SelectMany(p => p.PageIds).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void PagesInAnAreaSayWhichArea()
    {
        var entries = SettingsCatalog.Build(SettingsPages.All, []);
        Assert.Equal("System", entries.Single(e => e.Name == "Display").Detail);
        Assert.Equal("", entries.Single(e => e.Name == "Windows Update").Detail);
    }

    private static SettingsSearch Search(params SettingEntry[] extra) =>
        new(SettingsCatalog.Build([Display, NightLight, Proxy], SettingsCatalog.ParseSearchData(SearchData, Resolve)).Concat(extra));

    [Fact]
    public void AllListsEveryEntryMostUsedFirstThenByName()
    {
        var search = Search();
        var all = search.All(id => id == search.Search("proxy", 1)[0].Entry.Id ? 10 : 0).Select(e => e.Name).ToList();
        Assert.Equal(search.Count, all.Count);
        Assert.Equal("Proxy", all[0]);
        Assert.Equal(all.Skip(1).Order(StringComparer.CurrentCultureIgnoreCase), all.Skip(1));
    }

    [Fact]
    public void APageRanksAboveASettingThatMatchesAsWell()
    {
        var names = Search().Search("night", 10).Select(h => h.Entry.Name).ToList();
        Assert.Equal(["Night light", "Night light settings"], names);
    }

    [Fact]
    public void SettingsAreFoundByTheirKeywordsBelowThoseFoundByName()
    {
        var hits = Search().Search("screen", 10);
        var display = Assert.Single(hits);
        Assert.Equal("Display", display.Entry.Name);
        Assert.Equal(Matcher.Exact - SettingsSearch.WordPenalty - SettingsSearch.Penalty, display.Score);

        Assert.Equal("Night light settings", Assert.Single(Search().Search("warm", 10)).Entry.Name);
    }

    [Fact]
    public void OnlyWordStartsMatch()
    {
        // "ght" is inside "Night light" but starts no word; "light" starts one.
        Assert.Empty(Search().Search("ght", 10));
        Assert.Equal(2, Search().Search("light", 10).Count);
        Assert.Equal("Change proxy settings", Search().Search("change prox", 10).Single().Entry.Name);
    }

    [Fact]
    public void SettingsRankBelowAnAppThatMatchesAsWell()
    {
        var display = Search().Search("display", 10).First();
        Assert.Equal("Display", display.Entry.Name);
        Assert.Equal(Matcher.Exact - SettingsSearch.Penalty, display.Score);
    }

    [Fact]
    public void UseLiftsASetting()
    {
        var hits = Search().Search("night", 10, id => id == "setting:AAA_NightLight" ? 20 : 0);
        Assert.Equal("Night light settings", hits[0].Entry.Name);
    }

    [Fact]
    public void ControlPanelItemsAreFoundByName()
    {
        var mouse = new SettingEntry("::{mouse}", "Mouse", "::{mouse}", "Control Panel", SettingKind.ControlPanel, []);
        var hit = Assert.Single(Search(mouse).Search("mou", 10));
        Assert.Equal("Control Panel", hit.Entry.Detail);
    }

    [Fact]
    public void ANameTypedOutInFullComesFirst()
    {
        var hits = Search().Search("night light", 10);
        Assert.Equal("Night light", hits[0].Entry.Name);
        Assert.Equal(Matcher.Exact - SettingsSearch.Penalty, hits[0].Score);
        Assert.Equal("Night light settings", hits[1].Entry.Name);
    }

    [Fact]
    public void SettingsAreSearchedFromThreeLetters()
    {
        Assert.Equal(["Night light"], Search().Search("ni", 10).Select(h => h.Entry.Name));
        Assert.Equal(["Night light", "Night light settings"], Search().Search("nig", 10).Select(h => h.Entry.Name));
    }

    [Fact]
    public void InSettingsModeSettingsAreSearchedFromOneLetter() =>
        Assert.Equal(["Night light", "Night light settings"], Search().Search("n", 10, settingMinLength: 1).Select(h => h.Entry.Name));

    [Fact]
    public void ASettingFoundByAKeywordRanksBelowOneFoundByName()
    {
        var mono = new SettingEntry("setting:mono", "Mono audio", "ms-settings:easeofaccess-audio", "Settings · Audio", SettingKind.Setting, ["bluetooth"]);
        var bluetooth = new SettingEntry("setting:bt", "Change Bluetooth settings", "ms-settings:bluetooth", "Settings · Bluetooth & devices", SettingKind.Setting, []);
        var hits = new SettingsSearch([mono, bluetooth]).Search("bluetooth", 10);
        Assert.Equal(["Change Bluetooth settings", "Mono audio"], hits.Select(h => h.Entry.Name));
        Assert.True(hits[1].Score < Matcher.Words - SettingsSearch.Penalty);
    }

    [Fact]
    public void AtMostTheBestAreReturned() => Assert.Single(Search().Search("night", 1));

    [Fact]
    public void TheCatalogIsKeptForTheSameDataAndLanguageOnly()
    {
        var path = Path.Combine(Path.GetTempPath(), $"launcher-settings-{Guid.NewGuid():N}.json");
        try
        {
            var settings = SettingsCatalog.ParseSearchData(SearchData, Resolve);
            SettingsCatalogFile.Save(path, @"C:\Windows\x.xml", 42, "en-US", settings);

            var loaded = SettingsCatalogFile.Load(path, @"c:\windows\X.xml", 42, "en-US");
            Assert.NotNull(loaded);
            Assert.Equal(settings.Select(s => s.Name), loaded.Select(s => s.Name));
            Assert.Equal(settings[0].Keywords, loaded[0].Keywords);

            Assert.Null(SettingsCatalogFile.Load(path, @"C:\Windows\x.xml", 43, "en-US"));
            Assert.Null(SettingsCatalogFile.Load(path, @"C:\Windows\x.xml", 42, "fr-FR"));
            Assert.Null(SettingsCatalogFile.Load(path + ".missing", @"C:\Windows\x.xml", 42, "en-US"));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
