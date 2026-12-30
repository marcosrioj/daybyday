using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.FindEmail;

public sealed record FindEmailQuery(EmailFindRequestDto Request) : IRequest<EmailFindDto[]>;
