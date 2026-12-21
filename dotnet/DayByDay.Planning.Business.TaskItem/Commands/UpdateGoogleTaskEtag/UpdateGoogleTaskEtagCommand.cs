using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateGoogleTaskEtag;

// The same edit as UpdateGoogleTaskCommand. It answers with the new etag instead of the task ID.
public sealed record UpdateGoogleTaskEtagCommand(string Id, GoogleTaskUpdateRequestDto Request)
    : IRequest<string>;
