namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// Efforts are listed from the lowest to the highest reasoning level offered for the model.
public sealed record OpenAiModelDto(string Id, string Title, string[] Efforts);
