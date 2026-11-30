using Launcher;

namespace Launcher.Tests;

public class FileIconKeyTests
{
    private const FileAttributes OnlineOnly = (FileAttributes)0x400000;

    [Fact]
    public void FilesOfATypeShareItsIcon()
    {
        Assert.Equal(".pdf", FileIconKey.For(@"C:\u\Docs\Report.PDF", FileAttributes.Archive));
        Assert.Equal(".pdf", FileIconKey.For(@"C:\u\other.pdf", FileAttributes.Archive));
        Assert.Equal(".", FileIconKey.For(@"C:\u\Makefile", FileAttributes.Archive));
    }

    [Fact]
    public void OnlineOnlyFilesShareTheirTypeIcon() =>
        Assert.Equal(".docx", FileIconKey.For(@"C:\u\OneDrive\Plan.docx", FileAttributes.Archive | OnlineOnly));

    [Theory]
    [InlineData(@"C:\u\Tools\app.exe")]
    [InlineData(@"C:\u\Desktop\Editor.lnk")]
    [InlineData(@"C:\u\Desktop\Site.url")]
    [InlineData(@"C:\u\art\logo.ico")]
    public void ProgramsAndShortcutsHaveTheirOwn(string path) =>
        Assert.Equal(path, FileIconKey.For(path, FileAttributes.Archive));

    [Fact]
    public void OnlineOnlyProgramsShowTheirTypeIconRatherThanDownloading()
    {
        Assert.Equal(".exe", FileIconKey.For(@"C:\u\OneDrive\setup.exe", FileAttributes.Archive | OnlineOnly));
        Assert.Equal(".lnk", FileIconKey.For(@"C:\u\OneDrive\Editor.lnk", FileAttributes.Archive | FileAttributes.Offline));
    }

    [Fact]
    public void PlainFoldersShareOne() =>
        Assert.Equal(FileIconKey.Folder, FileIconKey.For(@"C:\u\Projects", FileAttributes.Directory));

    [Theory]
    [InlineData(FileAttributes.Directory | FileAttributes.ReadOnly)]
    [InlineData(FileAttributes.Directory | FileAttributes.System)]
    public void CustomisedFoldersHaveTheirOwn(FileAttributes attributes) =>
        Assert.Equal(@"C:\u\Downloads", FileIconKey.For(@"C:\u\Downloads", attributes));

    [Theory]
    [InlineData(".pdf", true)]
    [InlineData(".", true)]
    [InlineData(FileIconKey.Folder, true)]
    [InlineData(@"C:\u\Tools\app.exe", false)]
    [InlineData(@"\\server\share\Downloads", false)]
    public void KindsAreToldFromPaths(string key, bool isKind) => Assert.Equal(isKind, FileIconKey.IsKind(key));

    [Fact]
    public void TheIndexListsTheIconsItNeedsKindsFirstThenItsOwnNewestFirst()
    {
        var now = DateTime.UtcNow;
        var builder = new FileIndexBuilder();
        builder.Add(@"C:\u", "Report.PDF", isFolder: false, now, FileAttributes.Archive);
        builder.Add(@"C:\u", "other.pdf", isFolder: false, now, FileAttributes.Archive);
        builder.Add(@"C:\u", "Makefile", isFolder: false, now, FileAttributes.Archive);
        builder.Add(@"C:\u", "Projects", isFolder: true, now);
        builder.Add(@"C:\u", "Downloads", isFolder: true, now.AddDays(-1), FileAttributes.ReadOnly);
        builder.Add(@"C:\u\Tools", "old.exe", isFolder: false, now.AddDays(-30), FileAttributes.Archive);
        builder.Add(@"C:\u\Tools", "new.exe", isFolder: false, now, FileAttributes.Archive);
        builder.Add(@"C:\u\OneDrive", "cloud.exe", isFolder: false, now, FileAttributes.Archive | OnlineOnly);
        var index = new FileIndex();
        index.Replace(builder);

        var keys = index.IconKeys(maxOwn: 2);

        Assert.Equal(6, keys.Count);
        Assert.Equivalent(new[] { ".pdf", ".", FileIconKey.Folder, ".exe" }, keys.Take(4).ToArray(), strict: true);
        Assert.Equal([@"C:\u\Tools\new.exe", @"C:\u\Downloads"], keys.Skip(4).ToArray());
    }

    [Fact]
    public void TheIndexKeepsAttributes()
    {
        var builder = new FileIndexBuilder();
        builder.Add(@"C:\u", "Downloads", isFolder: true, DateTime.UtcNow, FileAttributes.Directory | FileAttributes.ReadOnly);
        builder.Add(@"C:\u", "Plan.docx", isFolder: false, DateTime.UtcNow, FileAttributes.Archive | OnlineOnly);
        var index = new FileIndex();
        index.Replace(builder);
        var hits = index.Search("do", 10, DateTime.UtcNow).ToDictionary(h => h.Name, h => h.Attributes);
        Assert.Equal(FileAttributes.Directory | FileAttributes.ReadOnly, hits["Downloads"]);
        Assert.Equal(FileAttributes.Archive | OnlineOnly, hits["Plan.docx"]);
    }
}
