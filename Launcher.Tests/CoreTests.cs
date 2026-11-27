using Launcher;

namespace Launcher.Tests;

public class ShortcutTests
{
    [Theory]
    [InlineData("Alt+Space", Shortcut.Alt, 0x20u)]
    [InlineData("ctrl + shift + k", Shortcut.Ctrl | Shortcut.Shift, (uint)'K')]
    [InlineData("Win+F2", Shortcut.Win, 0x71u)]
    [InlineData("Control+1", Shortcut.Ctrl, (uint)'1')]
    public void Parses(string text, uint modifiers, uint key)
    {
        Assert.True(Shortcut.TryParse(text, out var shortcut));
        Assert.Equal(new Shortcut(modifiers, key), shortcut);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Space")]
    [InlineData("Alt+")]
    [InlineData("Hyper+Space")]
    [InlineData("Alt+Banana")]
    [InlineData("Alt+F25")]
    public void Rejects(string text) => Assert.False(Shortcut.TryParse(text, out _));
}

public class PlacementTests
{
    [Fact]
    public void Centred_and_a_little_above_the_middle()
    {
        var box = Placement.Place(new Box(0, 0, 1920, 1040), 680, 476);
        Assert.Equal(620, box.X);
        Assert.Equal((int)Math.Round((1040 - 476) * 0.3), box.Y);
    }

    [Fact]
    public void Respects_a_monitor_offset() =>
        Assert.Equal(new Box(1920 + 620, 100 + 169, 680, 476), Placement.Place(new Box(1920, 100, 1920, 1040), 680, 476));

    [Fact]
    public void Never_bigger_than_the_work_area() =>
        Assert.Equal(new Box(0, 0, 600, 400), Placement.Place(new Box(0, 0, 600, 400), 680, 476));
}

public class AppFilterTests
{
    [Theory]
    [InlineData("Notepad", @"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe", true)]
    [InlineData("Calculator", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", true)]
    [InlineData("Uninstall Foo", @"C:\Foo\unins000.exe", false)]
    [InlineData("Read Me", @"C:\Foo\readme.txt", false)]
    [InlineData("Foo Help", @"C:\Foo\help.chm", false)]
    [InlineData("", "x", false)]
    public void Keeps_apps_and_drops_the_rest(string name, string id, bool kept) => Assert.Equal(kept, AppFilter.Keep(name, id));
}

public class UsageBookTests
{
    private static readonly DateTime Now = new(2026, 11, 27);

    [Fact]
    public void Unused_has_no_bonus() => Assert.Equal(0, new UsageBook().Bonus("x", Now));

    [Fact]
    public void Recent_use_counts_more_than_old_use()
    {
        var recent = new UsageBook();
        recent.Record("x", Now);
        var old = new UsageBook();
        old.Record("x", Now.AddDays(-60));
        Assert.True(recent.Bonus("x", Now) > old.Bonus("x", Now));
    }

    [Fact]
    public void Bonus_is_capped()
    {
        var usage = new UsageBook();
        for (var i = 0; i < 500; i++) usage.Record("x", Now);
        Assert.Equal(UsageBook.MaxBonus, usage.Bonus("x", Now));
    }

    [Fact]
    public void Survives_a_save_and_load()
    {
        var path = Path.Combine(Path.GetTempPath(), $"launcher-usage-{Guid.NewGuid():N}.json");
        try
        {
            var usage = new UsageBook();
            usage.Record("Chrome", Now);
            usage.Save(path);
            Assert.Equal(usage.Bonus("chrome", Now), UsageBook.Load(path).Bonus("CHROME", Now));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_broken_file_loads_as_empty()
    {
        var path = Path.Combine(Path.GetTempPath(), $"launcher-usage-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ not json");
        try
        {
            Assert.Equal(0, UsageBook.Load(path).Bonus("x", Now));
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class AppListFileTests
{
    [Fact]
    public void Survives_a_save_and_load_and_drops_what_the_filter_would()
    {
        var path = Path.Combine(Path.GetTempPath(), $"launcher-apps-{Guid.NewGuid():N}.json");
        try
        {
            AppListFile.Save(path, [new("calc", "Calculator"), new("x", "Uninstall X"), new("quit", "Quit", EntryKind.Command)]);
            Assert.Equal([new AppEntry("calc", "Calculator")], AppListFile.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_missing_or_broken_file_loads_as_empty()
    {
        var path = Path.Combine(Path.GetTempPath(), $"launcher-apps-{Guid.NewGuid():N}.json");
        Assert.Empty(AppListFile.Load(path));
        File.WriteAllText(path, "[{");
        try
        {
            Assert.Empty(AppListFile.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
