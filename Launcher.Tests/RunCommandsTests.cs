using Launcher;

namespace Launcher.Tests;

public class RunCommandsTests
{
    private const string Home = @"C:\Users\jo";
    private const string System32 = @"C:\Windows\System32";
    private const string Windows = @"C:\Windows";

    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        @"C:\Windows\System32\cmd.exe",
        @"C:\Windows\System32\services.msc",
        @"C:\Windows\System32\ping.exe",
        @"C:\Windows\regedit.exe",
        @"C:\Program Files\Tool\tool.exe",
        @"C:\Program Files",
        @"C:\Users\jo\Desktop",
    };

    private static readonly Dictionary<string, string> AppPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome.exe"] = @"C:\Program Files\Google\Chrome\Application\chrome.exe",
    };

    private static readonly RunTargets Targets = new(Files.Contains, Home, [System32, Windows], [".COM", ".EXE", ".BAT", ".CMD"],
        name => AppPaths.GetValueOrDefault(name), scheme => scheme is "ms-settings" or "https" or "mailto");

    // ---- Finding what's named ----

    [Theory]
    [InlineData("cmd", @"C:\Windows\System32\cmd.exe")]
    [InlineData("CMD.EXE", @"C:\Windows\System32\cmd.exe")]
    [InlineData("regedit", @"C:\Windows\regedit.exe")]
    [InlineData("services.msc", @"C:\Windows\System32\services.msc")]
    public void AProgramIsFoundOnThePath(string name, string path) => Assert.Equal(path, Targets.FindProgram(name), ignoreCase: true);

    [Theory]
    [InlineData("chrome")]
    [InlineData("chrome.exe")]
    public void AProgramIsFoundInAppPaths(string name) =>
        Assert.Equal(@"C:\Program Files\Google\Chrome\Application\chrome.exe", Targets.FindProgram(name));

    [Fact]
    public void AFileWithoutAnExtensionIsntAProgram()
    {
        var targets = new RunTargets(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\Git\bin\notepad", @"C:\Windows\notepad.exe" }.Contains,
            Home, [@"C:\Git\bin", Windows], [".EXE"], _ => null, _ => false);
        Assert.Equal(@"C:\Windows\notepad.exe", targets.FindProgram("notepad"));
    }

    [Fact]
    public void ANameEndingInADotIsntFoundWithoutIt()
    {
        // Windows drops a path's dots at the end: "code ." would be the folder "code" in your home.
        var targets = new RunTargets(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\Users\jo\code", @"C:\Users\jo\code ." }.Contains,
            Home, [System32], [".EXE"], _ => null, _ => false);
        Assert.Equal(new RunCommand(@"C:\Users\jo\code", "."), targets.Split("code ."));
    }

    [Theory]
    [InlineData("notaprogram")]
    [InlineData(@"System32\cmd")]
    [InlineData("Desktop")]
    public void WhatIsntAProgramOnThePathIsntFoundAsOne(string name) => Assert.Null(Targets.FindProgram(name));

    [Theory]
    [InlineData(@"C:\Program Files\Tool\tool.exe", @"C:\Program Files\Tool\tool.exe")]
    [InlineData(@"C:\Program Files\Tool\tool", @"C:\Program Files\Tool\tool.exe")]
    [InlineData("Desktop", @"C:\Users\jo\Desktop")]
    [InlineData("cmd", @"C:\Windows\System32\cmd.exe")]
    public void APathAFolderInYourHomeOrAProgramIsFound(string name, string path) => Assert.Equal(path, Targets.Find(name));

    // ---- Splitting what's typed ----

    [Theory]
    [InlineData("cmd /k dir", @"C:\Windows\System32\cmd.exe", "/k dir")]
    [InlineData("  ping   8.8.8.8 ", @"C:\Windows\System32\ping.exe", "8.8.8.8")]
    [InlineData(@"C:\Program Files\Tool\tool.exe --fast", @"C:\Program Files\Tool\tool.exe", "--fast")]
    [InlineData(@"C:\Program Files", @"C:\Program Files", "")]
    [InlineData("\"C:\\Program Files\\Tool\\tool.exe\" a \"b c\"", @"C:\Program Files\Tool\tool.exe", "a \"b c\"")]
    [InlineData("ms-settings:display", "ms-settings:display", "")]
    [InlineData("https://example.com/a?b=c", "https://example.com/a?b=c", "")]
    [InlineData("nothing here", "nothing", "here")]
    public void WhatsTypedIsSplitIntoWhatToOpenAndItsArguments(string text, string target, string arguments) =>
        Assert.Equal(new RunCommand(target, arguments), Targets.Split(text));

    // ---- When everyday search offers to run it ----

    [Theory]
    [InlineData("services.msc")]
    [InlineData("cmd.exe")]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"C:\Not\There\Yet")]
    [InlineData("c:/temp")]
    [InlineData(@"\\server\share")]
    [InlineData("\"C:\\Program Files\\Tool\\tool.exe\"")]
    [InlineData("shell:startup")]
    [InlineData("ms-settings:display")]
    [InlineData("https://example.com")]
    public void WhatsClearlyACommandIsOffered(string text) => Assert.Equal(RunOffer.Command, Targets.Offer(text));

    [Theory]
    [InlineData("cmd")]
    [InlineData("regedit")]
    [InlineData("chrome")]
    [InlineData("cmd /k dir")]
    [InlineData("ping 8.8.8.8")]
    [InlineData("chrome Microsoft")] // Searching: a program's name can start an app's ("Store Microsoft", "Paint 3D").
    public void AProgramIsOfferedIfNothingIsFoundAsTyped(string text) => Assert.Equal(RunOffer.Program, Targets.Offer(text));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("budget")]
    [InlineData("Desktop")]
    [InlineData("quarterly report")]
    [InlineData("note: buy milk")]
    [InlineData(@"\\")]
    [InlineData("%NOT_SET%")]
    public void AnythingElseIsntOffered(string text) => Assert.Equal(RunOffer.None, Targets.Offer(text));
}
