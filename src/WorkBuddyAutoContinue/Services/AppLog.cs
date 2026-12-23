using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

public sealed class AppLog
{
    private readonly LocalizationService _localization;
    private readonly string? _logDirectory;
    private readonly object _fileGate = new();

    public AppLog(LocalizationService localization, string? logDirectory)
    {
        _localization = localization;
        _logDirectory = logDirectory;
    }

    public event Action<LogEntry>? EntryAdded;

    public string CurrentLogFile =>
        _logDirectory is null
            ? ""
            : Path.Combine(_logDirectory, $"{DateTimeOffset.Now:yyyy-MM-dd}.log");

    public void Info(string stageKey, string message) => Write(stageKey, message);

    public void Warn(string stageKey, string message) => Write(stageKey, message);

    private void Write(string stageKey, string message)
    {
        var now = DateTimeOffset.Now;
        var entry = new LogEntry(now.ToString("HH:mm:ss"), _localization.Stage(stageKey), message);
        EntryAdded?.Invoke(entry);

        if (_logDirectory is null)
        {
            return;
        }

        lock (_fileGate)
        {
            try
            {
                Directory.CreateDirectory(_logDirectory);
                var line = $"[{entry.Time}] [{entry.Stage}] {entry.Message}{Environment.NewLine}";
                File.AppendAllText(Path.Combine(_logDirectory, $"{now:yyyy-MM-dd}.log"), line);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
