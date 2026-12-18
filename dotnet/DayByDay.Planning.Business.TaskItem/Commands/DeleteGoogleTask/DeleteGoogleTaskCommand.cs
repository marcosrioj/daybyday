using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteGoogleTask;

public sealed record DeleteGoogleTaskCommand(string Id, string ListId, string Etag) : IRequest<bool>;
