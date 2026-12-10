namespace OnyxColor.Services;

public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = "Global\\OnyxColor_SingleInstance_v1";
    private const string SignalEventName = "Global\\OnyxColor_ActivateWindow_v1";

    private Mutex? _mutex;
    private EventWaitHandle? _signalEvent;
    private RegisteredWaitHandle? _registeredWait;

    public bool IsPrimaryInstance { get; private set; }

    public bool Acquire(Action onSecondInstanceActivated)
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
            IsPrimaryInstance = createdNew;

            if (!createdNew)
            {
                try
                {
                    using var existingEvent = EventWaitHandle.OpenExisting(SignalEventName);
                    existingEvent.Set();
                }
                catch
                {
                    // Ignore if existing instance hasn't created event yet
                }
                return false;
            }

            _signalEvent = new EventWaitHandle(false, EventResetMode.AutoReset, SignalEventName);
            _registeredWait = ThreadPool.RegisterWaitForSingleObject(
                _signalEvent,
                (_, _) => onSecondInstanceActivated(),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);

            return true;
        }
        catch
        {
            IsPrimaryInstance = true;
            return true;
        }
    }

    public void Dispose()
    {
        _registeredWait?.Unregister(null);
        _signalEvent?.Dispose();
        if (IsPrimaryInstance)
        {
            try { _mutex?.ReleaseMutex(); } catch { }
        }
        _mutex?.Dispose();
    }
}
