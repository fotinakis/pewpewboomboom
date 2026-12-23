using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace PewPewBoomBoom.App.Tests;

public class LaunchOptionsTests
{
    [Fact]
    public void Defaults_to_the_users_settings_and_an_open_window()
    {
        var options = LaunchOptions.Parse([]);
        Assert.EndsWith(@"PewPewBoomBoom\settings.json", options.SettingsPath, StringComparison.Ordinal);
        Assert.EndsWith(@"PewPewBoomBoom\settings.log", options.LogPath, StringComparison.Ordinal);
        Assert.False(options.StartInTray);
    }

    [Fact]
    public void Reads_its_arguments()
    {
        var options = LaunchOptions.Parse(["--background", "--settings", @"C:\x\s.json"]);
        Assert.Equal(@"C:\x\s.json", options.SettingsPath);
        Assert.True(options.StartInTray);
    }

    [Fact]
    public void Ignores_a_missing_path() => Assert.EndsWith("settings.json", LaunchOptions.Parse(["--settings"]).SettingsPath, StringComparison.Ordinal);
}

public class StartupRegistrationTests
{
    [Fact]
    public void Adds_and_removes_the_startup_entry()
    {
        var path = $@"Software\PewPewBoomBoomTests\{Guid.NewGuid():N}";
        try
        {
            var startup = new StartupRegistration(@"C:\Apps\Pew Pew.exe", path);
            Assert.False(startup.IsEnabled);

            startup.IsEnabled = true;
            Assert.True(startup.IsEnabled);
            using (var key = Registry.CurrentUser.OpenSubKey(path))
            {
                Assert.Equal("\"C:\\Apps\\Pew Pew.exe\" --background", key!.GetValue("PewPewBoomBoom"));
            }

            startup.IsEnabled = false;
            startup.IsEnabled = false;
            Assert.False(startup.IsEnabled);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\PewPewBoomBoomTests", throwOnMissingSubKey: false);
        }
    }
}

public class SingleInstanceTests
{
    [Fact]
    public void A_second_copy_shows_the_first()
    {
        var name = $"PewPewBoomBoom-{Guid.NewGuid():N}";
        using var shown = new ManualResetEventSlim();
        using (var first = SingleInstance.TryAcquire(name, shown.Set))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TryAcquire(name, () => { }));
            Assert.True(shown.Wait(TimeSpan.FromSeconds(5)));
        }

        using var next = SingleInstance.TryAcquire(name, () => { });
        Assert.NotNull(next);
    }
}

public class ErrorLogTests
{
    [Fact]
    public void Writes_a_repeated_problem_once_and_stays_small()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "new", "app.log");
            var log = new ErrorLog(path, maximumLength: 100);
            log.Write(new InvalidOperationException("first"));
            log.Write(new InvalidOperationException("first"));
            Assert.Single(File.ReadAllLines(path));

            log.Write(new InvalidOperationException(new string('x', 200)));
            log.Write(new InvalidOperationException("last"));
            Assert.Contains("last", Assert.Single(File.ReadAllLines(path)), StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

public class DragMathTests
{
    [Fact]
    public void A_small_movement_is_a_click()
    {
        Assert.False(DragMath.IsDrag(new Vector(1, -1)));
        Assert.True(DragMath.IsDrag(new Vector(0, -40)));
        Assert.True(DragMath.IsDrag(new Vector(40, 0)));
    }

    [Fact]
    public void The_lower_half_is_below()
    {
        Assert.False(DragMath.IsBelow(10, 34));
        Assert.True(DragMath.IsBelow(24, 34));
    }
}

public class TrayIconTests
{
    [Fact]
    public void Can_be_shown_and_removed() => Sta.Run(() => new TrayIcon(() => { }, () => { }).Dispose());
}

public class TitleBarTests
{
    [Fact]
    public void Windows_wants_blue_green_red() => Assert.Equal(0x332211, TitleBar.ToColorRef(System.Windows.Media.Color.FromRgb(0x11, 0x22, 0x33)));
}
