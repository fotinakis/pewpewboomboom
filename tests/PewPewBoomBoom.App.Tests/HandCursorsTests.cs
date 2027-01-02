using System.Windows;
using PewPewBoomBoom.App.ViewModels;
using static PewPewBoomBoom.App.Tests.MainWindowTests;

namespace PewPewBoomBoom.App.Tests;

[Trait("Category", "Integration")]
public class HandCursorsTests
{
    [Fact]
    public void Everything_that_can_be_dragged_shows_an_open_hand() => WithWindow(
        (window, _) =>
        {
            var items = Find<FrameworkElement>(window).Where(e => e.Name is "Use" or "Chip").ToList();
            Assert.Contains(items, i => i.DataContext is AppRow);
            Assert.Contains(items, i => i.DataContext is DeviceRow);
            Assert.All(items, i => Assert.Equal(HandCursors.Open, i.Cursor));
        },
        prepare: rig => rig.Main.Game.IsChoosing = true);

    [Fact]
    public void Both_hands_load() => Sta.Run(() => Assert.NotSame(HandCursors.Open, HandCursors.Closed));
}
