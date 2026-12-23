using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;

namespace WorkBuddyAutoContinue.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly Action<bool> _onChanged;
    private readonly Action<string> _setLanguage;

    public SettingsViewModel(
        AppSettings settings,
        LocalizationService localization,
        WakeStatusViewModel wake,
        Action<bool> onChanged,
        Action<string> setLanguage)
    {
        _settings = settings;
        Loc = localization;
        Wake = wake;
        _onChanged = onChanged;
        _setLanguage = setLanguage;
        Loc.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsChinese));
            OnPropertyChanged(nameof(IsEnglish));
        };
    }

    public LocalizationService Loc { get; }

    public WakeStatusViewModel Wake { get; }

    public bool IsTargetBoth => _settings.TargetEdition == TargetEdition.Both;

    public bool IsTargetChina => _settings.TargetEdition == TargetEdition.China;

    public bool IsTargetInternational => _settings.TargetEdition == TargetEdition.International;

    public bool IsChinese => Loc.Language == "zh-CN";

    public bool IsEnglish => Loc.Language == "en-US";

    public decimal? TriggerOffsetSeconds
    {
        get => _settings.TriggerOffsetSeconds;
        set
        {
            if (value is null)
            {
                return;
            }

            var clamped = Math.Clamp((int)Math.Round(value.Value), AppSettings.MinTriggerOffsetSeconds, AppSettings.MaxTriggerOffsetSeconds);
            if (clamped != _settings.TriggerOffsetSeconds)
            {
                _settings.TriggerOffsetSeconds = clamped;
                _onChanged(false);
            }

            OnPropertyChanged();
        }
    }

    public decimal? CooldownSeconds
    {
        get => _settings.CooldownSeconds;
        set
        {
            if (value is null)
            {
                return;
            }

            var clamped = Math.Clamp((int)Math.Round(value.Value), AppSettings.MinCooldownSeconds, AppSettings.MaxCooldownSeconds);
            if (clamped != _settings.CooldownSeconds)
            {
                _settings.CooldownSeconds = clamped;
                _onChanged(false);
            }

            OnPropertyChanged();
        }
    }

    public decimal? ManualIgnoreHours
    {
        get => _settings.ManualIgnoreHours;
        set
        {
            if (value is null)
            {
                return;
            }

            var clamped = Math.Clamp((int)Math.Round(value.Value), 0, AppSettings.MaxManualIgnoreHours);
            if (clamped != _settings.ManualIgnoreHours)
            {
                _settings.ManualIgnoreHours = clamped;
                _onChanged(false);
            }

            OnPropertyChanged();
        }
    }

    public bool WakeFromSleep
    {
        get => _settings.WakeFromSleep;
        set
        {
            if (_settings.WakeFromSleep == value)
            {
                return;
            }

            _settings.WakeFromSleep = value;
            OnPropertyChanged();
            _onChanged(true);
        }
    }

    public bool StartMonitoringOnLaunch
    {
        get => _settings.StartMonitoringOnLaunch;
        set
        {
            if (_settings.StartMonitoringOnLaunch == value)
            {
                return;
            }

            _settings.StartMonitoringOnLaunch = value;
            OnPropertyChanged();
            _onChanged(false);
        }
    }

    [RelayCommand]
    private void SelectTarget(string? target)
    {
        var edition = target switch
        {
            "China" => TargetEdition.China,
            "International" => TargetEdition.International,
            _ => TargetEdition.Both,
        };

        if (_settings.TargetEdition == edition)
        {
            return;
        }

        _settings.TargetEdition = edition;
        OnPropertyChanged(nameof(IsTargetBoth));
        OnPropertyChanged(nameof(IsTargetChina));
        OnPropertyChanged(nameof(IsTargetInternational));
        _onChanged(false);
    }

    [RelayCommand]
    private void SelectLanguage(string? language) => _setLanguage(language == "en-US" ? "en-US" : "zh-CN");
}
