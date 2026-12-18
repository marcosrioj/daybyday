using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.RevokeMcpKey;

internal sealed record RevokeMcpKeyCommand(string ExpectedKeyId) : IRequest<bool>;
