namespace DayByDay.Mail.Business.Message.Sync;

// The single host process synchronizes one Gmail history window at a time.
internal sealed class MailGate : IDisposable
{
    public SemaphoreSlim Sync { get; } = new(1, 1);

    public void Dispose() => Sync.Dispose();
}
