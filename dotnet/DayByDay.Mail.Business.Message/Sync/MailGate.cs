using System.Collections.Concurrent;

namespace DayByDay.Mail.Business.Message.Sync;

// One Gmail history window of one mailbox at a time. Two users' windows run side by side, so a member's notification
// never holds back the owner's, and the same mailbox never overlaps itself.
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
