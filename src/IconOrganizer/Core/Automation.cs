namespace IconOrganizer.Core;

public enum TriggerKind { AppStarts, Time, GameFullscreen }

/// <summary>Something that switches the layout by itself.</summary>
public sealed class Trigger
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public TriggerKind Kind { get; set; }
    /// <summary>Program name without ".exe", such as "obs64".</summary>
    public string App { get; set; } = "";
    public TimeOnly Time { get; set; }
    /// <summary>The days on which the time counts; empty for every day.</summary>
    public List<DayOfWeek> Days { get; set; } = [];
    /// <summary>The preset to apply; null means Smart Sort.</summary>
    public string? PresetId { get; set; }
    /// <summary>Put the icons back when the app closes.</summary>
    public bool PutBack { get; set; }
}

/// <summary>Decides when triggers go off. It never reacts to what was already so when it first looked.</summary>
public sealed class Automation
{
    readonly Dictionary<string, (string App, bool Running)> _apps = [];
    readonly Dictionary<string, (bool On, DateTime? ChangedAt)> _fullscreen = [];
    static readonly TimeSpan Steady = TimeSpan.FromSeconds(6);
    DateTime? _last;

    public sealed record Event(Trigger Trigger, bool Ended);

    public List<Event> Check(IReadOnlyList<Trigger> triggers, Func<string, bool> isRunning, DateTime now, bool gameFullscreen = false)
    {
        var events = new List<Event>();
        foreach (var t in triggers.Where(t => t.Kind == TriggerKind.AppStarts && t.App.Length > 0))
        {
            var running = isRunning(t.App);
            if (_apps.TryGetValue(t.Id, out var before) && before.App == t.App && before.Running != running) events.Add(new(t, !running));
            _apps[t.Id] = (t.App, running);
        }

        foreach (var t in triggers.Where(t => t.Kind == TriggerKind.GameFullscreen))
        {
            if (!_fullscreen.TryGetValue(t.Id, out var state)) state = (gameFullscreen, null);
            else if (state.On == gameFullscreen) state.ChangedAt = null;
            // Looking at another window for a moment isn't the end of the game.
            else if (state.ChangedAt is null) state.ChangedAt = now;
            else if (now - state.ChangedAt >= Steady)
            {
                state = (gameFullscreen, null);
                events.Add(new(t, !gameFullscreen));
            }
            _fullscreen[t.Id] = state;
        }

        if (_last is { } last)
        {
            // After sleeping past several times, only the latest one still makes sense.
            var due = triggers.Where(t => t.Kind == TriggerKind.Time).Select(t => (Trigger: t, At: LatestBefore(t, now)))
                .Where(t => t.At > last).OrderBy(t => t.At).LastOrDefault();
            if (due.Trigger is not null) events.Add(new(due.Trigger, false));
        }
        _last = now;
        return events;
    }

    static DateTime LatestBefore(Trigger t, DateTime now)
    {
        for (var day = now.Date; ; day = day.AddDays(-1))
            if (day + t.Time.ToTimeSpan() is var at && at <= now && (t.Days.Count == 0 || t.Days.Contains(day.DayOfWeek))) return at;
    }
}
