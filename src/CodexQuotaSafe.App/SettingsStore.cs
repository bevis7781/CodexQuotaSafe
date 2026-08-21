using System.Text.Json;

namespace CodexQuotaSafe.App;

internal sealed class SettingsStore
{
    private readonly string _path;

    public SettingsStore()
    {
        _path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CodexQuotaSafe",
            "settings.json");
        StartWithWindows = Load();
    }

    public bool StartWithWindows { get; private set; }

    public void SetStartWithWindows(bool enabled)
    {
        StartWithWindows = enabled;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(
            _path,
            JsonSerializer.Serialize(new SettingsDocument(enabled), new JsonSerializerOptions { WriteIndented = true }));
    }

    private bool Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return false;
            }

            return JsonSerializer.Deserialize<SettingsDocument>(File.ReadAllText(_path))?.StartWithWindows ?? false;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private sealed record SettingsDocument(bool StartWithWindows);
}
