using DayByDay.Messages.Business.Conversation.Email;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Gmail;

// How Gmail reports new mail: it publishes to a Pub/Sub topic, whose push subscription calls this installation signed by
// a service account. An admin sets the three names, and they are read every time. Pub/Sub reaches the host only through
// the public MCP hostname.
internal sealed class GmailPush(IVariables variables, string? hostname)
{
    public string? Endpoint => string.IsNullOrEmpty(hostname) ? null : $"https://{hostname}{EmailPush.Path}";
    public string? Topic => Read(Variables.GmailTopic);
    public string? Subscription => Read(Variables.GmailSubscription);
    public string? ServiceAccount => Read(Variables.GmailServiceAccount);

    public bool Ready => Endpoint != null && Topic != null && Subscription != null && ServiceAccount != null;

    private string? Read(string name) => variables.Get(name) is { Length: > 0 } value ? value : null;
}
