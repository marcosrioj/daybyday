using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.ListEmailLabels;

internal sealed record ListEmailLabelsQuery(Guid? AccountId) : IRequest<EmailLabelDto[]>;
