using DayByDay.Models.Security.Dtos.WebAuthn;
using MediatR;

namespace DayByDay.Security.Business.WebAuthn.Queries.GetFactorStatus;

public sealed class WebAuthnGetFactorStatusQuery : IRequest<WebAuthnStatusDto>;
