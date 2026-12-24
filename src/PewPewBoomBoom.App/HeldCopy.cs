using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace PewPewBoomBoom.App;

/// <summary>A picture of an item, lifted off the page. It follows the mouse while the item is held.</summary>
public sealed class HeldCopy : Grid
{
    private readonly TranslateTransform _position = new();

    public HeldCopy(FrameworkElement item)
    {
        var size = new Size(item.ActualWidth, item.ActualHeight);
        Width = size.Width;
        Height = size.Height;
        IsHitTestVisible = false;
        RenderTransform = _position;

        // The shadow is on the backing alone. An effect on the picture would blur its text.
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = (Brush)item.FindResource("HoverBrush"),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 5, Direction = 270, Opacity = 0.7 },
        });
        Children.Add(new Image { Source = Picture(item, size), Stretch = Stretch.Fill });
    }

    public Point Position
    {
        get => new(_position.X, _position.Y);
        set
        {
            _position.X = value.X;
            _position.Y = value.Y;
        }
    }

    public void GlideTo(Point position, Action arrived)
    {
        if (!ListMotion.IsEnabled || (position - Position).Length < 0.5)
        {
            Position = position;
            arrived();
            return;
        }

        var y = ListMotion.Ease(_position.Y, position.Y);
        y.Completed += (_, _) => arrived();
        _position.BeginAnimation(TranslateTransform.XProperty, ListMotion.Ease(_position.X, position.X));
        _position.BeginAnimation(TranslateTransform.YProperty, y);
    }

    private static RenderTargetBitmap Picture(FrameworkElement item, Size size)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var brush = new VisualBrush(item) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(size) };
            context.DrawRectangle(brush, null, new Rect(size));
        }

        var dpi = VisualTreeHelper.GetDpi(item);
        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(size.Width * dpi.DpiScaleX)), Math.Max(1, (int)Math.Ceiling(size.Height * dpi.DpiScaleY)), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
