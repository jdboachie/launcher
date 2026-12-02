using Launcher;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Launcher.Tests;

public class ShortcutTests
{
    [Theory]
    [InlineData("Alt+Space", (uint)(HOT_KEY_MODIFIERS.MOD_ALT), (ushort)VIRTUAL_KEY.VK_SPACE)]
    [InlineData("ctrl + shift + k", (uint)(HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_SHIFT), (ushort)VIRTUAL_KEY.VK_K)]
    [InlineData("Win+F2", (uint)(HOT_KEY_MODIFIERS.MOD_WIN), (ushort)VIRTUAL_KEY.VK_F2)]
    [InlineData("Control+1", (uint)(HOT_KEY_MODIFIERS.MOD_CONTROL), (ushort)VIRTUAL_KEY.VK_1)]
    [InlineData("Win", (uint)(HOT_KEY_MODIFIERS.MOD_WIN), (ushort)0)]
    [InlineData(" windows ", (uint)(HOT_KEY_MODIFIERS.MOD_WIN), (ushort)0)]
    public void Parses(string text, uint modifiers, ushort key)
    {
        Assert.True(Shortcut.TryParse(text, out var shortcut));
        Assert.Equal(new Shortcut((HOT_KEY_MODIFIERS)modifiers, (VIRTUAL_KEY)key), shortcut);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Space")]
    [InlineData("Alt+")]
    [InlineData("Hyper+Space")]
    [InlineData("Alt+Banana")]
    [InlineData("Alt+F25")]
    [InlineData("Alt")]
    [InlineData("Win+")]
    public void Rejects(string text) => Assert.False(Shortcut.TryParse(text, out _));
}

public class WinKeyTapTests
{
    private const VIRTUAL_KEY LeftWin = VIRTUAL_KEY.VK_LWIN;
    private const VIRTUAL_KEY RightWin = VIRTUAL_KEY.VK_RWIN;
    private const VIRTUAL_KEY E = VIRTUAL_KEY.VK_E;
    private const VIRTUAL_KEY Shift = VIRTUAL_KEY.VK_SHIFT;
    private const VIRTUAL_KEY R = VIRTUAL_KEY.VK_R;

    [Fact]
    public void TapOnItsOwn()
    {
        var tap = new WinKeyTap();
        tap.KeyDown(LeftWin);
        Assert.Equal(KeyVerdict.Tap, tap.KeyUp(LeftWin));
    }

    [Fact]
    public void HeldDownRepeatsStillATap()
    {
        var tap = new WinKeyTap();
        tap.KeyDown(RightWin);
        tap.KeyDown(RightWin);
        tap.KeyDown(RightWin);
        Assert.Equal(KeyVerdict.Tap, tap.KeyUp(RightWin));
    }

    [Fact]
    public void ShortcutIsNotATap()
    {
        var tap = new WinKeyTap();
        tap.KeyDown(LeftWin);
        tap.KeyDown(E);
        Assert.Equal(KeyVerdict.Pass, tap.KeyUp(E));
        Assert.Equal(KeyVerdict.Pass, tap.KeyUp(LeftWin));
    }

    [Fact]
    public void KeyHeldBeforeWinDoesNotCount()
    {
        var tap = new WinKeyTap();
        tap.KeyDown(Shift);
        tap.KeyDown(LeftWin);
        Assert.Equal(KeyVerdict.Tap, tap.KeyUp(LeftWin));
    }

    [Fact]
    public void NextTapAfterAShortcut()
    {
        var tap = new WinKeyTap();
        tap.KeyDown(LeftWin);
        tap.KeyDown(E);
        tap.KeyUp(LeftWin);
        tap.KeyDown(LeftWin);
        Assert.Equal(KeyVerdict.Tap, tap.KeyUp(LeftWin));
    }

    [Fact]
    public void ReleaseWithoutPressIsNotATap() => Assert.Equal(KeyVerdict.Pass, new WinKeyTap().KeyUp(LeftWin));
    [Fact]
    public void WinRIsTakenForRun()
    {
        var tap = new WinKeyTap(takeRun: true);
        Assert.Equal(KeyVerdict.Pass, tap.KeyDown(LeftWin));
        Assert.Equal(KeyVerdict.Run, tap.KeyDown(R));
        Assert.Equal(KeyVerdict.Take, tap.KeyDown(R)); // held, it repeats: run once
        Assert.Equal(KeyVerdict.Take, tap.KeyUp(R));
        Assert.Equal(KeyVerdict.Pass, tap.KeyUp(LeftWin)); // a shortcut, not a tap
    }

    [Fact]
    public void RLetGoAfterWinIsStillTaken()
    {
        var tap = new WinKeyTap(takeRun: true);
        tap.KeyDown(RightWin);
        tap.KeyDown(R);
        Assert.Equal(KeyVerdict.Pass, tap.KeyUp(RightWin));
        Assert.Equal(KeyVerdict.Take, tap.KeyUp(R));
        Assert.Equal(KeyVerdict.Pass, tap.KeyDown(R));
    }

    [Fact]
    public void WinRGivenBackGoesThroughToWindows()
    {
        var tap = new WinKeyTap(takeRun: true);
        tap.KeyDown(LeftWin);
        Assert.Equal(KeyVerdict.Run, tap.KeyDown(R));
        tap.GiveBack();
        Assert.Equal(KeyVerdict.Pass, tap.KeyDown(R));
        Assert.Equal(KeyVerdict.Pass, tap.KeyUp(R));
    }

    [Fact]
    public void WinRIsLeftToWindowsUnlessTaken()
    {
        var tap = new WinKeyTap();
        tap.KeyDown(LeftWin);
        Assert.Equal(KeyVerdict.Pass, tap.KeyDown(R));
        Assert.Equal(KeyVerdict.Pass, tap.KeyUp(R));
    }

    [Fact]
    public void RIsTakenOnlyRightAfterWin()
    {
        var tap = new WinKeyTap(takeRun: true);
        Assert.Equal(KeyVerdict.Pass, tap.KeyDown(R));
        tap.KeyUp(R);
        tap.KeyDown(LeftWin);
        tap.KeyDown(Shift);
        Assert.Equal(KeyVerdict.Pass, tap.KeyDown(R)); // Win+Shift+R is another shortcut
    }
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

public class AppWindowMatcherTests
{
    private static readonly AppWindowMatcher Matcher = new([
        new AppEntry("Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "Terminal"),
        new AppEntry("Chrome", "Google Chrome", Program: @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
        new AppEntry("Microsoft.AutoGenerated.{1}", "Node.js command prompt", Program: @"C:\Windows\System32\cmd.exe"),
        new AppEntry("Microsoft.AutoGenerated.{2}", "Developer Command Prompt", Program: @"C:\Windows\System32\cmd.exe"),
        new AppEntry("launcher:quit", "Quit Launcher", EntryKind.Command),
    ]);

    [Fact]
    public void By_app_id() => Assert.Equal("Microsoft.WindowsTerminal_8wekyb3d8bbwe!App",
        Matcher.Match("microsoft.windowsterminal_8wekyb3d8bbwe!app", @"C:\Program Files\WindowsApps\Terminal\WindowsTerminal.exe"));

    [Fact]
    public void By_program_without_an_app_id() =>
        Assert.Equal("Chrome", Matcher.Match(null, @"c:\program files\google\chrome\application\CHROME.EXE"));

    [Fact]
    public void An_app_id_of_its_own_is_not_the_program_app() =>
        Assert.Null(Matcher.Match("Chrome._crx_abcdef", @"C:\Program Files\Google\Chrome\Application\chrome.exe"));

    [Fact]
    public void A_program_several_apps_start_matches_none() => Assert.Null(Matcher.Match(null, @"C:\Windows\System32\cmd.exe"));

    [Fact]
    public void Commands_and_unknown_windows_match_nothing()
    {
        Assert.Null(Matcher.Match("launcher:quit", null));
        Assert.Null(Matcher.Match(null, @"C:\Tools\other.exe"));
        Assert.Null(Matcher.Match(null, null));
    }
}
