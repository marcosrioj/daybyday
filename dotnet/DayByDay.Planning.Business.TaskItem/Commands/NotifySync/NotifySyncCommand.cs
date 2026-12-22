using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.NotifySync;

// A provider's calendar watch notification. Returns false when the channel or its token is not recognised.
internal sealed record NotifySyncCommand(Guid ChannelId, string Token, string State) : IRequest<bool>;
