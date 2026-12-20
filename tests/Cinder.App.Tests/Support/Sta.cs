using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;

namespace Cinder.App.Tests.Support;

// WPF objects (views, resource dictionaries) need an STA thread. Runs test bodies on a single
// persistent STA thread so tests avoid per-test Dispatcher/MediaContext teardown overhead.
public static class Sta
{
    private static readonly Lazy<StaWorker> Worker = new(() => new StaWorker());

    public static T Run<T>(Func<T> action)
    {
        T result = default!;
        Run(() => { result = action(); });
        return result;
    }

    public static void Run(Action action)
    {
        var worker = Worker.Value;
        if (Environment.CurrentManagedThreadId == worker.ThreadId)
        {
            action();
            return;
        }

        using var done = new ManualResetEventSlim(false);
        var item = new WorkItem(action, done);
        worker.Enqueue(item);
        done.Wait();
        item.Failure?.Throw();
    }

    private sealed class WorkItem(Action action, ManualResetEventSlim done)
    {
        public Action Action { get; } = action;
        public ManualResetEventSlim Done { get; } = done;
        public ExceptionDispatchInfo? Failure { get; set; }
    }

    private sealed class StaWorker
    {
        private readonly BlockingCollection<WorkItem> _queue = [];
        private int _threadId;

        public StaWorker()
        {
            using var ready = new ManualResetEventSlim(false);
            var thread = new Thread(() => RunLoop(ready))
            {
                Name = "Cinder.Tests.STA",
                IsBackground = true,
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();
        }

        public int ThreadId => Volatile.Read(ref _threadId);

        public void Enqueue(WorkItem item) => _queue.Add(item);

        private void RunLoop(ManualResetEventSlim ready)
        {
            // Application's static constructor registers the pack:// scheme that XAML resource URIs
            // use. The app always has one; tests may not have touched it yet.
            RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
            Volatile.Write(ref _threadId, Environment.CurrentManagedThreadId);
            ready.Set();

            foreach (var item in _queue.GetConsumingEnumerable())
            {
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                    item.Action();
                }
                catch (Exception ex)
                {
                    item.Failure = ExceptionDispatchInfo.Capture(ex);
                }
                finally
                {
                    try
                    {
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    }
                    catch
                    {
                        // Ignore cleanup errors if a test shut down its own dispatcher.
                    }
                    SynchronizationContext.SetSynchronizationContext(null);
                    item.Done.Set();
                }
            }
        }
    }
}
