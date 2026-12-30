using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Commands.PatchQuestion;

internal sealed record PatchQuestionCommand(Guid Id, QuestionPatchDto Patch, string Source) : IRequest<bool>;
