using System.IO;
using System.Text.Json;

namespace Keycaps;

/// <summary>Settings files: a missing or broken file means the defaults, and a failed save is not fatal.</summary>
static class JsonFile
{
    public static T Load<T>(string path) where T : new()
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public static void Save<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(value));
        }
        catch (IOException) { }                 // best effort: the change still applies until the app exits
        catch (UnauthorizedAccessException) { }
    }
}
