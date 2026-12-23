using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace WorkBuddyAutoContinue.Services;

public sealed class LocalizationService : INotifyPropertyChanged
{
    public static readonly string[] SupportedLanguages = ["zh-CN", "en-US"];

    private Dictionary<string, string> _strings = [];

    public string Language { get; private set; } = "zh-CN";

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? LanguageChanged;

    public string this[string key] => _strings.TryGetValue(key, out var value) ? value : key;

    public string Format(string key, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, this[key], args);

    public string Stage(string stageKey) => this["Log.Stage." + stageKey];

    public void SetLanguage(string language, bool raiseEvents = true)
    {
        var normalized = language == "en-US" ? "en-US" : "zh-CN";
        Load(normalized);
        ApplyCulture(normalized);

        if (!raiseEvents)
        {
            return;
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void ApplyCulture(string language)
    {
        var culture = new CultureInfo(language);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    private void Load(string language)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = $"WorkBuddyAutoContinue.Assets.i18n.{language}.json";
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing localization resource: {resourceName}");
        _strings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
        Language = language;
    }
}
