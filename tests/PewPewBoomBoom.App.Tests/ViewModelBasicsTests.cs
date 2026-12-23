using System.Collections.ObjectModel;
using PewPewBoomBoom.App.ViewModels;

namespace PewPewBoomBoom.App.Tests;

public class CollectionSyncTests
{
    [Theory]
    [InlineData("abc", "abc", 0)]
    [InlineData("abc", "cab", 1)]
    [InlineData("abc", "ac", 2)]
    [InlineData("", "ab", 2)]
    [InlineData("ab", "", 2)]
    [InlineData("abc", "xc", 4)]
    public void Rows_follow_the_items_and_are_reused(string from, string to, int maximumChanges)
    {
        var rows = new ObservableCollection<object[]>(from.Select(c => new object[] { c.ToString() }));
        var originals = rows.ToDictionary(r => (string)r[0]);
        var changes = 0;
        rows.CollectionChanged += (_, _) => changes++;

        CollectionSync.Update(rows, [.. to.Select(c => c.ToString())], r => (string)r[0], s => s, s => [s], (_, _) => { });

        Assert.Equal(to, string.Concat(rows.Select(r => r[0])));
        Assert.All(rows, r => Assert.True(!originals.TryGetValue((string)r[0], out var original) || ReferenceEquals(original, r)));
        Assert.InRange(changes, 0, maximumChanges);
    }
}

public class ObservableObjectTests
{
    private sealed class Sample : ObservableObject
    {
        private int _value;

        public int Value
        {
            get => _value;
            set => Set(ref _value, value);
        }
    }

    [Fact]
    public void Announces_changes_by_name()
    {
        var sample = new Sample();
        var names = new List<string?>();
        sample.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        sample.Value = 1;
        sample.Value = 1;

        Assert.Equal(["Value"], names);
    }
}

public class CommandTests
{
    [Fact]
    public void Runs_its_action()
    {
        var runs = 0;
        var command = new Command(() => runs++);
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        Assert.Equal(1, runs);
    }
}
