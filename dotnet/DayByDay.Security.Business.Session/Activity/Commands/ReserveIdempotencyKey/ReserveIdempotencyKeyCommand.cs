using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.ReserveIdempotencyKey;

// Answers the reply of the same earlier call, or null when this call has to run. Hash is the digest of the request.
internal sealed record ReserveIdempotencyKeyCommand(string Key, string Action, string Hash)
    : IRequest<string?>;
