using System.Windows;

namespace PewPewBoomBoom.App;

public static class DragMath
{
    /// <summary>A press that moves less than the system distance is a click.</summary>
    public static bool IsDrag(Vector moved) =>
        Math.Abs(moved.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(moved.Y) >= SystemParameters.MinimumVerticalDragDistance;

    /// <summary>Finds the slot nearest to a held row.</summary>
    /// <param name="top">Where the top of the held row is in the list.</param>
    /// <param name="heights">The heights of the other rows. Leaving out the held one keeps the answer steady as they make room.</param>
    public static int Slot(double top, IEnumerable<double> heights)
    {
        var slot = 0;
        var y = 0.0;
        foreach (var height in heights)
        {
            if (top <= y + (height / 2))
            {
                break;
            }

            y += height;
            slot++;
        }

        return slot;
    }

    /// <summary>How far to scroll in one step. It is faster nearer the edge and beyond it, and 0 away from the edges.</summary>
    public static double ScrollStep(double y, double height)
    {
        const double Edge = 24;
        const double Fastest = 8;
        var past = y < Edge ? y - Edge : Math.Max(0, y - (height - Edge));
        return Math.Clamp(past / Edge * Fastest, -Fastest, Fastest);
    }
}
