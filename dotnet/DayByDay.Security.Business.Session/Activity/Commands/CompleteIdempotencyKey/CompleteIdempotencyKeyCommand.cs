using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.CompleteIdempotencyKey;

internal sealed record CompleteIdempotencyKeyCommand(string Key, string Reply) : IRequest<bool>;
