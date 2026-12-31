using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.ChangeMessageRetention;

internal sealed record ChangeMessageRetentionCommand(MessageRetentionRequestDto Request) : IRequest<bool>;
