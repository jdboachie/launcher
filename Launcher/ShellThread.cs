using System.Collections.Concurrent;

namespace Launcher;

/// <summary>A single-threaded apartment for shell COM calls, one job at a time, off the UI thread.</summary>
internal sealed class ShellThread
{
    private readonly BlockingCollection<Action> _work = new();

    public ShellThread(string name, ThreadPriority priority = ThreadPriority.Normal)
    {
        var thread = new Thread(() =>
        {
            foreach (var job in _work.GetConsumingEnumerable()) job();
        })
        { IsBackground = true, Name = name, Priority = priority };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public Task<T> Run<T>(Func<T> job)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Add(() =>
        {
            try
            {
                result.SetResult(job());
            }
            catch (Exception e)
            {
                result.SetException(e);
            }
        });
        return result.Task;
    }
}
