using System.Collections.Concurrent;

namespace DayByDay.Mail.Business.Message.Sync;

// One review of one mailbox at a time. Two users' reviews run side by side.
internal sealed class MailGate : IDisposable
{
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> gates = new();

    public SemaphoreSlim For(Guid user) => gates.GetOrAdd(user, _ => new SemaphoreSlim(1, 1));

    public void Dispose()
    {
        foreach (var gate in gates.Values)
        {
            gate.Dispose();
        }
    }
}
