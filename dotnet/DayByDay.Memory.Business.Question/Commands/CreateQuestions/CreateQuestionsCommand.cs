using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Commands.CreateQuestions;

internal sealed record CreateQuestionsCommand(QuestionBatchCreateItemDto[] Items, string Source)
    : IRequest<QuestionBatchResultDto[]>;
