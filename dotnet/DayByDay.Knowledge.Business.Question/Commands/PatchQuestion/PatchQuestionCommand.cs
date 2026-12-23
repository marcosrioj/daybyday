using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.PatchQuestion;

internal sealed record PatchQuestionCommand(Guid Id, QuestionPatchDto Patch, string Source) : IRequest<bool>;
