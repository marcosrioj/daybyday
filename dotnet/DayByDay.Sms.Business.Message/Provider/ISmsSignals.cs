using DayByDay.Sms.Business.Message.Abstractions;

namespace DayByDay.Sms.Business.Message.Provider;

// Reads what the provider reports. Both check the signature over the public address and every field first, and throw
// access_denied without saying what was wrong.
internal interface ISmsSignals
{
    InboundSms ReadInbound(SmsCallback callback);

    (string Account, SmsReport Report) ReadStatus(SmsCallback callback);
}
