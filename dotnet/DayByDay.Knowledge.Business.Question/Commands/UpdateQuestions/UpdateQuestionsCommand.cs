using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UpdateQuestions;

internal sealed record UpdateQuestionsCommand(QuestionBatchUpdateItemDto[] Items, string Source)
    : IRequest<QuestionBatchResultDto[]>;
