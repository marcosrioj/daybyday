using DayByDay.Models.Assistant.Dtos.ChatGpt;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Queries.ListChatGptModels;

internal sealed record ListChatGptModelsQuery : IRequest<ChatGptModelDto[]>;
