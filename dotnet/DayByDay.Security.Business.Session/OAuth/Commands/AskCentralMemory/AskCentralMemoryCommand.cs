using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.AskCentralMemory;

// Marks the question about the central memory as asked and returns it, or null when it is not time to ask. Form is true
// when the assistant can show the question to the user itself.
internal sealed record AskCentralMemoryCommand(Guid ConnectionId, bool Form) : IRequest<string?>;
