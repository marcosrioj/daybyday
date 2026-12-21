using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTask;

internal sealed record CreateTaskCommand(GoogleTaskCreateRequestDto Request) : IRequest<string>;
