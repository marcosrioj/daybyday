namespace DayByDay.Models.Messages.Dtos.Admin;

// The addresses to enter at the provider. Null without a public hostname.
public sealed record SmsEndpointsDto(string? InboundUrl, string? StatusUrl);
