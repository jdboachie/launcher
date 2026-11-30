namespace Launcher.Tests;

public class FileLocationTests
{
    private const string Home = @"C:\Users\jo";
    private static readonly string[] OneDrives = [@"C:\Users\jo\OneDrive - Contoso"];
    private static readonly string[] Roots = [Home, @"D:\Projects"];

    private const string Kumasi =
        "https://contoso.sharepoint.com/sites/global/facilities/Shared%20Documents/Facilities%20Ghana/Records/Kumasi/Seating.xlsx";

    private static string Of(string target, string? place = null, IReadOnlyList<CloudSite>? sites = null) =>
        FileLocation.Of(target, Home, OneDrives, Roots, place, sites).Path;

    [Theory]
    [InlineData(@"C:\Users\jo\Code\at\autoclock\docs", @"Code\at\autoclock")]
    [InlineData(@"C:\Users\jo\Downloads", "jo")]
    [InlineData(@"C:\Users\jo\OneDrive - Contoso\Documents", "OneDrive - Contoso")]
    [InlineData(@"C:\Users\jo\OneDrive - Contoso\Projects\2026\Plan.docx", @"OneDrive - Contoso\Projects\2026")]
    [InlineData(@"C:\Users\jo\OneDrive - Contoso Old\a.txt", "OneDrive - Contoso Old")]
    [InlineData(@"D:\Projects\site\README.md", @"Projects\site")]
    [InlineData(@"E:\Archive\old.zip", @"E:\Archive")]
    [InlineData(@"E:\old.zip", "E:")]
    public void AFileOnThisPCIsWrittenFromItsPlace(string path, string where) => Assert.Equal(where, Of(path));

    [Theory]
    [InlineData("https://contoso.sharepoint.com/sites/Quality/Shared%20Documents/Checklists/Review.docx", @"Quality\Checklists")]
    [InlineData("https://contoso.sharepoint.com/sites/hr-team/Policies/Leave.docx", @"Hr team\Policies")]
    [InlineData("https://contoso.sharepoint.com/Shared%20Documents/Plan.docx", "SharePoint")]
    [InlineData(Kumasi, @"Facilities\Facilities Ghana\Records\Kumasi")]
    [InlineData("https://contoso-my.sharepoint.com/personal/jo_contoso_com/Documents/Projects/Plan.docx", @"OneDrive\Projects")]
    [InlineData("https://contoso-my.sharepoint.com/personal/jo_contoso_com/Documents/Plan.docx", "OneDrive")]
    [InlineData("https://loop.cloud.microsoft/p/eyJ1IjoiaHR0cHM6Ly9", "Loop")]
    [InlineData("https://files.example.com/shared/Plan.docx", @"files.example.com\shared")]
    public void ADocumentInTheCloudIsInItsSiteOrOneDrive(string url, string where) => Assert.Equal(where, Of(url));

    [Fact]
    public void ASiteIsNamedByItsTitleWhereMicrosoft365SaysIt()
    {
        Assert.Equal(@"Facilities Global\Facilities Ghana\Records\Kumasi", Of(Kumasi, "SharePoint - Facilities Global"));
        CloudSite[] sites = [new("https://contoso.sharepoint.com/sites/global/facilities", "Facilities Global")];
        Assert.Equal(@"Facilities Global\Facilities Ghana\Records\Kumasi", Of(Kumasi, sites: sites));
    }

    [Fact]
    public void ASiteKnownByItsAddressEndsWhereItSays()
    {
        CloudSite[] sites = [new("https://contoso.sharepoint.com/sites/global", null)];
        Assert.Equal(@"Global\facilities\Shared Documents\Facilities Ghana\Records\Kumasi", Of(Kumasi, sites: sites));
    }

    [Theory]
    [InlineData("https://contoso-my.sharepoint.com/personal/amos_contoso_com/Documents/Plans/Kumasi.xlsx", "Amos's OneDrive",
        @"Amos's OneDrive\Plans")]
    [InlineData("https://contoso-my.sharepoint.com/personal/judith_contoso_com/Documents/Recordings/Training.mp4",
        "contoso-my.sharepoint.com", @"OneDrive\Recordings")]
    [InlineData("https://contoso-my.sharepoint.com/personal/judith_contoso_com/Documents/Meetings/Training.loop",
        "loop.cloud.microsoft", @"OneDrive\Meetings")]
    [InlineData("https://contoso.sharepoint.com/sites/Quality/Shared%20Documents/Review.docx", "SharePoint", "Quality")]
    public void APlaceIsNamedAsMicrosoft365NamesItUnlessThatsAnAddress(string url, string place, string where) =>
        Assert.Equal(where, Of(url, place));

    [Theory]
    [InlineData(@"Code\at\autoclock", "autoclock", @"Code\at")]
    [InlineData("Downloads", "Downloads", "")]
    [InlineData(@"E:\Archive", "Archive", "E:")]
    public void ItReadsNearestFirst(string path, string folder, string within)
    {
        var location = new FileLocation(path);
        Assert.Equal(folder, location.Folder);
        Assert.Equal(within, location.Within);
    }

    [Fact]
    public void ALongPathGivesUpTheFoldersFarthestFromBothEndsFirst() =>
        Assert.Equal(
            [@"Facilities Global\Ghana\Management\Space", @"Facilities Global\…\Management\Space", @"Facilities Global\…\Space"],
            new FileLocation(@"Facilities Global\Ghana\Management\Space\Records").WithinShortenings());

    [Theory]
    [InlineData(@"Code\at\autoclock")]
    [InlineData("Downloads")]
    public void AShortPathHasNothingToGiveUp(string path) =>
        Assert.Equal([new FileLocation(path).Within], new FileLocation(path).WithinShortenings());
}
