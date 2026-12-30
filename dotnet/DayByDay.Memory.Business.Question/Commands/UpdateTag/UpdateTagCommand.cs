using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Commands.UpdateTag;

internal sealed record UpdateTagCommand(Guid Id, QuestionTagUpdateRequestDto Request, string Source)
    : IRequest<bool>;
