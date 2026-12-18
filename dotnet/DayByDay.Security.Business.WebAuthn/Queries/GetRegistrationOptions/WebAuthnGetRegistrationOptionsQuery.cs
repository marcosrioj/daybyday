using System.Text.Json;
using MediatR;

namespace DayByDay.Security.Business.WebAuthn.Queries.GetRegistrationOptions;

public sealed class WebAuthnGetRegistrationOptionsQuery : IRequest<JsonElement>;
