using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.SetCentralMemory;

// The person answers in Settings whether DayByDay is their central memory for one assistant.
internal sealed record SetCentralMemoryCommand(Guid ConnectionId, bool Confirmed) : IRequest<bool>;
