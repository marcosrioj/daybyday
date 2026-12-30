using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.SearchEmail;

internal sealed record SearchEmailQuery(EmailSearchRequestDto Request) : IRequest<EmailSearchPageDto>;
