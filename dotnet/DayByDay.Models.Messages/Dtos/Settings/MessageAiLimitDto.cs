namespace DayByDay.Models.Messages.Dtos.Settings;

// How often OpenAI was asked for this user today, and how often it may be. Channel is empty when the limit counts all of them.
public sealed record MessageAiLimitDto(string Operation, string Channel, int Used, int Limit);
