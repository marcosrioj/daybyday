using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.AnswerCentralMemory;

// The answer that an assistant brings back from the form it showed. Returns false when no form is waiting for one.
internal sealed record AnswerCentralMemoryCommand(Guid ConnectionId, bool Confirmed) : IRequest<bool>;
