using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Queries.GetOpenAiStatus;

internal sealed record GetOpenAiStatusQuery : IRequest<OpenAiStatusDto>;
