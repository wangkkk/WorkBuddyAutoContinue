using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

public sealed class SettingsStore
{
    private readonly string _path;

    public SettingsStore(string dataDirectory)
    {
        _path = Path.Combine(dataDirectory, "settings.json");
    }

    public AppSettings Load()
    {
        var settings = JsonFile.Load<AppSettings>(_path);
        settings.Normalize();
        return settings;
    }

    public void Save(AppSettings settings)
    {
        JsonFile.Save(_path, settings);
    }
}
