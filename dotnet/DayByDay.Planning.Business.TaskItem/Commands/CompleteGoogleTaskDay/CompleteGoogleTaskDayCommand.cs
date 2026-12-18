using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CompleteGoogleTaskDay;

public sealed record CompleteGoogleTaskDayCommand(string Id, GoogleTaskDayRequestDto Request)
    : IRequest<string>;
