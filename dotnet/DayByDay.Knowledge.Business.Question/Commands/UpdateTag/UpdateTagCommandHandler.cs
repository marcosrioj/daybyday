using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Commands.UpdateTag;

internal sealed class UpdateTagCommandHandler(KnowledgeDbContext db, TagWrites tags)
    : IRequestHandler<UpdateTagCommand, bool>
{
    public async Task<bool> Handle(UpdateTagCommand command, CancellationToken ct)
    {
        var name = QuestionRules.Tag(command.Request.Tag, "invalid_tags");
        var source = QuestionRules.Source(command.Source);
        await using var transaction = await QuestionWrites.Begin(db, ct);
        var (tag, questions) = await tags.Load(command.Id, command.Request.Revision, ct);
        if (tag == name)
        {
            return true;
        }
        if (await db.Tags.AnyAsync(row => row.Name == name, ct))
        {
            throw new ApiErrorException("tag_exists", 409);
        }
        await tags.ChangeQuestions(command.Id, questions, source, ct);
        await db
            .Tags.Where(row => row.Id == command.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, name), ct);
        await transaction.CommitAsync(ct);
        await tags.Log("tag_update", command.Id, questions, new("Tag", tag, name));
        return true;
    }
}
