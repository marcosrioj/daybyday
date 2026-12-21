using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CompleteTaskDay;

internal sealed record CompleteTaskDayCommand(string Id, GoogleTaskDayRequestDto Request) : IRequest<string>;
