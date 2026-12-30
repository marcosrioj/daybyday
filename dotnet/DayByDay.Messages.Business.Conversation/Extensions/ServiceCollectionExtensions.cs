using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Business.Conversation.Email;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Email.Service;
using DayByDay.Messages.Business.Conversation.Gmail;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Reminders;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Service;
using DayByDay.Messages.Business.Conversation.Simulation;
using DayByDay.Messages.Business.Conversation.Sms;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Projections;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Business.Conversation.Sms.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Service;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Business.Conversation.Twilio;
using DayByDay.Messages.Common.Persistence.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Messages.Business.Conversation.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMessagesBusiness(this IServiceCollection services)
    {
        services.AddMessagesPersistence();
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        AddShared(services);
        AddSms(services);
        AddTwilio(services);
        AddEmail(services);
        AddGmail(services);
        return services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<MessagesService>()
        );
    }

    // What every channel uses. Each request and each run reads and writes the rows of the user it acts for.
    private static void AddShared(IServiceCollection services)
    {
        services.AddSingleton<MessageCounters>();
        services.AddSingleton<DailyLimits>();
        services.AddSingleton<MessageOrders>();
        services.AddSingleton<IUserDataSealer, MessageSealer>();
        services.AddSingleton<IUserDataEraser, MessageEraser>();
        services.AddSingleton<IUserRestoreListener, MessageRestore>();
        services.AddSingleton<IStorageArea, MessageArea>();

        services.AddScoped<MessageStore>(provider => provider.GetRequiredService<SmsStore>());
        services.AddScoped<MessagePreferences>();
        services.AddScoped<MessageRights>();
        services.AddScoped<MessageHistory>();
        services.AddScoped<PlannerItems>();
        services.AddScoped<MessageThreads>();
        services.AddScoped<MessageViews>();
        services.AddScoped<Letters>();
        services.AddScoped<Matters>();
        services.AddScoped<Outcomes>();
        services.AddScoped<MessageChannelSet>();
        services.AddScoped<ReminderChannelSet>();
        services.AddScoped<IMessagesService, MessagesService>();
        services.AddScoped<IMessageSettingsService, MessageSettingsService>();
        services.AddScoped<IMessageWorkService, MessageWorkService>();
    }

    private static void AddSms(IServiceCollection services)
    {
        services.AddSingleton<SmsPolicy>();
        services.AddSingleton(_ => SmsInstallation.FromEnvironment());
        services.AddSingleton<SmsLedger>();
        services.AddSingleton<SmsRoutes>();
        services.AddSingleton<SmsNumbers>();
        services.AddSingleton<SimulatedSms>();
        services.AddScoped<SmsProviders>();
        services.AddScoped<SmsStore>();
        services.AddScoped<SmsConsents>();
        services.AddScoped<SmsVerifications>();
        services.AddScoped<SmsComposer>();
        services.AddScoped<SmsDrafts>();
        services.AddScoped<SmsOutbox>();
        services.AddScoped<SmsNotices>();
        services.AddScoped<SmsRewording>();
        services.AddScoped<SmsViews>();
        services.AddScoped<SmsAudit>();
        services.AddScoped<IMessageChannel, SmsChannel>();
        services.AddScoped<IReminderChannel, SmsReminders>();
        services.AddScoped<ISmsService, SmsService>();
        services.AddScoped<ISmsAdminService, SmsAdminService>();
        services.AddScoped<ISmsWebhookService, SmsWebhookService>();
    }

    // The provider of text messages. Another one takes the place of these four.
    private static void AddTwilio(IServiceCollection services)
    {
        services.AddSingleton(_ => TwilioOptions.FromEnvironment());
        services.AddSingleton<ISmsSetup>(provider => provider.GetRequiredService<TwilioOptions>());
        services.AddSingleton<ISmsSignals, TwilioSignals>();
        services
            .AddHttpClient<TwilioSms>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize = 2 * 1024 * 1024;
            })
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(Direct);
    }

    private static void AddEmail(IServiceCollection services)
    {
        services.AddSingleton<EmailParcels>();
        services.AddScoped<Mailboxes>();
        services.AddScoped<EmailAccounts>();
        services.AddScoped<EmailThreads>();
        services.AddScoped<EmailRows>();
        services.AddScoped<EmailMarks>();
        services.AddScoped<EmailFiles>();
        services.AddScoped<EmailApprovals>();
        services.AddScoped<EmailLetters>();
        services.AddScoped<EmailOutbox>();
        services.AddScoped<EmailDrafts>();
        services.AddScoped<EmailHistory>();
        services.AddScoped<EmailViews>();
        services.AddScoped<IMessageChannel, EmailChannel>();
        services.AddScoped<IReminderChannel, EmailReminders>();
        services.AddScoped<IMailboxService, MailboxService>();
        services.AddScoped<IEmailWebhookService, EmailWebhookService>();
    }

    // One provider of mailboxes. A user can have an account at each one that is registered.
    private static void AddGmail(IServiceCollection services)
    {
        services.AddSingleton(provider => new GmailPush(
            provider.GetRequiredService<IVariables>(),
            Environment.GetEnvironmentVariable("ENV_MCP_HOSTNAME")
        ));
        services.AddSingleton(provider => new GmailPushToken(
            new HttpClient(Direct())
            {
                Timeout = TimeSpan.FromSeconds(12),
                MaxResponseContentBufferSize = 64 * 1024,
            },
            provider.GetRequiredService<TimeProvider>()
        ));
        services.AddScoped<IEmailProvider>(provider => provider.GetRequiredService<GmailProvider>());
        services
            .AddHttpClient<GmailProvider>(client =>
            {
                // Each call sets its own deadline. This bound only stops a call that ignores it.
                client.Timeout = TimeSpan.FromSeconds(120);
                // Room for the largest attachment as base64url JSON or a long conversation.
                client.MaxResponseContentBufferSize = 24 * 1024 * 1024;
            })
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(Direct);
    }

    // Straight to the provider: no proxy, no cookies, and a redirect is an answer like any other.
    private static SocketsHttpHandler Direct() =>
        new()
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ActivityHeadersPropagator = null,
        };
}
