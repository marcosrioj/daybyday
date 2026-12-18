using DayByDay.Models.Security.Dtos.MuseGrant;
using MediatR;

namespace DayByDay.Security.Portal.Business.MuseGrant.Queries.GetMuseGrant;

public sealed class MuseGrantsGetMuseGrantQuery : IRequest<MuseGrantDto>;
