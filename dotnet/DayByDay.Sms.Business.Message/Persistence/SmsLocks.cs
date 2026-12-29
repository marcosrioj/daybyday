using DayByDay.Sms.Common.Persistence.DbContext;

namespace DayByDay.Sms.Business.Message.Persistence;

// Locks that last as long as a transaction. Code that needs several takes them in this order, so that no two wait for each
// other: the user, an attempt, the messaging service, the spending.
internal static class SmsLocks
{
    private const long Service = 7443101;
    private const long User = 7443102;
    private const long Attempt = 7443103;
    private const long Spending = 7443104;

    // The conversations, codes and messages of one user.
    public static Task LockUser(this SmsDbContext db, CancellationToken ct) =>
        db.AcquireLock(User, db.UserScope, ct);

    // The state of one attempt, which the answer, a callback and a check can report at the same time.
    public static Task LockAttempt(this SmsDbContext db, Guid attempt, CancellationToken ct) =>
        db.AcquireLock(Attempt, attempt, ct);

    // Everything that counts for all numbers of one messaging service: who has a number, what arrives and who opted out.
    public static Task LockService(this SmsDbContext db, string serviceSid, CancellationToken ct) =>
        db.AcquireLock(Service, Guid.ParseExact(serviceSid.AsSpan(2), "N"), ct);

    // The budget of the whole installation.
    public static Task LockSpending(this SmsDbContext db, CancellationToken ct) =>
        db.AcquireLock(Spending, ct);
}
