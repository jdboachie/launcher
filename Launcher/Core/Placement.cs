namespace Launcher;

public readonly record struct Box(int X, int Y, int Width, int Height);

public static class Placement
{
    /// <summary>Centred across the work area and a little above the middle, as Spotlight and Raycast sit. Always inside it.</summary>
    public static Box Place(Box work, int width, int height)
    {
        width = Math.Min(width, work.Width);
        height = Math.Min(height, work.Height);
        var x = work.X + (work.Width - width) / 2;
        var y = work.Y + (int)Math.Round((work.Height - height) * 0.3);
        return new Box(x, y, width, height);
    }
}
