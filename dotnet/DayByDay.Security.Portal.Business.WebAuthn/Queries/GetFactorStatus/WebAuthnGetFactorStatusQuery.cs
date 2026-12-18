using DayByDay.Models.Security.Dtos.WebAuthn;
using MediatR;

namespace DayByDay.Security.Portal.Business.WebAuthn.Queries.GetFactorStatus;

public sealed class WebAuthnGetFactorStatusQuery : IRequest<WebAuthnStatusDto>;
