using Launcher;

namespace Launcher.Tests;

public class LateRowsTests
{
    [Fact]
    public void RowsAlreadyDrawnAreOrderedBestFirst()
    {
        Assert.Equal(["b", "a"], LateRows.Order([("a", 1.0), ("b", 2.0)], []));
    }

    [Fact]
    public void ALateRowThatScoresHigherGoesJustBelowTheTopRow()
    {
        // You saw Word at the top; a file that came in after can't take Enter from it.
        var rows = LateRows.Order([("Word", 5.0), ("Paint", 3.0)], [("word.docx", 9.0)]);
        Assert.Equal(["Word", "word.docx", "Paint"], rows);
    }

    [Fact]
    public void ALateRowThatScoresLowerTakesItsPlace()
    {
        var rows = LateRows.Order([("Word", 5.0), ("Paint", 1.0)], [("word.docx", 3.0)]);
        Assert.Equal(["Word", "word.docx", "Paint"], rows);
    }

    [Fact]
    public void LateRowsKeepTheirOwnOrderBelowTheTop()
    {
        var rows = LateRows.Order([("Word", 5.0)], [("b.docx", 7.0), ("a.docx", 9.0)]);
        Assert.Equal(["Word", "a.docx", "b.docx"], rows);
    }

    [Fact]
    public void WithNothingDrawnLateRowsAreNotHeldBack()
    {
        Assert.Equal(["a.docx", "b.docx"], LateRows.Order([], [("b.docx", 1.0), ("a.docx", 2.0)]));
    }

    [Fact]
    public void ADrawnRowWinsATie()
    {
        Assert.Equal(["Word", "word.docx"], LateRows.Order([("Word", 5.0)], [("word.docx", 5.0)]));
    }
}
