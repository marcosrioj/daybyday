using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Abstractions;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Projections;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Business.Message.Service;
using DayByDay.Sms.Business.Message.Simulation;
using DayByDay.Sms.Business.Message.Twilio;
using DayByDay.Sms.Common.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Sms.Business.Message.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSmsBusiness(this IServiceCollection services)
    {
        services.AddSmsPersistence();
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.AddSingleton<SmsPolicy>();
        services.AddSingleton(_ => SmsInstallation.FromEnvironment());
        services.AddSingleton<SmsLedger>();
        services.AddSingleton<SmsRoutes>();
        services.AddSingleton<SmsNumbers>();
        services.AddSingleton<IUserDataSealer, SmsSealer>();
        services.AddSingleton<IUserDataEraser, SmsEraser>();
        services.AddSingleton<IUserRestoreListener, SmsRestore>();

        // The provider. Another one takes the place of these four.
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
            .ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false,
                    UseProxy = false,
                    ActivityHeadersPropagator = null,
                }
            );
        services.AddSingleton<SimulatedSms>();
        services.AddScoped<SmsProviders>();

        // Each request and each run reads and writes the rows of the user it acts for.
        services.AddScoped<SmsStore>();
        services.AddScoped<SmsConsents>();
        services.AddScoped<SmsItems>();
        services.AddScoped<SmsThreads>();
        services.AddScoped<SmsComposer>();
        services.AddScoped<SmsDrafts>();
        services.AddScoped<SmsOutbox>();
        services.AddScoped<SmsNotices>();
        services.AddScoped<SmsRewording>();
        services.AddScoped<SmsReceipts>();
        services.AddScoped<SmsMatters>();
        services.AddScoped<SmsVerifications>();
        services.AddScoped<SmsViews>();
        services.AddScoped<SmsHistory>();
        services.AddScoped<SmsAudit>();
        services.AddScoped<ISmsService, SmsService>();
        services.AddScoped<ISmsAdminService, SmsAdminService>();
        services.AddScoped<ISmsWorkService, SmsWorkService>();
        services.AddScoped<ISmsWebhookService, SmsWebhookService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<SmsService>());
    }
}
