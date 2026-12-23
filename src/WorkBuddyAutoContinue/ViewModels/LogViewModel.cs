using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;

namespace WorkBuddyAutoContinue.ViewModels;

public sealed partial class LogViewModel : ObservableObject
{
    private const int MaxEntries = 300;

    private readonly AppLog _log;
    private readonly LocalizationService _loc;

    public LogViewModel(AppLog log, LocalizationService localization)
    {
        _log = log;
        _loc = localization;
        Loc = localization;

        LoadRecentEntries();
        _log.EntryAdded += OnEntryAdded;
        Entries.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
        _loc.LanguageChanged += (_, _) => OnPropertyChanged(nameof(LogFileHint));
    }

    public LocalizationService Loc { get; }

    public ObservableCollection<LogEntry> Entries { get; } = [];

    public bool IsEmpty => Entries.Count == 0;

    public string LogFileHint => Loc.Format("Logs.FileHint", _log.CurrentLogFile);

    [RelayCommand]
    private void Clear() => Entries.Clear();

    private void OnEntryAdded(LogEntry entry)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Append(entry);
        }
        else
        {
            Dispatcher.UIThread.Post(() => Append(entry));
        }
    }

    private void Append(LogEntry entry)
    {
        Entries.Add(entry);
        while (Entries.Count > MaxEntries)
        {
            Entries.RemoveAt(0);
        }
    }

    private void LoadRecentEntries()
    {
        var path = _log.CurrentLogFile;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            var lines = File.ReadLines(path).TakeLast(MaxEntries);
            foreach (var line in lines)
            {
                var match = LineRegex().Match(line);
                if (match.Success)
                {
                    Entries.Add(new LogEntry(match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value));
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [GeneratedRegex(@"^\[(\d{2}:\d{2}:\d{2})\] \[([^\]]+)\] (.*)$")]
    private static partial Regex LineRegex();
}
