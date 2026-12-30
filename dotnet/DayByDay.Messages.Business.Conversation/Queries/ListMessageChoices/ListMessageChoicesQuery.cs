using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ListMessageChoices;

public sealed record ListMessageChoicesQuery : IRequest<MessageChoiceDto[]>;
