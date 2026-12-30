using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ListNotifications;

internal sealed record ListNotificationsQuery : IRequest<MessageNotificationDto[]>;
