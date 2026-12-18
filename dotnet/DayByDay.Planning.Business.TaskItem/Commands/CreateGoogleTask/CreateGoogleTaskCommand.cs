using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateGoogleTask;

public sealed record CreateGoogleTaskCommand(GoogleTaskCreateRequestDto Request) : IRequest<string>;
