namespace DayByDay.Models.Security.Dtos.Users;

// MaxUsers and SignupsPerHour are the sign-up limits. 0 means no limit.
public sealed record UserPageDto(UserDto[] Items, bool SignupOpen, int MaxUsers, int SignupsPerHour);
