namespace IconOrganizer.Core;

/// <summary>What to do with the icons when a known set of screens comes back.</summary>
public enum SetupRule { RestoreLast, UsePreset, Ask, Nothing }

/// <summary>Everything remembered about one set of screens.</summary>
public sealed class SetupProfile
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public DisplaySetup Setup { get; set; } = new();
    public SetupRule Rule { get; set; } = SetupRule.RestoreLast;
    public string? PresetId { get; set; }
    /// <summary>Where the icons were the last time these screens were connected.</summary>
    public Layout? Last { get; set; }
    public DateTime LastSeen { get; set; }
}

/// <summary>
/// Watches which screens are connected and remembers the icons for each set of screens.
///
/// When a screen is unplugged, Windows moves its icons elsewhere, often before anyone is told that the
/// screens changed. So the last layout is recorded in two steps: a new layout is first only a candidate,
/// and it is kept once the screens have stayed the same for a while after it was read. Any display
/// change throws the candidate away.
/// </summary>
public sealed class SetupTracker(TimeSpan settle, TimeSpan snapshotEvery, TimeSpan confirmAfter)
{
    DateTime? _changingSince;
    string _seenKey = "";
    Layout? _candidate;
    DateTime _nextSnapshot;

    /// <summary>The set of screens in use, or empty until the first one is settled.</summary>
    public string ActiveKey { get; private set; } = "";
    public bool Changing => _changingSince is not null;

    /// <summary>True while a decision is pending; the remembered layout must not be overwritten meanwhile.</summary>
    public bool Hold { get; set; }

    /// <summary>Starts with the setup that was in use when the app last ran.</summary>
    public void Resume(string activeKey) => ActiveKey = _seenKey = activeKey;

    /// <summary>Windows said the screens changed. They may well end up the same as before, but with the icons moved.</summary>
    public void DisplayChanged(DateTime now)
    {
        _changingSince = now;
        _candidate = null;
    }

    public enum Step { None, TakeSnapshot, SetupChanged }

    /// <summary>Call every second or two. <paramref name="busy"/> delays reacting, for example during a fullscreen game.</summary>
    public Step Tick(string currentKey, DateTime now, bool busy = false)
    {
        if (currentKey.Length == 0) { DisplayChanged(now); return Step.None; }
        if (currentKey != _seenKey)
        {
            _seenKey = currentKey;
            DisplayChanged(now);
        }

        if (_changingSince is { } since)
        {
            if (now - since < settle || busy) return Step.None;
            _changingSince = null;
            ActiveKey = currentKey;
            _nextSnapshot = now + snapshotEvery;
            return Step.SetupChanged;
        }

        if (Hold || now < _nextSnapshot) return Step.None;
        _nextSnapshot = now + (_candidate is null ? snapshotEvery : confirmAfter);
        return Step.TakeSnapshot;
    }

    /// <summary>
    /// Offers a freshly read layout. Returns the layout to store, or null if nothing should be stored yet.
    /// </summary>
    public Layout? Offer(Layout layout, Layout? stored, DateTime now)
    {
        if (Hold || Changing || layout.Setup.Key != ActiveKey || layout.Icons.Count == 0)
        {
            _candidate = null;
            return null;
        }
        if (layout.SamePositions(stored)) { _candidate = null; return null; }
        if (_candidate is not null && layout.SamePositions(_candidate) && now - _candidate.SavedAt >= confirmAfter)
        {
            _candidate = null;
            return layout;
        }
        if (!layout.SamePositions(_candidate)) _candidate = layout;
        _nextSnapshot = now + confirmAfter;
        return null;
    }
}
