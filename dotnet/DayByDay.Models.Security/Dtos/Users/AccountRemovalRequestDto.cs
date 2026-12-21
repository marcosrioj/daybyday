namespace DayByDay.Models.Security.Dtos.Users;

// The member types their own email to confirm. Nothing else identifies the account to remove.
public sealed record AccountRemovalRequestDto(string Confirmation);
