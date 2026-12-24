using System.Data.Common;

namespace DayByDay.Security.Common.Domain;

// Each module that keeps text which the key of a user protects registers one. Creating or changing the key runs all of
// them, so no module has to know about the others.
public interface IUserDataSealer
{
    string Module { get; }

    // Opens everything of the user with the current key, or takes it as plain text when there is none, and seals it with
    // the next one. Rows are written in the transaction of the caller, who commits them together with the key.
    Task Seal(Guid userId, UserKey? current, UserKey next, DbTransaction transaction, CancellationToken ct);
}
