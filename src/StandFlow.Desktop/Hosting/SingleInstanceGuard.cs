using System.Runtime.InteropServices;

namespace StandFlow.Desktop.Hosting;

/// <summary>
/// Instancia única (§9): Mutex <c>Local\StandFlow.SingleInstance</c>. La segunda instancia señala el evento
/// <c>Local\StandFlow.Activate</c> para que la primera muestre su ventana, y termina.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private const string MutexName = @"Local\StandFlow.SingleInstance";
    private const string ActivateEventName = @"Local\StandFlow.Activate";
    private const int AsfwAny = -1;

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activate;
    private readonly RegisteredWaitHandle _registration;
    private int _disposed;

    private SingleInstanceGuard(Mutex mutex, EventWaitHandle activate, Action onActivateRequested)
    {
        _mutex = mutex;
        _activate = activate;
        // Callback en un hilo del pool: quien lo recibe debe pasar al hilo de UI.
        _registration = ThreadPool.RegisterWaitForSingleObject(
            _activate, (_, _) => onActivateRequested(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Toma la instancia única; null si otra instancia ya la tiene.</summary>
    /// <param name="onActivateRequested">Se invoca en un hilo del pool cuando otra instancia pide activar la ventana.</param>
    public static SingleInstanceGuard? TryAcquire(Action onActivateRequested)
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }

        var activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        return new SingleInstanceGuard(mutex, activate, onActivateRequested);
    }

    /// <summary>Pide a la instancia existente que muestre su ventana (le cede el primer plano).</summary>
    public static void SignalExisting()
    {
        if (!EventWaitHandle.TryOpenExisting(ActivateEventName, out var handle)) return;
        using (handle)
        {
            // La instancia nueva suele estar en primer plano (la lanzó el usuario): permite que la otra lo tome.
            AllowSetForegroundWindow(AsfwAny);
            handle.Set();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _registration.Unregister(null);
        _activate.Dispose();
        try { _mutex.ReleaseMutex(); }
        catch (ApplicationException) { /* liberado desde otro hilo: el SO lo libera al terminar el proceso */ }
        _mutex.Dispose();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);
}
