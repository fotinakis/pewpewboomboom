using System.Windows;
using System.Windows.Input;

namespace PewPewBoomBoom.App;

/// <summary>Windows has no hand cursors for dragging. Each file has several sizes, so they stay sharp on scaled displays.</summary>
public static class HandCursors
{
    /// <summary>Over something that can be dragged.</summary>
    public static Cursor Open { get; } = Load("open-hand");

    /// <summary>Holding it.</summary>
    public static Cursor Closed { get; } = Load("closed-hand");

    private static Cursor Load(string name)
    {
        using var file = Application.GetResourceStream(new Uri($"/PewPewBoomBoom;component/Assets/{name}.cur", UriKind.Relative)).Stream;
        return new Cursor(file, scaleWithDpi: true);
    }
}
