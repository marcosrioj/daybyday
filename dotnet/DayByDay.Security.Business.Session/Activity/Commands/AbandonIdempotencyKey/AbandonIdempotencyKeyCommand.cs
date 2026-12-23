using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.AbandonIdempotencyKey;

internal sealed record AbandonIdempotencyKeyCommand(string Key) : IRequest<bool>;
