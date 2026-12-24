using System.Windows.Controls;
using PewPewBoomBoom.App.ViewModels;
using static PewPewBoomBoom.App.Tests.MainWindowTests;

namespace PewPewBoomBoom.App.Tests;

public class HandCursorsTests
{
    [Fact]
    public void Everything_that_can_be_dragged_shows_an_open_hand() => WithWindow(
        (window, _) =>
        {
            var rows = Find<Grid>(window).Where(g => g.Name is "Device" or "Chip").ToList();
            Assert.Contains(rows, r => r.DataContext is AppRow);
            Assert.Contains(rows, r => r.DataContext is DeviceRow { IsHidden: true });
            Assert.All(rows, r => Assert.Equal(r.DataContext is not DeviceRow { IsHidden: true }, r.Cursor == HandCursors.Open));
        },
        prepare: rig => rig.Main.Game.IsExpanded = true);

    [Fact]
    public void Both_hands_load() => Sta.Run(() => Assert.NotSame(HandCursors.Open, HandCursors.Closed));
}
