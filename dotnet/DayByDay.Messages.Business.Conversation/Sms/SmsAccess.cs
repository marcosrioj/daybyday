using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Sms;

// The verified phone of the user and the number that it writes to.
internal sealed record SmsAccess(PhoneEntry Phone, SmsStore.Route Route, TimeZoneInfo Zone) : Access(Zone);
