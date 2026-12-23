using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

public sealed class StateStore
{
    private static readonly TimeSpan HandledRetention = TimeSpan.FromDays(7);
    private const int MaxHandledNotices = 300;

    private readonly string _path;

    public StateStore(string dataDirectory)
    {
        _path = Path.Combine(dataDirectory, "state.json");
    }

    public AppState Load()
    {
        var state = JsonFile.Load<AppState>(_path);
        var cutoff = DateTimeOffset.UtcNow - HandledRetention;

        state.HandledNotices = state.HandledNotices
            .Where(item => item.HandledAt >= cutoff && !string.IsNullOrEmpty(item.Key))
            .TakeLast(MaxHandledNotices)
            .ToList();

        state.ContinuationCount = Math.Max(0, state.ContinuationCount);
        return state;
    }

    public void Save(AppState state)
    {
        JsonFile.Save(_path, state);
    }
}
