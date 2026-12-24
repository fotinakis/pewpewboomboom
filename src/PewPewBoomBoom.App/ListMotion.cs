using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PewPewBoomBoom.App;

/// <summary>Slides rows to their new places, so a list never jumps.</summary>
public static class ListMotion
{
    public static readonly Duration Duration = new(TimeSpan.FromMilliseconds(150));

    /// <summary>Follows the Windows setting for animation effects.</summary>
    public static bool IsEnabled => SystemParameters.ClientAreaAnimation;

    /// <param name="slot">The empty slot moves at once, so it is always clear where the item lands.</param>
    public static void Slide(IReadOnlyCollection<ItemsControl> lists, Func<object> slot, Action change)
    {
        var before = lists.Select(list => Rows(list).ToDictionary(r => r.Item, r => r.Row.TranslatePoint(default, list))).ToList();
        change();
        foreach (var (list, places) in lists.Zip(before))
        {
            list.UpdateLayout();
            foreach (var (item, row) in Rows(list))
            {
                row.RenderTransform = Transform.Identity;
                if (IsEnabled && item != slot() && places.TryGetValue(item, out var from))
                {
                    var moved = from - row.TranslatePoint(default, list);
                    if (moved.Length > 0.5)
                    {
                        var offset = new TranslateTransform();
                        row.RenderTransform = offset;
                        offset.BeginAnimation(TranslateTransform.XProperty, Ease(moved.X, 0));
                        offset.BeginAnimation(TranslateTransform.YProperty, Ease(moved.Y, 0));
                    }
                }
            }
        }
    }

    public static DoubleAnimation Ease(double from, double to) => new(from, to, Duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };

    private static IEnumerable<(object Item, FrameworkElement Row)> Rows(ItemsControl list)
    {
        foreach (var item in list.Items)
        {
            if (list.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement row)
            {
                yield return (item, row);
            }
        }
    }
}
