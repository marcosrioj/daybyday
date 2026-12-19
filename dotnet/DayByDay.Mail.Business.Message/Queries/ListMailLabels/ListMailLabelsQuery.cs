using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.ListMailLabels;

internal sealed record ListMailLabelsQuery : IRequest<MailLabelDto[]>;
