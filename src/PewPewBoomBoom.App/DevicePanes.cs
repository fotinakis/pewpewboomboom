using System.Windows;
using System.Windows.Controls;

namespace PewPewBoomBoom.App;

/// <summary>
/// Stacks a channel's devices, its hidden devices and the button that shows them. The devices get the height they need,
/// and the hidden ones scroll in what is left.
/// </summary>
public sealed class DevicePanes : Panel
{
    /// <summary>What the hidden devices keep when there isn't room for everything: one row and the line above it.</summary>
    public const double SmallestHiddenPane = 61;

    private UIElement Devices => InternalChildren[0];

    private UIElement Hidden => InternalChildren[1];

    private UIElement Button => InternalChildren[2];

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = availableSize.Width;
        Button.Measure(availableSize);
        var room = Math.Max(0, availableSize.Height - Button.DesiredSize.Height);
        Hidden.Measure(new Size(width, Math.Min(room, SmallestHiddenPane)));
        Devices.Measure(new Size(width, room - Hidden.DesiredSize.Height));
        Hidden.Measure(new Size(width, room - Devices.DesiredSize.Height));
        var sizes = InternalChildren.Cast<UIElement>().Select(c => c.DesiredSize).ToList();
        return new Size(sizes.Max(s => s.Width), sizes.Sum(s => s.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        foreach (UIElement child in InternalChildren)
        {
            child.Arrange(new Rect(0, y, finalSize.Width, child.DesiredSize.Height));
            y += child.DesiredSize.Height;
        }

        return finalSize;
    }
}
