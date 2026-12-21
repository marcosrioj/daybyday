using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Api.Host.Configuration;

// Lets planning attachments check that a question exists without planning knowing about the knowledge module.
internal sealed class QuestionAttachmentOwners(IQuestionService questions) : IAttachmentOwners
{
    public async Task<bool> Exists(string kind, Guid id, CancellationToken ct)
    {
        if (kind != "question")
        {
            return false;
        }
        try
        {
            await questions.Get(id, ct);
            return true;
        }
        catch (ApiErrorException error) when (error.Status == 404)
        {
            return false;
        }
    }
}
