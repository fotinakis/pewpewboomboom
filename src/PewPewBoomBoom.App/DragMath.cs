using System.Windows;

namespace PewPewBoomBoom.App;

public static class DragMath
{
    /// <summary>A press that moves less than the system distance is a click.</summary>
    public static bool IsDrag(Vector moved) =>
        Math.Abs(moved.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(moved.Y) >= SystemParameters.MinimumVerticalDragDistance;

    /// <summary>The lower half of a row drops below it.</summary>
    public static bool IsBelow(double y, double height) => y > height / 2;
}
