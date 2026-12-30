namespace IconOrganizer.Core;

public enum TriggerKind { AppStarts, Time, GameFullscreen, Network, Gamepad, Battery }

/// <summary>Something that switches the layout by itself.</summary>
public sealed class Trigger
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public TriggerKind Kind { get; set; }
    /// <summary>Program name without ".exe", such as "obs64", or the name of a network.</summary>
    public string App { get; set; } = "";
    public TimeOnly Time { get; set; }
    /// <summary>The days on which the time counts; empty for every day.</summary>
    public List<DayOfWeek> Days { get; set; } = [];
    /// <summary>The preset to apply; null means Smart Sort.</summary>
    public string? PresetId { get; set; }
    /// <summary>Put the icons back when it is over, such as when the app closes.</summary>
    public bool PutBack { get; set; }
}

/// <summary>Decides when triggers go off. It never reacts to what was already so when it first looked.</summary>
public sealed class Automation
{
    readonly Dictionary<string, (string App, bool On, DateTime? ChangedAt)> _states = [];
    static readonly TimeSpan Steady = TimeSpan.FromSeconds(6);
    DateTime? _last;

    public sealed record Event(Trigger Trigger, bool Ended);

    /// <param name="isOn">Whether what a trigger waits for is so now. Not asked for programs and times.</param>
    public List<Event> Check(IReadOnlyList<Trigger> triggers, Func<string, bool> isRunning, DateTime now, Func<Trigger, bool>? isOn = null)
    {
        var events = new List<Event>();
        foreach (var t in triggers.Where(t => t.Kind != TriggerKind.Time && (t.App.Length > 0 || t.Kind is not (TriggerKind.AppStarts or TriggerKind.Network))))
        {
            var app = t.Kind == TriggerKind.AppStarts;
            var on = app ? isRunning(t.App) : isOn?.Invoke(t) == true;
            if (!_states.TryGetValue(t.Id, out var state) || state.App != t.App) state = (t.App, on, null);
            else if (state.On == on) state.ChangedAt = null;
            else
            {
                // Looking at another window for a moment isn't the end of the game, and networks come and go.
                state.ChangedAt ??= now;
                if (app || now - state.ChangedAt >= Steady)
                {
                    state = (t.App, on, null);
                    events.Add(new(t, !on));
                }
            }
            _states[t.Id] = state;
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
