using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.CreateQuestions;

internal sealed record CreateQuestionsCommand(QuestionBatchCreateItemDto[] Items, string Source)
    : IRequest<QuestionBatchResultDto[]>;
