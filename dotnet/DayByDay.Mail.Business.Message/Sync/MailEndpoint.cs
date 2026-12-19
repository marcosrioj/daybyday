namespace DayByDay.Mail.Business.Message.Sync;

// Pub/Sub reaches the host only through the configured public MCP hostname.
internal sealed record MailEndpoint(string? Hostname)
{
    public string? Push => string.IsNullOrEmpty(Hostname) ? null : $"https://{Hostname}{MailPush.Path}";
}
