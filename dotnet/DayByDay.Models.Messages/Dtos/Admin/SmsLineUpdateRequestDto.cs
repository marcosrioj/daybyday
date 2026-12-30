namespace DayByDay.Models.Messages.Dtos.Admin;

// Status is active, suspended or retired. Registration is unverified, pending, approved, not_required or rejected, and
// RegistrationReference says where the evidence is.
public sealed record SmsLineUpdateRequestDto(
    int Version,
    string Label,
    string Status,
    string Registration,
    string RegistrationReference,
    bool OptOutReady
);
