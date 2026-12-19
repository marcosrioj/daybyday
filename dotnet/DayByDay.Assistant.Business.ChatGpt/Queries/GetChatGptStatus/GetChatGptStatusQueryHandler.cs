using DayByDay.Assistant.Business.ChatGpt.OpenAi;
using DayByDay.Models.Assistant.Dtos.ChatGpt;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Queries.GetChatGptStatus;

internal sealed class GetChatGptStatusQueryHandler(ChatGptAccount account)
    : IRequestHandler<GetChatGptStatusQuery, ChatGptStatusDto>
{
    public Task<ChatGptStatusDto> Handle(GetChatGptStatusQuery query, CancellationToken ct) =>
        Task.FromResult(account.Status());
}
