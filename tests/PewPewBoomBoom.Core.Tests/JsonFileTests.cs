using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class JsonFileTests
{
    [Fact]
    public void Replaces_a_file_in_a_new_folder_and_leaves_nothing_else()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ppbb-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(folder, "value.json");
            JsonFile.Write(path, ChannelId.Game);
            JsonFile.Write(path, ChannelId.Chat);
            Assert.Equal("\"chat\"", File.ReadAllText(path));
            Assert.Equal(ChannelId.Chat, JsonFile.Read<ChannelId>(path));
            Assert.Single(Directory.GetFiles(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
