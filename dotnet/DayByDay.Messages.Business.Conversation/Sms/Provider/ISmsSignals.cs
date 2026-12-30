using DayByDay.Messages.Business.Conversation.Sms.Abstractions;

namespace DayByDay.Messages.Business.Conversation.Sms.Provider;

// Reads what the provider reports. Both check the signature over the public address and every field first, and throw
// access_denied without saying what was wrong.
internal interface ISmsSignals
{
    InboundSms ReadInbound(SmsCallback callback);

    (string Account, SmsReport Report) ReadStatus(SmsCallback callback);
}
