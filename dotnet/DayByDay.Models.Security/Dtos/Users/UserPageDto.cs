namespace DayByDay.Models.Security.Dtos.Users;

public sealed record UserPageDto(UserDto[] Items, bool SignupOpen);
