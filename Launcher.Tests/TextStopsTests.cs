using Launcher;

namespace Launcher.Tests;

public class TextStopsTests
{
    [Fact]
    public void AnEmptyTextHasOneStop() => Assert.Equal([0], TextStops.Of(""));

    [Fact]
    public void EveryCharacterHasAStopBeforeItAndTheEndHasOne() => Assert.Equal([0, 1, 2], TextStops.Of("ab"));

    [Fact]
    public void AnEmojiStaysWhole() =>
        // 👍🏽 is two surrogate pairs (thumbs up, skin tone): one character to the eye.
        Assert.Equal([0, 1, 5, 6], TextStops.Of("a\U0001F44D\U0001F3FDb"));

    [Fact]
    public void AnAccentStaysOnItsLetter() =>
        // "é" as e and a combining acute accent.
        Assert.Equal([0, 2, 3], TextStops.Of("éx"));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(5, 1)]
    [InlineData(3, 1)] // inside the emoji: to its start
    [InlineData(6, 5)]
    public void PreviousIsTheStopBefore(int at, int previous) =>
        Assert.Equal(previous, TextStops.Previous(TextStops.Of("a\U0001F44D\U0001F3FDb"), at));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 5)]
    [InlineData(3, 5)] // inside the emoji: to its end
    [InlineData(5, 6)]
    [InlineData(6, 6)]
    public void NextIsTheStopAfter(int at, int next) =>
        Assert.Equal(next, TextStops.Next(TextStops.Of("a\U0001F44D\U0001F3FDb"), at));

    [Theory]
    [InlineData(0, 5)]   // "word" and the space after it
    [InlineData(2, 5)]
    [InlineData(5, 10)]  // "..." is a run of its own, then the spaces
    [InlineData(9, 10)]  // in spaces: past them
    [InlineData(10, 13)]
    [InlineData(13, 13)]
    public void NextWordGoesPastTheWordAndItsSpaces(int at, int next) =>
        Assert.Equal(next, TextStops.NextWord("word ...  end", at));

    [Theory]
    [InlineData(13, 10)]
    [InlineData(10, 5)]
    [InlineData(5, 0)]
    [InlineData(2, 0)]
    [InlineData(0, 0)]
    public void PreviousWordGoesBackOverSpacesToTheWordsStart(int at, int previous) =>
        Assert.Equal(previous, TextStops.PreviousWord("word ...  end", at));

    [Theory]
    [InlineData(1, 0, 4)]
    [InlineData(4, 4, 5)]   // a space: the run of spaces
    [InlineData(6, 5, 8)]
    [InlineData(13, 10, 13)] // past the end: the last word
    public void AWordAroundIsTheRunOfItsKind(int at, int start, int end) =>
        Assert.Equal((start, end), TextStops.WordAround("word ...  end", at));

    [Fact]
    public void NoWordIsAroundInAnEmptyText() => Assert.Equal((0, 0), TextStops.WordAround("", 0));

    [Fact]
    public void UnderscoresAreInWords() => Assert.Equal(11, TextStops.NextWord("snake_case x", 0));
}

public class MeasuredStopsTests
{
    private static readonly MeasuredStops Ab = new([0, 1, 2], [0, 10, 18]);

    [Fact]
    public void StopsAndTheirPlacesGoTogether() =>
        Assert.Throws<ArgumentException>(() => new MeasuredStops([0, 1, 2], [0, 10]));

    [Fact]
    public void ACaretIsWhereItsStopIs() => Assert.Equal(10, Ab.XOf(1));

    [Fact]
    public void ACaretPastTheMeasuredTextIsAtTheEndOfIt() =>
        // The text grew since it was measured: the caret is drawn at the last place known, never out of bounds.
        Assert.Equal(18, Ab.XOf(5));

    [Fact]
    public void ACaretBetweenStopsIsAtTheOneBefore() => Assert.Equal(10, new MeasuredStops([0, 1, 5], [0, 10, 30]).XOf(3));

    [Fact]
    public void TheWidthIsTheEnds() => Assert.Equal(18, Ab.Width);

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(4, 0)]
    [InlineData(6, 1)]
    [InlineData(15, 2)]
    [InlineData(100, 2)]
    public void TheNearestStopToAPoint(double x, int stop) => Assert.Equal(stop, Ab.Nearest(x));

    [Fact]
    public void NothingMeasuredIsTheStart()
    {
        Assert.Equal(0, MeasuredStops.None.XOf(3));
        Assert.Equal(0, MeasuredStops.None.Nearest(40));
        Assert.Equal(0, MeasuredStops.None.Width);
    }
}
