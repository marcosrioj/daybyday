using DayByDay.Security;
using Microsoft.AspNetCore.SignalR;
using DayByDay.Models.Security.Constants;

namespace DayByDay.Host.Hubs;

public sealed class Changes(Vault vault) : Hub
{
    public override Task OnConnectedAsync()
    {
        var token = vault.Authorize(Context.GetHttpContext()!.Request.Cookies[SessionCookies.Cookie]);
        var context = Context;
        var registration = token.Register(context.Abort);
        context.ConnectionAborted.Register(registration.Dispose);
        return base.OnConnectedAsync();
    }
}
