using System.Diagnostics;
using Launcher;
using Xunit.Abstractions;

namespace Launcher.Tests;

public class FileMatchTests
{
    private static double Score(string query, string name) =>
        FileMatch.Score(query.Split(' ', StringSplitOptions.RemoveEmptyEntries), name);

    [Fact]
    public void EveryWordMustAppear()
    {
        Assert.True(Score("annual report", "2024 Annual Report.pdf") > 0);
        Assert.Equal(0, Score("annual budget", "2024 Annual Report.pdf"));
    }

    [Fact]
    public void BetterMatchesScoreHigher()
    {
        var exact = Score("budget", "Budget.xlsx");
        var prefix = Score("budget", "Budget 2025.xlsx");
        var word = Score("budget", "Team Budget.xlsx");
        var inside = Score("udge", "Team Budget.xlsx");
        Assert.True(exact > prefix && prefix > word && word > inside && inside > 0);
    }

    [Fact]
    public void WordsInOrderBeatWordsAnywhere()
    {
        Assert.Equal(Matcher.Words, Score("annual rep", "2024 Annual Report.pdf"));
        Assert.True(Score("rep annual", "2024 Annual Report.pdf") < Matcher.Words);
    }

    [Fact]
    public void ExtensionCanBeTyped() => Assert.Equal(Matcher.Exact, Score("notes.txt", "Notes.txt"));

    [Fact]
    public void OneLetterFindsOnlyNamesStartingWithIt()
    {
        Assert.True(Score("j", "Jude CV.pdf") > Matcher.WordPrefix);
        Assert.Equal(0, Score("j", "Node.js"));
        Assert.Equal(0, Score("j", "Project.docx"));
        Assert.True(Score("js", "Node.js") > 0);
    }
}

public class FileIndexTests(ITestOutputHelper output)
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime LongAgo = Now.AddYears(-1);

    /// <summary>An index of these paths; a trailing backslash makes it a folder.</summary>
    private static FileIndex Build(params string[] paths)
    {
        var builder = new FileIndexBuilder();
        foreach (var path in paths)
        {
            var isFolder = path.EndsWith(Path.DirectorySeparatorChar);
            var trimmed = Path.TrimEndingDirectorySeparator(path);
            builder.Add(Path.GetDirectoryName(trimmed), Path.GetFileName(trimmed), isFolder, LongAgo);
        }
        var index = new FileIndex();
        index.Replace(builder);
        return index;
    }

    private static List<string> Find(FileIndex index, string query, int limit = 10) =>
        index.Search(query, limit, Now).Select(h => h.Path).ToList();

    [Fact]
    public void FindsByNameAndRanks()
    {
        var index = Build(@"C:\u\Docs\Team Budget.xlsx", @"C:\u\Docs\Budget.xlsx", @"C:\u\Downloads\cat.png");
        Assert.Equal([@"C:\u\Docs\Budget.xlsx", @"C:\u\Docs\Team Budget.xlsx"], Find(index, "budget"));
        Assert.Empty(Find(index, "invoice"));
    }

    [Fact]
    public void FoldersAreFoundToo()
    {
        var hit = Assert.Single(Build(@"C:\u\Projects\", @"C:\u\notes.txt").Search("proj", 10, Now));
        Assert.True(hit.IsFolder);
        Assert.Equal(@"C:\u\Projects", hit.Path);
    }

    [Fact]
    public void RecentFilesRankHigher()
    {
        var builder = new FileIndexBuilder();
        builder.Add(@"C:\u", "report old.docx", false, LongAgo);
        builder.Add(@"C:\u", "report new.docx", false, Now.AddHours(-1));
        var index = new FileIndex();
        index.Replace(builder);
        Assert.Equal(@"C:\u\report new.docx", Find(index, "report")[0]);
    }

    [Fact]
    public void BonusLiftsAFile()
    {
        var index = Build(@"C:\u\a\plan.txt", @"C:\u\b\plan.txt");
        var hits = index.Search("plan", 10, Now, path => path.Contains(@"\b\") ? 100 : 0);
        Assert.Equal(@"C:\u\b\plan.txt", hits[0].Path);
    }

    [Fact]
    public void NarrowingAsYouTypeGivesTheSameAnswer()
    {
        var index = Build(@"C:\u\invoice march.pdf", @"C:\u\invoice april.pdf", @"C:\u\involved.txt");
        Assert.Equal(3, Find(index, "inv").Count);
        Assert.Equal(2, Find(index, "invoice").Count);
        Assert.Equal([@"C:\u\invoice march.pdf"], Find(index, "invoice mar"));
        // Back to a shorter query: everything again, not just what the last search matched.
        Assert.Equal(3, Find(index, "inv").Count);
    }

    [Fact]
    public void ChangesShowUpInTheNextSearch()
    {
        var index = Build(@"C:\u\a.txt");
        Assert.Empty(Find(index, "new"));
        index.Add(@"C:\u\new file.txt", isFolder: false, Now);
        Assert.Equal([@"C:\u\new file.txt"], Find(index, "new"));
        index.Rename(@"C:\u\new file.txt", @"C:\u\renamed.txt", isFolder: false, Now);
        Assert.Empty(Find(index, "new"));
        Assert.Equal([@"C:\u\renamed.txt"], Find(index, "renamed"));
        index.Remove(@"C:\u\renamed.txt");
        Assert.Empty(Find(index, "renamed"));
        Assert.Equal(1, index.Count);
    }

    [Fact]
    public void AddingTwiceKeepsOne()
    {
        var index = Build(@"C:\u\a.txt");
        index.Add(@"C:\u\a.txt", isFolder: false, Now);
        Assert.Equal(1, index.Count);
    }

    [Fact]
    public void RemovingAFolderRemovesWhatsInIt()
    {
        var index = Build(@"C:\u\Trip\", @"C:\u\Trip\day1.jpg", @"C:\u\Trip\Raw\day1.raw", @"C:\u\Tripod.txt");
        index.Remove(@"C:\u\Trip");
        Assert.Equal([@"C:\u\Tripod.txt"], Find(index, "trip"));
        Assert.Empty(Find(index, "day1"));
    }

    [Fact]
    public void RenamingAFolderMovesWhatsInIt()
    {
        var index = Build(@"C:\u\Trip\", @"C:\u\Trip\Raw\day1.raw");
        index.Rename(@"C:\u\Trip", @"C:\u\Italy 2026", isFolder: true, Now);
        Assert.Equal([@"C:\u\Italy 2026\Raw\day1.raw"], Find(index, "day1"));
        Assert.Equal([@"C:\u\Italy 2026"], Find(index, "italy"));
    }

    [Fact]
    public void SavesAndLoads()
    {
        var file = Path.Combine(Path.GetTempPath(), $"launcher-files-{Guid.NewGuid():N}.bin");
        try
        {
            var index = Build(@"C:\u\Trip\", @"C:\u\Trip\day1.jpg", @"C:\u\gone.txt");
            index.Remove(@"C:\u\gone.txt");
            index.Save(file);
            var loaded = FileIndex.Load(file);
            Assert.Equal(2, loaded.Count);
            Assert.Equal([@"C:\u\Trip\day1.jpg"], Find(loaded, "day1"));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void MissingCacheIsEmpty() =>
        Assert.Equal(0, FileIndex.Load(Path.Combine(Path.GetTempPath(), "no-such-launcher-cache.bin")).Count);

    /// <summary>A heavy user's half a million files must still search in a few milliseconds a keystroke.</summary>
    [Fact]
    public void FastOnALargeIndex()
    {
        var random = new Random(1);
        string[] words = ["report", "invoice", "photo", "notes", "budget", "draft", "final", "meeting", "scan", "project",
                          "summary", "plan", "data", "backup", "letter", "contract", "slides", "design", "export", "image"];
        var builder = new FileIndexBuilder();
        for (var i = 0; i < 500_000; i++)
        {
            var name = $"{words[random.Next(words.Length)]} {words[random.Next(words.Length)]} {random.Next(10_000)}.{(i % 3 == 0 ? "pdf" : "docx")}";
            builder.Add($@"C:\Users\me\Documents\Folder{i % 2000}", name, false, LongAgo.AddDays(random.Next(400)));
        }
        var index = new FileIndex();
        index.Replace(builder);
        index.Search("warm up", 20, Now);

        var times = new List<(string Query, double Ms)>();
        foreach (var query in new[] { "re", "rep", "repo", "report", "report b", "report bu", "report budget", "zzz" })
        {
            var watch = Stopwatch.StartNew();
            index.Search(query, 20, Now);
            times.Add((query, watch.Elapsed.TotalMilliseconds));
        }
        foreach (var (query, ms) in times) output.WriteLine($"{query,-15} {ms,6:F1} ms");
        // Generous for a loaded test machine; typically far less.
        Assert.All(times, t => Assert.True(t.Ms < 100, $"\"{t.Query}\" took {t.Ms:F1} ms"));
    }
}

public class FileScopeTests
{
    private static FileScope Scope(params string[] folders) =>
        new(new FileSearchSettings { Folders = [.. folders] });

    [Fact]
    public void ExpandsAndCleansFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal([home], Scope("%USERPROFILE%", home + Path.DirectorySeparatorChar, @"relative\path", "").Roots);
    }

    [Theory]
    [InlineData("node_modules", true)]
    [InlineData("AppData", true)]
    [InlineData(".git", true)]
    [InlineData(".vscode", true)]
    [InlineData("Documents", false)]
    [InlineData("Builder", false)]
    public void SkipsFoldersByName(string name, bool skipped) =>
        Assert.Equal(skipped, Scope(@"C:\u").SkipsFolder(name, FileAttributes.Directory));

    [Fact]
    public void SkipsHiddenFolders() =>
        Assert.True(Scope(@"C:\u").SkipsFolder("Secret", FileAttributes.Directory | FileAttributes.Hidden));

    [Theory]
    [InlineData(@"C:\u\Code\app\node_modules\left-pad\index.js", true)]
    [InlineData(@"C:\u\AppData\Local\temp.txt", true)]
    [InlineData(@"C:\u\Code\app\.git\HEAD", true)]
    [InlineData(@"C:\u\Code\app\src\build", false)] // a file named build, not inside one
    [InlineData(@"C:\u\Documents\notes.txt", false)]
    [InlineData(@"D:\elsewhere\notes.txt", true)]
    public void SkipsPathsInLeftOutFolders(string path, bool skipped) =>
        Assert.Equal(skipped, Scope(@"C:\u").SkipsPath(path));
}

public class SettingsFileTests
{
    [Fact]
    public void AddsNewSettingsToAnOlderFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"launcher-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(file, "{ \"Hotkey\": \"Alt+Space\", \"StartWithWindows\": false }");
            var settings = SettingsFile.Load(file);
            Assert.Equal("Alt+Space", settings.Hotkey);
            Assert.False(settings.StartWithWindows);
            Assert.True(settings.FileSearch.Enabled);
            Assert.Contains("FileSearch", File.ReadAllText(file));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
