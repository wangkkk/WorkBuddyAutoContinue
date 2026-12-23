using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;

namespace WorkBuddyAutoContinue.ViewModels;

public sealed partial class PresetItemViewModel : ObservableObject
{
    private readonly PresetsViewModel _owner;

    public PresetItemViewModel(PresetsViewModel owner, LocalizationService localization, string text)
    {
        _owner = owner;
        Loc = localization;
        _text = text;
    }

    public LocalizationService Loc { get; }

    public int Number { get; private set; }

    public string Label => Loc.Format("Presets.ItemLabel", Number);

    [ObservableProperty]
    private string _text;

    public bool CanMoveUp { get; private set; }

    public bool CanMoveDown { get; private set; }

    public bool CanRemove { get; private set; }

    public void SetPosition(int number, bool canMoveUp, bool canMoveDown, bool canRemove)
    {
        Number = number;
        CanMoveUp = canMoveUp;
        CanMoveDown = canMoveDown;
        CanRemove = canRemove;
        OnPropertyChanged(nameof(Number));
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
        OnPropertyChanged(nameof(CanRemove));
    }

    public void RefreshLanguage() => OnPropertyChanged(nameof(Label));

    partial void OnTextChanged(string value) => _owner.OnPresetTextChanged();

    [RelayCommand]
    private void MoveUp() => _owner.MoveUp(this);

    [RelayCommand]
    private void MoveDown() => _owner.MoveDown(this);

    [RelayCommand]
    private void Remove() => _owner.Remove(this);
}

public sealed partial class PresetsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly AutoContinueService _service;
    private readonly Action _onChanged;
    private int _continuationCount;

    public PresetsViewModel(AppSettings settings, LocalizationService localization, AutoContinueService service, Action onChanged)
    {
        _settings = settings;
        Loc = localization;
        _service = service;
        _onChanged = onChanged;

        foreach (var text in settings.GetPresetsSnapshot())
        {
            Presets.Add(new PresetItemViewModel(this, Loc, text));
        }

        RefreshPositions();
        Loc.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CounterTitle));
            OnPropertyChanged(nameof(NextPresetText));
            foreach (var item in Presets)
            {
                item.RefreshLanguage();
            }
        };
    }

    public LocalizationService Loc { get; }

    public ObservableCollection<PresetItemViewModel> Presets { get; } = [];

    public string CounterTitle => Loc.Format("Presets.CounterTitle", _continuationCount);

    public string NextPresetText => PresetText.Next(Loc, _settings, _continuationCount, Presets.Count);

    public bool AlwaysUseFirstPreset
    {
        get => _settings.AlwaysUseFirstPreset;
        set
        {
            if (_settings.AlwaysUseFirstPreset == value)
            {
                return;
            }

            _settings.AlwaysUseFirstPreset = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowClampHint));
            OnPropertyChanged(nameof(NextPresetText));
            _onChanged();
        }
    }

    public bool ShowClampHint => !_settings.AlwaysUseFirstPreset;

    public void ApplySnapshot(int continuationCount)
    {
        if (_continuationCount == continuationCount)
        {
            return;
        }

        _continuationCount = continuationCount;
        OnPropertyChanged(nameof(CounterTitle));
        OnPropertyChanged(nameof(NextPresetText));
    }

    public void OnPresetTextChanged() => SavePresets();

    public void MoveUp(PresetItemViewModel item)
    {
        var index = Presets.IndexOf(item);
        if (index <= 0)
        {
            return;
        }

        Presets.Move(index, index - 1);
        RefreshPositions();
        SavePresets();
    }

    public void MoveDown(PresetItemViewModel item)
    {
        var index = Presets.IndexOf(item);
        if (index < 0 || index >= Presets.Count - 1)
        {
            return;
        }

        Presets.Move(index, index + 1);
        RefreshPositions();
        SavePresets();
    }

    public void Remove(PresetItemViewModel item)
    {
        if (Presets.Count <= 1)
        {
            return;
        }

        Presets.Remove(item);
        RefreshPositions();
        SavePresets();
    }

    [RelayCommand]
    private void Add()
    {
        Presets.Add(new PresetItemViewModel(this, Loc, ""));
        RefreshPositions();
        SavePresets();
    }

    [RelayCommand]
    private void ResetCounter()
    {
        _service.ResetContinuationCount();
        ApplySnapshot(0);
    }

    private void RefreshPositions()
    {
        for (var index = 0; index < Presets.Count; index++)
        {
            Presets[index].SetPosition(index + 1, index > 0, index < Presets.Count - 1, Presets.Count > 1);
        }
    }

    private void SavePresets()
    {
        _settings.SetPresets(Presets.Select(item => item.Text));
        OnPropertyChanged(nameof(NextPresetText));
        _onChanged();
    }
}
