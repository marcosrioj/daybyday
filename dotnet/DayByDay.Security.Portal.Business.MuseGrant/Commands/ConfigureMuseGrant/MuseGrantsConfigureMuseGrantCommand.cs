using DayByDay.Models.Security.Dtos.MuseGrant;
using MediatR;

namespace DayByDay.Security.Portal.Business.MuseGrant.Commands.ConfigureMuseGrant;

public sealed class MuseGrantsConfigureMuseGrantCommand : IRequest<string>
{
    public required MuseGrantConfigureRequestDto Request
    {
        get; init;
    }
}
