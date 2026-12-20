using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UpdateTag;

internal sealed class UpdateTagCommandHandler(KnowledgeDbContext db, TimeProvider clock, IChangeLog log)
    : IRequestHandler<UpdateTagCommand, bool>
{
    public Task<bool> Handle(UpdateTagCommand command, CancellationToken ct) =>
        new TagWrites(db, clock, log).Change(
            command.Id,
            command.Request.Revision,
            command.Source,
            QuestionRules.Tag(command.Request.Tag, "invalid_tags"),
            ct
        );
}
