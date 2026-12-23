using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;
using DayByDay.Knowledge.Business.Question.Queries.GetQuestion;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.PatchQuestion;

// A partial edit reads the question, applies the fields that were sent and saves through the same rules as an update. The
// version the caller sends guards against a change made in between.
internal sealed class PatchQuestionCommandHandler(ISender sender)
    : IRequestHandler<PatchQuestionCommand, bool>
{
    public async Task<bool> Handle(PatchQuestionCommand command, CancellationToken ct)
    {
        var patch = command.Patch;
        var current = await sender.Send(new GetQuestionQuery(command.Id), ct);
        if (patch.Version is not { } version)
        {
            throw ApiErrorException.Rejected(
                "invalid_question",
                "version",
                "Send the version of the question you read."
            );
        }
        var answer = patch.Has(nameof(QuestionPatchDto.Answer)) ? patch.Answer : current.Answer;
        if (!string.IsNullOrEmpty(patch.AnswerAppend))
        {
            answer = string.IsNullOrEmpty(answer) ? patch.AnswerAppend : answer + "\n" + patch.AnswerAppend;
        }
        var request = new QuestionUpdateRequestDto(
            patch.Has(nameof(QuestionPatchDto.Question)) ? patch.Question ?? "" : current.Question,
            answer,
            patch.Has(nameof(QuestionPatchDto.Tags)) ? patch.Tags ?? [] : current.Tags,
            version
        );
        return await sender.Send(new UpdateQuestionCommand(command.Id, request, command.Source), ct);
    }
}
