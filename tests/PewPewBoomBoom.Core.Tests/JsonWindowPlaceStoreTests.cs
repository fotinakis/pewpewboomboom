using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public sealed class JsonWindowPlaceStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ppbb-" + Guid.NewGuid().ToString("N"));
    private readonly List<Exception> _problems = [];

    private string File => Path.Combine(_folder, "settings.window.json");

    private JsonWindowPlaceStore Store => new(File, _problems.Add);

    [Fact]
    public void Remembers_the_last_place()
    {
        Assert.Null(Store.Load());
        var place = new WindowPlace(-1200, 40, 1160, 900, 1.25, true);
        Store.Save(place with { X = 7 });
        Store.Save(place);
        Assert.Equal(place, Store.Load());
        Assert.Empty(_problems);
    }

    [Theory]
    [InlineData("{ not json", 1)]
    [InlineData("null", 0)]
    [InlineData("{}", 0)]
    [InlineData("""{"x":1,"y":1,"width":-5,"height":100,"scale":1}""", 0)]
    [InlineData("""{"x":1,"y":1,"width":500,"height":100,"scale":0}""", 0)]
    [InlineData("""{"x":1,"y":1,"width":500,"height":100,"scale":100}""", 0)]
    [InlineData("""{"x":1,"y":1,"width":500,"height":100,"scale":0.01}""", 0)]
    [InlineData("""{"x":1,"y":1,"width":50000,"height":100,"scale":1}""", 0)]
    public void A_damaged_file_counts_as_no_place(string content, int problems)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, content);
        Assert.Null(Store.Load());
        Assert.Equal(problems, _problems.Count);
    }

    [Fact]
    public void A_place_that_cant_be_saved_is_only_reported()
    {
        Directory.CreateDirectory(File);
        Store.Save(new WindowPlace(1, 2, 3, 4, 1));
        Assert.Single(_problems);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }
}
