namespace ObsidianDiary.App;

#pragma warning disable CA1416
internal sealed class SingleInstanceCoordinator : IDisposable
{
    private static readonly string InstanceSuffix = GetInstanceSuffix();
    private static readonly string MutexName =
        @"Local\ObsidianJournal.SingleInstance" + InstanceSuffix;
    private static readonly string ActivationEventName =
        @"Local\ObsidianJournal.Activate" + InstanceSuffix;

    private readonly Mutex? _mutex;
    private readonly EventWaitHandle? _activationEvent;
    private readonly Thread? _listener;
    private volatile bool _stopping;

    public bool IsPrimary { get; }
    public event Action? ActivationRequested;

    private SingleInstanceCoordinator(
        bool isPrimary,
        Mutex? mutex,
        EventWaitHandle? activationEvent,
        Thread? listener)
    {
        IsPrimary = isPrimary;
        _mutex = mutex;
        _activationEvent = activationEvent;
        _listener = listener;
    }

    public static SingleInstanceCoordinator Acquire()
    {
        var mutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            SignalExisting();
            return new SingleInstanceCoordinator(false, null, null, null);
        }

        var activationEvent = new EventWaitHandle(
            false,
            EventResetMode.AutoReset,
            ActivationEventName,
            out _);
        SingleInstanceCoordinator? coordinator = null;
        var listener = new Thread(() =>
        {
            while (!coordinator!._stopping)
            {
                try
                {
                    if (!coordinator._activationEvent!.WaitOne())
                    {
                        continue;
                    }
                    if (!coordinator._stopping)
                    {
                        coordinator.ActivationRequested?.Invoke();
                    }
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        })
        {
            IsBackground = true,
            Name = "Obsidian Journal activation"
        };
        coordinator = new SingleInstanceCoordinator(
            true,
            mutex,
            activationEvent,
            listener);
        listener.Start();
        return coordinator;
    }

    public void Dispose()
    {
        if (!IsPrimary)
        {
            return;
        }
        _stopping = true;
        try
        {
            _activationEvent?.Set();
            _listener?.Join(TimeSpan.FromSeconds(1));
        }
        catch (ObjectDisposedException)
        {
        }
        _activationEvent?.Dispose();
        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }
        _mutex?.Dispose();
    }

    private static void SignalExisting()
    {
        EventWaitHandle? activationEvent = null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                activationEvent = EventWaitHandle.OpenExisting(ActivationEventName);
                break;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                Thread.Sleep(25);
            }
        }
        if (activationEvent is null)
        {
            throw new InvalidOperationException("已有一个实例正在运行，但无法唤回。");
        }
        using (activationEvent)
        {
            activationEvent.Set();
        }
    }

    private static string GetInstanceSuffix()
    {
        // Lets isolated UI checks run beside the user's installed instance.
        var value = Environment.GetEnvironmentVariable(
            "OBSIDIAN_DIARY_INSTANCE_SUFFIX");
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }
        var safe = new string(value
            .Where(character => char.IsAsciiLetterOrDigit(character) || character == '-')
            .Take(32)
            .ToArray());
        return safe.Length == 0 ? string.Empty : "." + safe;
    }
}
#pragma warning restore CA1416
