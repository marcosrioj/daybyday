using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Commands.UpdateQuestions;

internal sealed record UpdateQuestionsCommand(QuestionBatchUpdateItemDto[] Items, string Source)
    : IRequest<QuestionBatchResultDto[]>;
