namespace PewPewBoomBoom.Core;

/// <summary>Where a window is, in the pixels of the whole desktop.</summary>
/// <param name="Scale">The scaling of the screen it is on. 1.5 means 150%.</param>
/// <param name="Maximized">Whether it fills its screen. The other values then say where it goes when it doesn't.</param>
public sealed record WindowPlace(int X, int Y, int Width, int Height, double Scale, bool Maximized = false);

/// <summary>The part of a screen that windows can use, which leaves out the taskbar.</summary>
public sealed record ScreenArea(int X, int Y, int Width, int Height, double Scale);

/// <summary>Finds a place for a window on the screens there are now.</summary>
public static class WindowFitter
{
    /// <summary>Windows gives a window invisible edges, so one that touches the side of a screen reaches a little past it.</summary>
    private const double InvisibleEdge = 8;

    /// <summary>Keeps a place that can be seen in full. Moves any other onto the closest screen, and shrinks it if it has to.</summary>
    public static WindowPlace Fit(WindowPlace place, IReadOnlyList<ScreenArea> screens)
    {
        if (ScreenOf(place, screens) is not { } screen)
        {
            return place;
        }

        // The same size to the eye, on a screen with other scaling.
        var sourceScale = double.IsFinite(place.Scale) && place.Scale > 0 ? place.Scale : screen.Scale;
        var scaled = sourceScale == screen.Scale ? place with { Scale = screen.Scale } : place with
        {
            Width = (int)Math.Clamp(Math.Round(place.Width * screen.Scale / sourceScale), 1, 32768),
            Height = (int)Math.Clamp(Math.Round(place.Height * screen.Scale / sourceScale), 1, 32768),
            Scale = screen.Scale,
        };
        if (IsVisible(scaled, screens))
        {
            return scaled;
        }

        var width = Math.Min(scaled.Width, screen.Width);
        var height = Math.Min(scaled.Height, screen.Height);
        return scaled with
        {
            X = Math.Clamp(scaled.X, screen.X, screen.X + screen.Width - width),
            Y = Math.Clamp(scaled.Y, screen.Y, screen.Y + screen.Height - height),
            Width = width,
            Height = height,
        };
    }

    /// <summary>The screen that shows most of the window, or else the closest one. Null when there are no screens.</summary>
    public static ScreenArea? ScreenOf(WindowPlace place, IReadOnlyList<ScreenArea> screens) =>
        screens.OrderByDescending(s => Overlap(place, s, 0)).ThenBy(s => Distance(place, s)).FirstOrDefault();

    private static bool IsVisible(WindowPlace place, IReadOnlyList<ScreenArea> screens)
    {
        var edge = Math.Ceiling(InvisibleEdge * place.Scale);
        var area = Math.Max(0, place.Width - (2 * edge)) * Math.Max(0, place.Height - (2 * edge));
        return screens.Sum(s => Overlap(place, s, edge)) >= area;
    }

    private static double Overlap(WindowPlace place, ScreenArea screen, double edge)
    {
        var width = Math.Min((double)place.X + place.Width - edge, (double)screen.X + screen.Width) - Math.Max(place.X + edge, screen.X);
        var height = Math.Min((double)place.Y + place.Height - edge, (double)screen.Y + screen.Height) - Math.Max(place.Y + edge, screen.Y);
        return Math.Max(0, width) * Math.Max(0, height);
    }

    private static double Distance(WindowPlace place, ScreenArea screen)
    {
        var x = Gap(place.X, place.Width, screen.X, screen.Width);
        var y = Gap(place.Y, place.Height, screen.Y, screen.Height);
        return (x * x) + (y * y);
    }

    private static double Gap(double start, double length, double otherStart, double otherLength) =>
        Math.Max(0, Math.Max(otherStart - (start + length), start - (otherStart + otherLength)));
}
