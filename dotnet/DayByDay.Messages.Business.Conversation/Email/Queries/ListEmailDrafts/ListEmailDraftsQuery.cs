using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.ListEmailDrafts;

internal sealed record ListEmailDraftsQuery(EmailDraftSearchRequestDto Request) : IRequest<EmailDraftPageDto>;
