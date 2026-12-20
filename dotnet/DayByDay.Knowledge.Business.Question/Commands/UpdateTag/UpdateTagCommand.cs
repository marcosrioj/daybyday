using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UpdateTag;

internal sealed record UpdateTagCommand(Guid Id, QuestionTagUpdateRequestDto Request, string Source)
    : IRequest<bool>;
