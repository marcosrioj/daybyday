namespace DayByDay.Mail.Business.Message.Abstractions;

// CanModify is true only when the owner also allowed Gmail management: drafts, labels, stars, archive,
// read status and Trash. Reading and sending need only the two original Gmail permissions.
public sealed record GoogleMailAccess(string Email, string Token, bool CanModify = false);
