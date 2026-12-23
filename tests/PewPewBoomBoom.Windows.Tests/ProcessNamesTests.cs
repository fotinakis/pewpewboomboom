using System.Diagnostics;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.Tests;

public class ProcessNamesTests
{
    [Fact]
    public void Names_this_process_by_its_file()
    {
        var names = new ProcessNames();
        var (key, name) = names.Get(Environment.ProcessId);
        Assert.Equal(Path.GetFileName(Environment.ProcessPath)!.ToLowerInvariant(), key);
        Assert.NotEmpty(name);
    }

    [Fact]
    public void Uses_the_friendly_name_when_there_is_one()
    {
        using var explorer = Process.GetProcessesByName("explorer").FirstOrDefault();
        if (explorer is not null)
        {
            Assert.Equal(("explorer.exe", "Windows Explorer"), new ProcessNames().Get(explorer.Id));
        }
    }

    [Fact]
    public void Unknown_processes_have_no_identity()
    {
        var names = new ProcessNames();
        Assert.Null(names.Get(0).Key);
        Assert.Null(names.Get(-5).Key);
        names.KeepOnly([]);
        Assert.Null(names.Get(0).Key);
    }
}
