using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using PewPewBoomBoom.App.Setup;
using PewPewBoomBoom.Core.Updates;
using PewPewBoomBoom.Updates;

namespace PewPewBoomBoom.App.Tests;

[Trait("Category", "Integration")]
public class SignaledProcessTests
{
    private static readonly string PowerShell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static bool Start(string script, TimeSpan? patience = null, CancellationToken cancel = default) => SignaledProcess.Start(
        PowerShell,
        name => ["-NoProfile", "-NonInteractive", "-Command", script.Replace("READY", $"[Threading.EventWaitHandle]::OpenExisting('{name}').Set()", StringComparison.Ordinal)],
        patience ?? Patience,
        TimeSpan.FromSeconds(1),
        cancel);

    [Fact]
    public void A_program_that_says_it_is_ready_and_ends_normally_worked() => Assert.True(Start("READY"));

    [Fact]
    public void A_program_that_ends_without_a_word_did_not_work() => Assert.False(Start("exit 0"));

    [Fact]
    public void A_program_that_crashes_right_after_did_not_work() => Assert.False(Start("READY; exit 3"));

    [Fact]
    public void A_silent_program_is_ended()
    {
        var marker = $"ppbb{Guid.NewGuid():N}";
        Assert.False(Start($"Start-Sleep 60 # {marker}", TimeSpan.FromSeconds(1)));
        using var canceled = new CancellationTokenSource(500);
        Assert.Throws<OperationCanceledException>(() => Start("Start-Sleep 60", cancel: canceled.Token));
    }

    [Fact]
    public void Confirming_nothing_is_harmless() => SignaledProcess.Confirm($"Local\\PewPewBoomBoom-{Guid.NewGuid():N}");

    [Fact]
    public void Confirming_an_event_outside_the_app_prefix_is_ignored()
    {
        var other = $@"Local\OtherApp-{Guid.NewGuid():N}";
        using var handle = new EventWaitHandle(false, EventResetMode.ManualReset, other);
        SignaledProcess.Confirm(other);
        SignaledProcess.Confirm(@"Local\PewPewBoomBoom-not-hex");
        Assert.False(handle.WaitOne(0));
    }
}

[Trait("Category", "Integration")]
public class UpdateStarterTests
{
    [Fact]
    public async Task An_updater_that_ends_early_is_a_failure()
    {
        var starter = new UpdateStarter([]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => starter.StartAsync(Path.Combine(Environment.SystemDirectory, "where.exe"), default));
    }
}

[Trait("Category", "Integration")]
public sealed class AppRegistrationTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ppbb-");
    private readonly string _key = $@"Software\PewPewBoomBoomTests-{Guid.NewGuid():N}";
    private readonly string _app;
    private readonly AppRegistration _registration;

    public AppRegistrationTests()
    {
        _app = Path.Combine(_folder.FullName, "App.exe");
        File.WriteAllBytes(_app, new byte[10 * 1024]);
        _registration = new AppRegistration("App", _app, _folder.FullName, _key);
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        _folder.Delete(recursive: true);
    }

    [Fact]
    public void Adds_and_removes_the_entries()
    {
        _registration.Add(new Version(1, 2, 3), addShortcut: true);
        using (var key = Registry.CurrentUser.OpenSubKey($@"{_key}\App")!)
        {
            Assert.Equal(("App", "1.2.3", 10), (key.GetValue("DisplayName"), key.GetValue("DisplayVersion"), key.GetValue("EstimatedSize")));
            Assert.Equal($"\"{_app}\" --uninstall", key.GetValue("UninstallString"));
        }

        var shortcut = Path.Combine(_folder.FullName, "App.lnk");
        Assert.Contains("App.exe", System.Text.Encoding.Unicode.GetString(File.ReadAllBytes(shortcut)) + System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(shortcut)), StringComparison.Ordinal);

        _registration.Remove();
        _registration.Remove();
        Assert.False(File.Exists(shortcut));
        using var removed = Registry.CurrentUser.OpenSubKey($@"{_key}\App");
        Assert.Null(removed);
    }

    [Fact]
    public void Setup_registers_what_it_installed()
    {
        var host = new SetupHost($"App-{Guid.NewGuid():N}", _app, _registration);
        Assert.True(host.StopRunningApp());
        host.Register(new Version(1, 2, 3), addShortcut: true);
        Assert.True(File.Exists(Path.Combine(_folder.FullName, "App.lnk")));
        Assert.True(Directory.Exists(Licenses.FolderFor(_app)));
        Assert.ThrowsAny<Exception>(() => host.StartAndConfirm([]));
    }

    [Fact]
    public void An_update_does_not_bring_back_a_removed_shortcut()
    {
        _registration.Add(new Version(1, 2, 3), addShortcut: false);
        Assert.False(File.Exists(Path.Combine(_folder.FullName, "App.lnk")));
    }

    [Fact]
    public void Uninstalling_removes_the_app_and_nothing_else()
    {
        var root = Path.Combine(_folder.FullName, "Pew & Pew (100%) ^");
        using var folder = new InstallFolder(root, "App", _app, TimeSpan.FromSeconds(1));
        folder.Stage();
        folder.Swap();
        Licenses.Write(Licenses.FolderFor(folder.App));
        var registration = new AppRegistration("App", folder.App, _folder.FullName, _key);
        registration.Add(new Version(1, 2, 3), addShortcut: true);
        var startup = new FakeStartup { IsEnabled = true };
        using (var busy = File.OpenRead(Directory.GetFiles(Licenses.FolderFor(folder.App)).FirstOrDefault() ?? _app))
        {
            new Uninstaller(folder, registration, startup).Run();
        }

        Assert.False(startup.IsEnabled);
        Assert.True(SpinWait.SpinUntil(() => !Directory.Exists(root), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void The_last_file_goes_once_it_is_free_and_other_files_stay()
    {
        var other = Path.Combine(_folder.FullName, "notes.txt");
        File.WriteAllText(other, "x");
        Process delete;
        using (new FileStream(_app, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            delete = Uninstaller.DeleteAfterExit(_app);
            Assert.False(delete.WaitForExit(1500));
            Assert.True(File.Exists(_app));
        }

        Assert.True(delete.WaitForExit(10_000));
        delete.Dispose();
        Assert.False(File.Exists(_app));
        Assert.True(File.Exists(other));
    }
}

[Trait("Category", "Integration")]
public class SetupWindowTests
{
    [Theory]
    [InlineData(SetupResult.Done, null)]
    [InlineData(SetupResult.Failed, "Install failed")]
    [InlineData(SetupResult.NewerInstalled, "Newer version installed")]
    [InlineData(SetupResult.AppStillRunning, "Quit PewPewBoomBoom first")]
    public void Installs_on_a_click_and_shows_only_problems(SetupResult result, string? problem) => Sta.Run(() =>
    {
        var installs = 0;
        using var finish = new ManualResetEventSlim();
        var window = new SetupWindow(new Version(1, 2, 3), () =>
        {
            finish.Wait(TimeSpan.FromSeconds(5));
            Interlocked.Increment(ref installs);
            return result;
        });
        var button = (Button)window.FindName("InstallButton");
        var message = (TextBlock)window.FindName("Message");
        window.Show();
        Sta.Settle();
        Assert.Equal("1.2.3", ((TextBlock)window.FindName("VersionText")).Text);
        Assert.Equal(0, installs);

        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        window.Close();
        Assert.True(window.IsVisible);
        finish.Set();
        var watch = Stopwatch.StartNew();
        while ((problem is null ? window.IsVisible : !message.IsVisible) && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Sta.Settle();
        }

        Assert.Equal(1, installs);
        Assert.Equal(problem is not null, window.IsVisible);
        if (problem is not null)
        {
            Assert.Equal(problem, message.Text);
            MainWindowTests.Save(window, $"setup-{result}");
            Assert.True(button.IsEnabled);
            window.Close();
        }
    });
}

[Trait("Category", "Integration")]
public sealed class SetupProgramTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ppbb-");
    private readonly AppIdentity _identity;

    public SetupProgramTests() =>
        _identity = new AppIdentity($"App-{Guid.NewGuid():N}", new Uri("https://example.test/releases"), "", IsRelease: true, _folder.FullName, new Version(1, 0, 0));

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void Only_a_release_in_the_install_folder_counts_as_installed()
    {
        var installed = Path.Combine(_folder.FullName.ToUpperInvariant(), $"{_identity.Id}.exe");
        Assert.True(new SetupProgram(_identity, installed).IsInstalled);
        Assert.Null(new SetupProgram(_identity, installed).Run(["--background"]));
        Assert.False(new SetupProgram(_identity, Path.Combine(_folder.FullName, "update", $"{_identity.Id}.exe")).IsInstalled);
        Assert.False(new SetupProgram(_identity, Path.Combine(_folder.FullName, $"{_identity.Id}-Setup.exe")).IsInstalled);
        Assert.False(new SetupProgram(_identity with { IsRelease = false }, installed).IsInstalled);
    }

    [Fact]
    public void A_build_from_source_never_installs_itself() => Assert.Null(new SetupProgram(_identity with { IsRelease = false }, @"C:\x\App.exe").Run(["--update", "1", "x"]));

    [Fact]
    public void Cleaning_up_waits_for_its_turn()
    {
        var program = new SetupProgram(_identity, Path.Combine(_folder.FullName, "App.exe"));
        var left = Path.Combine(_folder.FullName, $"{_identity.Id}.old");
        File.WriteAllText(left, "x");
        using (var setup = SetupLock.TryTake(_identity.Id, TimeSpan.Zero))
        {
            Assert.NotNull(setup);
            Assert.Null(SetupLock.TryTake(_identity.Id, TimeSpan.FromMilliseconds(50)));
            program.DropPrevious();
            Assert.True(File.Exists(left));
        }

        program.CleanUp();
        Assert.True(File.Exists(left));
        program.DropPrevious();
        Assert.False(File.Exists(left));
    }
}
