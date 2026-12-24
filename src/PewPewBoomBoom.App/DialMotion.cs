using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;

namespace PewPewBoomBoom.App;

/// <summary>
/// Glides the hardware dial's knob to each new position. A headset can report its dial only a few times a second, so
/// without this the knob jumps.
/// </summary>
public static class DialMotion
{
    /// <summary>A little shorter than the time between a Nova 5X's reports, so the knob keeps moving but doesn't fall behind.</summary>
    private static readonly Duration Duration = new(TimeSpan.FromMilliseconds(250));

    public static readonly DependencyProperty PositionProperty = DependencyProperty.RegisterAttached(
        "Position", typeof(double), typeof(DialMotion), new PropertyMetadata(double.NaN, OnPositionChanged));

    public static double GetPosition(RangeBase dial) => (double)dial.GetValue(PositionProperty);

    public static void SetPosition(RangeBase dial, double value) => dial.SetValue(PositionProperty, value);

    private static void OnPositionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var dial = (RangeBase)sender;
        var position = (double)e.NewValue;
        if (dial.IsLoaded && ListMotion.IsEnabled)
        {
            // Without a start value, it goes on from where the knob is now, even halfway through a glide.
            dial.BeginAnimation(RangeBase.ValueProperty, new DoubleAnimation(position, Duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        else
        {
            dial.BeginAnimation(RangeBase.ValueProperty, null);
            dial.Value = position;
        }
    }
}
