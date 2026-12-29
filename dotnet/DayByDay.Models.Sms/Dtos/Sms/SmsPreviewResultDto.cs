namespace DayByDay.Models.Sms.Dtos.Sms;

// The final text with everything DayByDay adds, who gets it and what it should cost. The cost is an estimate in millionths
// of Currency. Codes in the text are placeholders of the same length. Approval names exactly this text, item and recipient.
// Problem says why it cannot be sent now, or is null.
public sealed record SmsPreviewResultDto(
    string Text,
    string MaskedRecipient,
    int Characters,
    int Segments,
    string Encoding,
    string Currency,
    long EstimateMicros,
    string Approval,
    string? Problem
);
