using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Simulation;
using DayByDay.Messages.Business.Conversation.Twilio;

namespace DayByDay.Messages.Business.Conversation.Sms.Provider;

// The provider of the present mode. In simulation the real one is not reachable from here, and neither is it when text
// messages are off.
internal sealed class SmsProviders(SmsPolicy policy, TwilioSms twilio, SimulatedSms simulated)
{
    public ISmsProvider? Current =>
        policy.Live ? twilio
        : policy.Simulated ? simulated
        : null;

    // The provider that a row names, or null when the present mode does not use it.
    public ISmsProvider? Named(string provider) => Current?.Name == provider ? Current : null;

    public IPhoneVerifier Verifier =>
        policy.Live ? twilio
        : policy.Simulated ? simulated
        : throw new ApiErrorException("sms_disabled", 409);
}
