using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.DeleteDraft;

internal sealed record DeleteDraftCommand(MessageRefDto Draft) : IRequest<bool>;
