namespace DayByDay.Models.Messages.Dtos.Email;

// What one email may hold now. The file limits are those that an admin set.
public sealed record EmailBoundsDto(
    int Recipients,
    int SubjectCharacters,
    int BodyCharacters,
    int Files,
    long FileBytes
);
