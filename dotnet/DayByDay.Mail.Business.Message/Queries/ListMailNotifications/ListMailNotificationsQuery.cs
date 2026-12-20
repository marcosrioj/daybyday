using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.ListMailNotifications;

internal sealed record ListMailNotificationsQuery : IRequest<MailNotificationDto[]>;
