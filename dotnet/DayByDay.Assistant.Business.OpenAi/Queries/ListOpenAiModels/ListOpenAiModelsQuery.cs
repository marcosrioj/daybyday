using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Queries.ListOpenAiModels;

internal sealed record ListOpenAiModelsQuery(string Provider) : IRequest<OpenAiModelDto[]>;
