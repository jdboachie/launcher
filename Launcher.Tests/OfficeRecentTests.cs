using Launcher;

namespace Launcher.Tests;

public class OfficeRecentTests
{
    private const string Kumasi =
        "https://contoso.sharepoint.com/sites/global/facilities/Shared%20Documents/Facilities%20Ghana/Records/Kumasi/Kumasi%20Seating%20Arrangement.xlsx";

    private static readonly DateTime Now = new(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ACloudDocumentIsNamedByItsAddress()
    {
        var document = OfficeRecent.FromInternetShortcut("[InternetShortcut]\r\nURL=" + Kumasi + "\r\n", Now);
        Assert.NotNull(document);
        Assert.Equal("Kumasi Seating Arrangement", document.Name);
        Assert.Equal(Kumasi, document.Target);
        Assert.False(document.IsFolder);
    }

    [Fact]
    public void AnAddressEndingInASlashIsAFolder()
    {
        var document = OfficeRecent.FromInternetShortcut("[InternetShortcut]\nURL=https://contoso.sharepoint.com/sites/x/Shared%20Documents/Kumasi/\n", Now);
        Assert.NotNull(document);
        Assert.Equal("Kumasi", document.Name);
        Assert.True(document.IsFolder);
        Assert.Equal(FileIconKey.Folder, FileIconKey.For(document.Target, document.Attributes));
    }

    [Theory]
    [InlineData("[InternetShortcut]\nIconIndex=0\n")]
    [InlineData("[InternetShortcut]\nURL=file:///C:/secret.txt\n")]
    [InlineData("[InternetShortcut]\nURL=https://contoso.sharepoint.com/\n")]
    public void ShortcutsWithoutADocumentAreLeftOut(string text) => Assert.Null(OfficeRecent.FromInternetShortcut(text, Now));

    [Fact]
    public void ACloudDocumentShowsItsTypeIcon() =>
        Assert.Equal(".xlsx", FileIconKey.For(Kumasi, FileAttributes.Normal));

    [Fact]
    public void ADocumentInBothListsIsListedOnceWithWhatEachKnows()
    {
        var home = new RecentDocument("Kumasi.xlsx", "https://contoso.sharepoint.com/sites/a/Shared%20Documents/Kumasi.xlsx",
            false, Now.AddDays(-3), "SharePoint", "Amos edited this");
        var office = new RecentDocument("Kumasi.xlsx", "https://contoso.sharepoint.com/sites/a/Shared Documents/Kumasi.xlsx?web=1",
            false, Now);
        var other = new RecentDocument("Plan.docx", "https://contoso.sharepoint.com/sites/a/Shared%20Documents/Plan.docx", false, Now);

        var merged = OfficeRecent.Merge([home, home], [office, other]);

        Assert.Equal(2, merged.Count);
        var kumasi = Assert.Single(merged, d => d.Name == "Kumasi.xlsx");
        Assert.Equal(home.Target, kumasi.Target);
        Assert.Equal("Amos edited this", kumasi.Activity);
        Assert.Equal(Now, kumasi.Opened);
    }

    [Fact]
    public void ItsFolderIsTheAddressUpToTheLastSlash()
    {
        Assert.Equal("https://contoso.sharepoint.com/sites/global/facilities/Shared%20Documents/Facilities%20Ghana/Records/Kumasi/",
            OfficeRecent.ParentUrl(Kumasi));
        Assert.Equal("https://contoso.sharepoint.com/a/", OfficeRecent.ParentUrl("https://contoso.sharepoint.com/a/Kumasi/"));
    }

    [Theory]
    [InlineData(Kumasi, "ms-excel:ofe|u|" + Kumasi)]
    [InlineData("https://contoso.sharepoint.com/a/Notes.DOCX", "ms-word:ofe|u|https://contoso.sharepoint.com/a/Notes.DOCX")]
    [InlineData("https://contoso.sharepoint.com/a/Deck.pptx", "ms-powerpoint:ofe|u|https://contoso.sharepoint.com/a/Deck.pptx")]
    [InlineData("https://contoso.sharepoint.com/a/photo.png", null)]
    [InlineData("https://contoso.sharepoint.com/a/Kumasi/", null)]
    public void OfficeDocumentsOpenInTheirDesktopApp(string url, string? uri) => Assert.Equal(uri, OfficeRecent.DesktopUri(url));

    [Fact]
    public void SearchFindsThemByNameScoredLikeFiles()
    {
        var documents = new[]
        {
            new RecentDocument("Kumasi Seating Arrangement.xlsx", Kumasi, false, Now),
            new RecentDocument("Kumasi", "https://contoso.sharepoint.com/a/Kumasi/", true, Now.AddDays(-60)),
            new RecentDocument("Budget.xlsx", "https://contoso.sharepoint.com/a/Budget.xlsx", false, Now),
        };

        var hits = OfficeRecent.Search(documents, "kumasi seat", Now);

        var hit = Assert.Single(hits);
        Assert.Equal(Kumasi, hit.Path);
        Assert.Equal(FileMatch.Score(["kumasi", "seat"], hit.Name) + FileIndex.MaxRecencyBonus - FileIndex.FilePenalty, hit.Score, 6);
        Assert.Equal(2, OfficeRecent.Search(documents, "kumasi", Now).Count);
        Assert.Empty(OfficeRecent.Search(documents, "  ", Now));
    }

    [Theory]
    [InlineData("https://x.sharepoint.com/a.docx", true)]
    [InlineData("HTTP://x/a.docx", true)]
    [InlineData(@"C:\u\a.docx", false)]
    [InlineData(@"\\server\share\a.docx", false)]
    public void WebAddressesAreToldFromPaths(string target, bool isWeb) => Assert.Equal(isWeb, OfficeRecent.IsWeb(target));

    [Fact]
    public void TheNewestDocumentsComeFirst()
    {
        var newest = OfficeRecent.Newest(
        [
            new RecentDocument("Old.docx", @"C:\Old.docx", false, Now.AddDays(-3)),
            new RecentDocument("New.docx", @"C:\New.docx", false, Now),
            new RecentDocument("Mid.docx", @"C:\Mid.docx", false, Now.AddDays(-1)),
        ], 2);
        Assert.Equal(["New.docx", "Mid.docx"], newest.Select(h => h.Name));
    }
}
