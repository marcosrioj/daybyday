using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UpdateQuestions;

// Edits each question on its own under one operation, so one undo reverses the whole batch.
internal sealed class UpdateQuestionsCommandHandler(ISender sender, QuestionOperation operation)
    : IRequestHandler<UpdateQuestionsCommand, QuestionBatchResultDto[]>
{
    public Task<QuestionBatchResultDto[]> Handle(UpdateQuestionsCommand command, CancellationToken ct)
    {
        operation.Begin();
        return Batch.Each(
            command.Items,
            async (index, item) =>
            {
                if (item?.Entry is not { } entry)
                {
                    throw QuestionRules.Incomplete();
                }
                await sender.Send(new UpdateQuestionCommand(item.Id, entry, command.Source), ct);
                return new QuestionBatchResultDto(index, item.Id, true, entry.Version + 1);
            },
            (index, item, error) =>
                new(index, item?.Id, false, Error: new(error.Code, error.Message, error.Details)),
            ApiErrorCatalog.VersionConflict
        );
    }
}
