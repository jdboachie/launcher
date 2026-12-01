using Launcher;

namespace Launcher.Tests;

public class RecycleBinTests
{
    private const string Sid = "S-1-12-1-441529166-1259177418";

    [Fact]
    public void YourBinIsAFolderOnEachDrive() =>
        Assert.Equal([@"C:\$Recycle.Bin\" + Sid, @"D:\$Recycle.Bin\" + Sid], RecycleBin.Folders([@"C:\", @"D:\"], Sid));

    [Fact]
    public void NoDrivesNoFolders() => Assert.Empty(RecycleBin.Folders([], Sid));
}
