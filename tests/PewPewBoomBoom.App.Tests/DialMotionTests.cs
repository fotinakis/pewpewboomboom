using System.Diagnostics;
using System.Windows.Automation;
using System.Windows.Controls;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.Tests;

public class DialMotionTests
{
    private static ProgressBar Dial(MainWindow window) => MainWindowTests.Find<ProgressBar>(window).First(b => AutomationProperties.GetName(b) == "Balance");

    private static void WaitFor(ProgressBar dial, double value)
    {
        var watch = Stopwatch.StartNew();
        while (Math.Abs(dial.Value - value) > 0.01 && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Sta.Settle();
            Thread.Sleep(5);
        }

        Assert.Equal(value, dial.Value, 0.01);
    }

    [Fact]
    public void The_knob_starts_in_place() => MainWindowTests.WithWindow(
        (window, _) => Assert.Equal(30, Dial(window).Value, 0.01),
        prepare: rig => rig.Show(new BalanceView(true, 0.3), true, true));

    [Fact]
    public void The_knob_glides_to_the_newest_position() => MainWindowTests.WithWindow((window, rig) =>
    {
        var dial = Dial(window);
        rig.Show(new BalanceView(true, 1), true, true);
        if (ListMotion.IsEnabled)
        {
            Assert.InRange(dial.Value, 50, 99);
        }

        WaitFor(dial, 100);
        rig.Show(new BalanceView(true, 0.8), true, true);
        rig.Show(new BalanceView(true, 0), true, true);
        WaitFor(dial, 0);
    });
}
