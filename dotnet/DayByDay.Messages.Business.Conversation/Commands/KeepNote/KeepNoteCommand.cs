using DayByDay.Messages.Business.Conversation.Inbound;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.KeepNote;

// The owner wrote something that answers nothing. Asked says that OpenAI looked for what it could answer. True when the message
// was handled.
internal sealed record KeepNoteCommand(Arrival Arrival, bool Asked) : IRequest<bool>;
