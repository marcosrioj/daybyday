using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.CreateQuestions;

// Creates each question on its own under one operation, so one undo reverses the whole batch.
internal sealed class CreateQuestionsCommandHandler(ISender sender, QuestionOperation operation)
    : IRequestHandler<CreateQuestionsCommand, QuestionBatchResultDto[]>
{
    public Task<QuestionBatchResultDto[]> Handle(CreateQuestionsCommand command, CancellationToken ct)
    {
        operation.Begin();
        return Batch.Each(
            command.Items,
            async (index, item) =>
            {
                var entry = item?.Entry ?? throw QuestionRules.Incomplete();
                var id = await sender.Send(new CreateQuestionCommand(entry, command.Source), ct);
                return operation.Existing
                    ? new QuestionBatchResultDto(index, id, true, Existing: true)
                    : new QuestionBatchResultDto(index, id, true, 1);
            },
            (index, _, error) =>
                new(index, null, false, Error: new(error.Code, error.Message, error.Details)),
            ApiErrorCatalog.VersionConflict
        );
    }
}
