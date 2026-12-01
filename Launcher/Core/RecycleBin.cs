namespace Launcher;

/// <summary>Where the Recycle Bin keeps what's in it: a folder of your own on each drive.</summary>
public static class RecycleBin
{
    /// <summary>Its shell name, as <see cref="SystemPlaces"/> opens it and its icon is read.</summary>
    public const string Target = "shell:RecycleBinFolder";

    /// <summary>
    /// The bin's folders for the account with security ID <paramref name="sid"/>, one under each of
    /// <paramref name="driveRoots"/> ("C:\"): "C:\$Recycle.Bin\S-1-…". Each deleted item is two files in it.
    /// </summary>
    public static List<string> Folders(IEnumerable<string> driveRoots, string sid) =>
        driveRoots.Select(root => Path.Combine(root, "$Recycle.Bin", sid)).ToList();
}
