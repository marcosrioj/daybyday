using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.ListSmsConsents;

public sealed record ListSmsConsentsQuery(Guid ParticipantId) : IRequest<SmsConsentDto[]>;
