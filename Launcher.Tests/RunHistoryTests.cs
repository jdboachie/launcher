using Launcher;

namespace Launcher.Tests;

public class RunHistoryTests
{
    private static RunHistory History(string order, params (string Letter, string Command)[] values) =>
        new(order, values.ToDictionary(v => v.Letter, v => v.Command + @"\1"));

    [Fact]
    public void CommandsAreListedInTheOrderRunKeepsThem()
    {
        var history = History("cab", ("a", "cmd"), ("b", "regedit"), ("c", @"\\server\share"));
        Assert.Equal([@"\\server\share", "cmd", "regedit"], history.Commands);
    }

    [Fact]
    public void LettersWithoutACommandAreSkipped() =>
        Assert.Equal(["cmd"], History("ba", ("a", "cmd")).Commands);

    [Fact]
    public void NoHistoryIsNoCommands() => Assert.Empty(new RunHistory(null, new Dictionary<string, string>()).Commands);

    [Fact]
    public void ANewCommandTakesAFreeLetterAndGoesFirst()
    {
        var added = History("ba", ("a", "cmd"), ("b", "regedit")).Add("notepad");
        Assert.Equal(new RunHistory.Change("c", @"notepad\1", "cba"), added);
    }

    [Fact]
    public void ACommandRunBeforeMovesFirstKeepingItsLetter()
    {
        var added = History("ba", ("a", "cmd"), ("b", "regedit")).Add("CMD");
        Assert.Equal(new RunHistory.Change("a", @"CMD\1", "ab"), added);
    }

    [Fact]
    public void WithEveryLetterTakenTheOldestCommandMakesWay()
    {
        var letters = Enumerable.Range('a', 26).Select(c => ((char)c).ToString()).ToArray();
        var history = History(string.Concat(letters), letters.Select(l => (l, "command " + l)).ToArray());
        Assert.Equal(new RunHistory.Change("z", @"new\1", "z" + string.Concat(letters[..^1])), history.Add("new"));
    }

    [Theory]
    [InlineData("cm", new[] { "cmd /k dir", "cmd" })]
    [InlineData("reg", new[] { "regedit" })]
    [InlineData("edit", new string[0])]
    [InlineData("", new[] { "cmd /k dir", "regedit", "cmd" })]
    public void CommandsStartingWithWhatsTypedAreFound(string typed, string[] found)
    {
        var history = History("abc", ("a", "cmd /k dir"), ("b", "regedit"), ("c", "cmd"));
        Assert.Equal(found, history.Starting(typed));
    }

    [Fact]
    public void WhatsTypedInFullIsntFoundAgain()
    {
        var history = History("abc", ("a", "cmd /k dir"), ("b", "regedit"), ("c", "cmd"));
        Assert.Equal(["cmd /k dir"], history.Starting("CMD "));
    }
}
