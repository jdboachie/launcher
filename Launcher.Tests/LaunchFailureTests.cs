using Launcher;

namespace Launcher.Tests;

public class LaunchFailureTests
{
    [Theory]
    [InlineData(2)] // ERROR_FILE_NOT_FOUND
    [InlineData(3)] // ERROR_PATH_NOT_FOUND
    public void AMissingFileSaysItsBeenMovedOrDeleted(int error) =>
        Assert.Equal("“report.docx” has been moved or deleted", LaunchFailure.Message("report.docx", error));

    [Fact]
    public void AFileNothingOpensSaysSo() =>
        Assert.Equal("Nothing is set to open “notes.xyz”", LaunchFailure.Message("notes.xyz", 1155));

    [Fact]
    public void NoAccessSaysSo() =>
        Assert.Equal("You don't have access to “Payroll”", LaunchFailure.Message("Payroll", 5));

    [Fact]
    public void CancellingTheAdminPromptSaysNothing() => Assert.Null(LaunchFailure.Message("Registry Editor", 1223));

    [Theory]
    [InlineData(null)]
    [InlineData(1460)]
    public void AnythingElseSaysItCouldntBeOpened(int? error) =>
        Assert.Equal("Couldn't open “Word”", LaunchFailure.Message("Word", error));

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void ACommandThatIsntFoundSaysSoNotThatItMoved(int error) =>
        Assert.Equal("Couldn't find “frobnicate”. Check the name and try again.", LaunchFailure.RunMessage("frobnicate", error));

    [Fact]
    public void ACommandFailingOtherwiseSaysWhatAnythingElseWould()
    {
        Assert.Equal("You don't have access to “\\\\server\\hr”", LaunchFailure.RunMessage(@"\\server\hr", 5));
        Assert.Null(LaunchFailure.RunMessage("regedit", 1223));
    }

    [Theory]
    [InlineData(unchecked((int)0x80070002), 2)]
    [InlineData(unchecked((int)0x800704C7), 1223)]
    public void AWindowsErrorIsReadFromItsHResult(int hresult, int error) => Assert.Equal(error, LaunchFailure.ErrorOf(hresult));

    [Fact]
    public void AnHResultThatIsntAWindowsErrorHasNone() => Assert.Null(LaunchFailure.ErrorOf(unchecked((int)0x80004005)));

    [Fact]
    public void AFailureSoonAfterTheLaunchIsShownAtOnce() => Assert.True(LaunchFailure.ShowsAtOnce(TimeSpan.FromSeconds(1)));

    [Fact]
    public void AFailureLongAfterTheLaunchWaitsForTheNextOpen() => Assert.False(LaunchFailure.ShowsAtOnce(TimeSpan.FromSeconds(10)));
}
