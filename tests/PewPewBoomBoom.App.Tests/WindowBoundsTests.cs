using System.Windows;
using System.Windows.Interop;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.Tests;

/// <summary>Opens the real window at real spots, on the desktop that nobody sees.</summary>
[Trait("Category", "Integration")]
public class WindowBoundsTests
{
    private sealed class FakePlaces(WindowPlace? place = null) : IWindowPlaceStore
    {
        public WindowPlace? Place { get; private set; } = place;

        public int Saves { get; private set; }

        public WindowPlace? Load() => Place;

        public void Save(WindowPlace place)
        {
            Place = place;
            Saves++;
        }
    }

    /// <summary>A spot that is not where a window opens by itself. The window can't be smaller than its minimum.</summary>
    private static WindowPlace Spot(ScreenArea screen, bool maximized = false) =>
        new(screen.X + 11, screen.Y + 13, (int)Math.Min(screen.Width - 20, 950 * screen.Scale), (int)Math.Min(screen.Height - 20, 760 * screen.Scale), screen.Scale, maximized);

    private static nint Handle(Window window) => new WindowInteropHelper(window).Handle;

    private static void With(IWindowPlaceStore places, Action<MainWindow> test) => Sta.Run(() =>
    {
        var window = new MainWindow(new Rig().Main, places) { ShowInTaskbar = false };
        try
        {
            test(window);
        }
        finally
        {
            window.Hide();
        }
    });

    [Fact]
    public void Screens_have_a_size_and_scaling()
    {
        Assert.NotEmpty(WindowBounds.Screens());
        Assert.All(WindowBounds.Screens(), s => Assert.True(s is { Width: > 0, Height: > 0, Scale: >= 1 }));
    }

    [Fact]
    public void Opens_where_it_was_on_every_screen() => Assert.All(Sta.Get(WindowBounds.Screens), screen =>
    {
        var places = new FakePlaces(Spot(screen));
        With(places, window =>
        {
            window.ShowInFront();
            Sta.Settle();
            Assert.Equal(Spot(screen), WindowBounds.Read(Handle(window)));
            window.Close();
            Assert.Equal(0, places.Saves);
        });
    });

    [Fact]
    public void Opens_maximized_on_the_screen_it_was_on() => Assert.All(Sta.Get(WindowBounds.Screens), screen =>
        With(new FakePlaces(Spot(screen, maximized: true)), window =>
        {
            window.ShowInFront();
            Sta.Settle();
            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.Equal(Spot(screen, maximized: true), WindowBounds.Read(Handle(window)));
            window.WindowState = WindowState.Normal;
            Sta.Settle();
            Assert.Equal(Spot(screen), WindowBounds.Read(Handle(window)));
        }));

    [Fact]
    public void Remembers_a_move_when_it_closes()
    {
        var spot = Spot(Sta.Get(WindowBounds.Screens)[0]);
        var places = new FakePlaces();
        With(places, window =>
        {
            window.ShowInFront();
            WindowBounds.Move(Handle(window), spot);
            window.Close();
            Assert.Equal(spot, places.Place);

            window.ShowInFront();
            window.WindowState = WindowState.Maximized;
            Sta.Settle();
            window.Close();
            Assert.Equal(spot with { Maximized = true }, places.Place);
        });
    }

    [Fact]
    public void Remembers_a_move_soon_after_it()
    {
        var spot = Spot(Sta.Get(WindowBounds.Screens)[0]);
        var places = new FakePlaces();
        With(places, window =>
        {
            window.ShowInFront();
            WindowBounds.Move(Handle(window), spot);
            for (var i = 0; i < 100 && places.Place != spot; i++)
            {
                Thread.Sleep(50);
                Sta.Settle();
            }

            Assert.Equal(spot, places.Place);
        });
    }

    [Fact]
    public void A_missing_screen_doesnt_change_what_is_remembered()
    {
        var places = new FakePlaces(new WindowPlace(-90000, -90000, 950, 760, 1));
        With(places, window =>
        {
            window.ShowInFront();
            Sta.Settle();
            var place = WindowBounds.Read(Handle(window))!;
            Assert.Contains(WindowBounds.Screens(), s => place.X >= s.X && place.Y >= s.Y && place.X < s.X + s.Width && place.Y < s.Y + s.Height);
            window.Close();
            Assert.Equal(-90000, places.Place!.X);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Opens_behind_in_its_place_without_the_keyboard(bool maximized)
    {
        var spot = Spot(Sta.Get(WindowBounds.Screens)[0], maximized);
        With(new FakePlaces(spot), window =>
        {
            var other = new Window { ShowInTaskbar = false, Width = 200, Height = 100 };
            other.Show();
            other.Activate();
            Sta.Settle();
            Assert.True(other.IsActive);

            window.ShowBehind();
            Sta.Settle();
            Assert.Equal(spot, WindowBounds.Read(Handle(window)));
            Assert.Equal(maximized ? WindowState.Maximized : WindowState.Normal, window.WindowState);
            Assert.False(window.IsActive);
            Assert.True(other.IsActive);
            other.Close();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Opens_from_the_taskbar_in_its_place(bool maximized)
    {
        var spot = Spot(Sta.Get(WindowBounds.Screens)[0], maximized);
        With(new FakePlaces(spot), window =>
        {
            window.ShowMinimized();
            Sta.Settle();
            Assert.Equal(WindowState.Minimized, window.WindowState);
            Assert.False(window.IsActive);
            Assert.Null(WindowBounds.Read(Handle(window)));

            window.ShowInFront();
            Sta.Settle();
            Assert.Equal(maximized ? WindowState.Maximized : WindowState.Normal, window.WindowState);
            Assert.Equal(spot, WindowBounds.Read(Handle(window)));
        });
    }
}
