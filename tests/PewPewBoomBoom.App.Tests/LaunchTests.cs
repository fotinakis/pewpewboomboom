using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.Tests;

public class LaunchOptionsTests
{
    [Fact]
    public void Defaults_to_the_users_settings_and_an_open_window()
    {
        var options = LaunchOptions.Parse([]);
        Assert.EndsWith(@"PewPewBoomBoom\settings.json", options.SettingsPath, StringComparison.Ordinal);
        Assert.EndsWith(@"PewPewBoomBoom\settings.log", options.LogPath, StringComparison.Ordinal);
        Assert.EndsWith(@"PewPewBoomBoom\settings.window.json", options.WindowPath, StringComparison.Ordinal);
        Assert.Equal(WindowStart.Open, options.Window);
    }

    [Fact]
    public void Reads_its_arguments()
    {
        var options = LaunchOptions.Parse(["--background", "--settings", @"C:\x\s.json"]);
        Assert.Equal(@"C:\x\s.json", options.SettingsPath);
        Assert.Equal(WindowStart.Tray, options.Window);
        Assert.Equal(WindowStart.Minimized, LaunchOptions.Parse(["--minimized"]).Window);
    }

    [Theory]
    [InlineData(WindowStart.Open)]
    [InlineData(WindowStart.Behind)]
    [InlineData(WindowStart.Minimized)]
    [InlineData(WindowStart.Tray)]
    public void An_update_keeps_the_settings_and_the_chosen_window(WindowStart window)
    {
        var options = LaunchOptions.Parse(LaunchOptions.ForRestart(["--started", "signal", "--front-after", "7", "--behind", "--minimized", "--update-failed", "--background", "--settings", @"C:\x\s.json"], window, 42));
        Assert.Equal(new LaunchOptions(@"C:\x\s.json", window, FrontAfter: window == WindowStart.Open ? 42 : null), options);
    }

    [Fact]
    public void A_relative_path_still_means_the_same_after_a_restart() =>
        Assert.Equal(["--background", "--settings", Path.GetFullPath("my.json")], LaunchOptions.ForRestart(["--settings", "my.json"], WindowStart.Tray, 0));

    [Theory]
    [InlineData(null, 7, false, WindowStart.Open)]
    [InlineData(null, 7, true, WindowStart.Open)]
    [InlineData(42, 42, false, WindowStart.Open)]
    [InlineData(42, 0, false, WindowStart.Open)]
    [InlineData(42, 7, false, WindowStart.Behind)]
    [InlineData(42, 42, true, WindowStart.Behind)]
    public void After_an_update_the_window_stays_behind_what_the_user_moved_on_to(int? expected, int front, bool isFullScreenInUse, WindowStart window)
    {
        Assert.Equal(window, new LaunchOptions("", WindowStart.Open, FrontAfter: expected).WindowFor(front, isFullScreenInUse));
        Assert.Equal(WindowStart.Minimized, new LaunchOptions("", WindowStart.Minimized, FrontAfter: expected).WindowFor(front, isFullScreenInUse));
    }

    [Fact]
    public void Reads_what_setup_says()
    {
        var options = LaunchOptions.Parse(["--started", "signal", "--update-failed"]);
        Assert.Equal(("signal", true), (options.StartedSignal, options.UpdateFailed));
        Assert.Equal((null, false), (LaunchOptions.Parse([]).StartedSignal, LaunchOptions.Parse([]).UpdateFailed));
    }

    [Fact]
    public void Ignores_a_missing_path() => Assert.EndsWith("settings.json", LaunchOptions.Parse(["--settings"]).SettingsPath, StringComparison.Ordinal);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\0path.json")]
    public void Ignores_a_malformed_settings_path(string badPath)
    {
        Assert.EndsWith("settings.json", LaunchOptions.Parse(["--settings", badPath]).SettingsPath, StringComparison.Ordinal);
        Assert.Equal(["--settings", badPath], LaunchOptions.WithFullPaths(["--settings", badPath]));
    }
}

[Trait("Category", "Integration")]
public class StartupRegistrationTests
{
    [Fact]
    public void Adds_and_removes_the_startup_entry()
    {
        var path = $@"Software\PewPewBoomBoomTests\{Guid.NewGuid():N}";
        try
        {
            var startup = new StartupRegistration(@"C:\Apps\Pew Pew.exe", keyPath: path);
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

    [Fact]
    public void Refresh_moves_an_existing_entry_to_this_copy_and_adds_none()
    {
        var path = $@"Software\PewPewBoomBoomTests-{Guid.NewGuid():N}";
        try
        {
            var installed = new StartupRegistration(@"C:\New\App.exe", keyPath: path);
            installed.Refresh();
            Assert.False(installed.IsEnabled);

            new StartupRegistration(@"C:\Old\App.exe", keyPath: path).IsEnabled = true;
            installed.Refresh();
            using var key = Registry.CurrentUser.OpenSubKey(path);
            Assert.Equal("\"C:\\New\\App.exe\" --background", key!.GetValue("PewPewBoomBoom"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }
}

[Trait("Category", "Integration")]
public class SingleInstanceTests
{
    [Fact]
    public void A_second_copy_shows_the_first()
    {
        var name = $"PewPewBoomBoom-{Guid.NewGuid():N}";
        using var shown = new ManualResetEventSlim();
        using (var first = SingleInstance.TryAcquire(name, shown.Set, () => { }))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TryAcquire(name, () => { }, () => { }));
            Assert.True(shown.Wait(TimeSpan.FromSeconds(5)));
        }

        using var next = SingleInstance.TryAcquire(name, () => { }, () => { });
        Assert.NotNull(next);
    }
}

[Trait("Category", "Integration")]
public class StoppingTests
{
    private readonly string _name = $"PewPewBoomBoom-{Guid.NewGuid():N}";

    [Fact]
    public void Setup_waits_until_the_app_has_quit()
    {
        Assert.True(SingleInstance.Stop(_name, TimeSpan.Zero));
        SingleInstance? app = null;
        app = SingleInstance.TryAcquire(_name, () => { }, () => Task.Delay(300).ContinueWith(_ => app!.Dispose(), TaskScheduler.Default));
        Assert.True(SingleInstance.Stop(_name, TimeSpan.FromSeconds(10)));
        using var next = SingleInstance.TryAcquire(_name, () => { }, () => { });
        Assert.NotNull(next);
    }

    [Fact]
    public void Setup_gives_up_on_an_app_that_stays_open()
    {
        using var app = SingleInstance.TryAcquire(_name, () => { }, () => { });
        Assert.False(SingleInstance.Stop(_name, TimeSpan.FromMilliseconds(200)));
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

public class AppIdentityTests
{
    [Fact]
    public void Updates_come_from_the_apps_own_releases_and_key()
    {
        var identity = AppIdentity.Current;
        Assert.Equal("PewPewBoomBoom", identity.Id);
        Assert.Equal("https://github.com/fotinakis/pewpewboomboom/releases", identity.Releases.AbsoluteUri);
        Assert.False(identity.IsRelease);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PewPewBoomBoom"), identity.InstallPath);
        Assert.DoesNotContain("PRIVATE", identity.ReleaseKey, StringComparison.Ordinal);
        using var key = identity.OpenReleaseKey();
        Assert.Equal(256, key.KeySize);
    }
}

public class DllLoadingTests
{
    [Fact]
    public void Windows_DLLs_come_only_from_the_system_folder()
    {
        var app = typeof(App).Assembly;
        var parts = app.GetReferencedAssemblies().Where(a => a.Name!.StartsWith("PewPewBoomBoom.", StringComparison.Ordinal)).Select(Assembly.Load).Append(app).ToList();
        Assert.Equal(5, parts.Count);
        Assert.All(parts, part => Assert.Equal(DllImportSearchPath.System32, part.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()?.Paths));
    }

    [Fact]
    public void Trusted_native_directories_exclude_the_executable_folder()
    {
        var exeDir = @"C:\Users\Test\Downloads";
        var runtimeDir = @"C:\Program Files\dotnet\shared\Microsoft.NETCore.App\10.0.0";
        var search = $"{exeDir.ToUpperInvariant()}\\;{runtimeDir};{runtimeDir}\\;;bad\0dir";
        var trusted = NativeDllSearch.TrustedNativeDirectories(search, Path.Combine(exeDir, "PewPewBoomBoom-Setup.exe"));
        Assert.Equal([runtimeDir], trusted);
        Assert.Empty(NativeDllSearch.TrustedNativeDirectories(null, null));
        NativeDllSearch.Harden();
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

    [Theory]
    [InlineData(-50, 0)]
    [InlineData(20, 0)]
    [InlineData(21, 1)]
    [InlineData(69, 1)]
    [InlineData(71, 2)]
    [InlineData(500, 2)]
    public void A_held_row_lands_in_the_nearest_slot(double top, int slot) => Assert.Equal(slot, DragMath.Slot(top, [40, 60]));

    [Fact]
    public void A_list_scrolls_only_near_its_edges()
    {
        Assert.Equal(0, DragMath.ScrollStep(100, 200));
        Assert.True(DragMath.ScrollStep(5, 200) < 0);
        Assert.True(DragMath.ScrollStep(195, 200) > 0);
        Assert.Equal(DragMath.ScrollStep(900, 200), DragMath.ScrollStep(800, 200));
    }
}

[Trait("Category", "Integration")]
public class TrayIconTests
{
    [Fact]
    public void Can_be_shown_and_removed() => Sta.Run(() => new TrayIcon(() => { }, () => { }).Dispose());

    [Fact]
    public void Shows_the_batteries_when_there_are_any() => Sta.Run(() =>
    {
        Assert.Equal("PewPewBoomBoom", TrayIcon.TextFor([]));
        Assert.Equal("PewPewBoomBoom\nBattery 82%", TrayIcon.TextFor([new BatteryView("Headset", 82)]));

        BatteryView[] several = [new BatteryView("Headset", 82), new BatteryView("Earbuds", 9)];
        Assert.Equal("PewPewBoomBoom\nBattery 82%, 9%", TrayIcon.TextFor(several));
        using var icon = new TrayIcon(() => { }, () => { });
        icon.ShowBatteries(several);
        icon.ShowBatteries([]);

        var many = Enumerable.Range(0, 40).Select(i => new BatteryView($"Device {i}", i % 100)).ToList();
        var clamped = TrayIcon.TextFor(many);
        Assert.True(clamped.Length <= 127);
        icon.ShowBatteries(many);
    });
}

public class TitleBarTests
{
    [Fact]
    public void Windows_wants_blue_green_red() => Assert.Equal(0x332211, TitleBar.ToColorRef(System.Windows.Media.Color.FromRgb(0x11, 0x22, 0x33)));
}
