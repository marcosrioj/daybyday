namespace DayByDay.Mail.Business.Message.Sync;

// The Pub/Sub topic, subscription and service account belong to the installation, so they come from the owner's
// settings whoever the request acts for. Each user keeps their own triage choices and Gmail cursor beside them.
internal sealed class MailInstallation(MailStore owner)
{
    public MailState Read() => owner.Read();

    public bool PushReady(MailEndpoint endpoint)
    {
        var settings = owner.Read();
        return endpoint.Push != null
            && settings.Topic != null
            && settings.Subscription != null
            && settings.ServiceAccount != null;
    }
}
