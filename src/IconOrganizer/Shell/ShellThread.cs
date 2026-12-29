using System.Collections.Concurrent;

namespace IconOrganizer.Shell;

/// <summary>One STA thread for all Explorer calls, so a slow or restarting Explorer never freezes the window.</summary>
public sealed class ShellThread : IDisposable
{
    readonly BlockingCollection<Action> _work = [];

    public ShellThread()
    {
        var thread = new Thread(() => { foreach (var job in _work.GetConsumingEnumerable()) job(); })
        {
            IsBackground = true,
            Name = "Shell",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public Task<T> Run<T>(Func<T> job)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Add(() =>
        {
            try { done.SetResult(job()); }
            catch (Exception e) { done.SetException(e); }
        });
        return done.Task;
    }

    public void Dispose() => _work.CompleteAdding();
}
