using DayByDay.Models.Assistant.Dtos.ChatGpt;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Queries.GetChatGptStatus;

internal sealed record GetChatGptStatusQuery : IRequest<ChatGptStatusDto>;
