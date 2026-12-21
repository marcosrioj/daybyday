namespace DayByDay.Security.Common.Domain;

// Each module that stores a user's data registers one. Removing a user runs every eraser, so no module
// has to know about the others and none can be forgotten without a test noticing.
public interface IUserDataEraser
{
    string Module { get; }

    Task Erase(Guid userId, CancellationToken ct);
}
