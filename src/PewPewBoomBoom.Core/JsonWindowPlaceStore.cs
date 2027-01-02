using System.Text.Json;

namespace PewPewBoomBoom.Core;

public interface IWindowPlaceStore
{
    /// <returns>Null when no place is known.</returns>
    WindowPlace? Load();

    void Save(WindowPlace place);
}

/// <summary>
/// Keeps the window's place in a JSON file of its own, so moving the window never touches the user's choices.
/// The app works without it, so problems are only reported.
/// </summary>
public sealed class JsonWindowPlaceStore(string path, Action<Exception> report) : IWindowPlaceStore
{
    public WindowPlace? Load()
    {
        try
        {
            return File.Exists(path)
                && JsonFile.Read<WindowPlace>(path) is { Width: > 0 and <= 32768, Height: > 0 and <= 32768, Scale: >= 0.25 and <= 10 } place
                && double.IsFinite(place.Scale)
                ? place
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            report(exception);
            return null;
        }
    }

    public void Save(WindowPlace place)
    {
        try
        {
            JsonFile.Write(path, place);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            report(exception);
        }
    }
}
