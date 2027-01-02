using System.Diagnostics;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.Tests;

[Trait("Category", "Integration")]
public class ProcessNamesTests
{
    [Fact]
    public void Names_this_process_by_its_file()
    {
        var names = new ProcessNames();
        var (key, name, path) = names.Get(Environment.ProcessId);
        Assert.Equal(Path.GetFileName(Environment.ProcessPath)!.ToLowerInvariant(), key);
        Assert.NotEmpty(name);
        Assert.Equal(Environment.ProcessPath, path, ignoreCase: true);
    }

    [Fact]
    public void Uses_the_friendly_name_when_there_is_one()
    {
        using var explorer = Process.GetProcessesByName("explorer").FirstOrDefault();
        if (explorer is not null)
        {
            var (key, name, _) = new ProcessNames().Get(explorer.Id);
            Assert.Equal(("explorer.exe", "Windows Explorer"), (key, name));
        }
    }

    [Fact]
    public void Unknown_processes_have_no_identity()
    {
        var names = new ProcessNames();
        Assert.Null(names.Get(0).Key);
        Assert.Null(names.Get(-5).Key);
        Assert.Null(names.Get(int.MaxValue).Key);
        var current = names.Get(Environment.ProcessId);
        Assert.NotNull(current.Key);
        Assert.Equal(current, names.Get(Environment.ProcessId));
        names.KeepOnly([]);
        Assert.Null(names.Get(0).Key);
    }
}
