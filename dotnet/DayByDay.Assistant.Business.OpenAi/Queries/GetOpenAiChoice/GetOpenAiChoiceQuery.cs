using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Queries.GetOpenAiChoice;

internal sealed record GetOpenAiChoiceQuery : IRequest<OpenAiChoiceDto>;
