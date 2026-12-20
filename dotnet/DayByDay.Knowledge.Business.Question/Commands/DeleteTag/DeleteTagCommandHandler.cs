using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.DeleteTag;

internal sealed class DeleteTagCommandHandler(KnowledgeDbContext db, TimeProvider clock, IChangeLog log)
    : IRequestHandler<DeleteTagCommand, bool>
{
    public Task<bool> Handle(DeleteTagCommand command, CancellationToken ct) =>
        new TagWrites(db, clock, log).Change(command.Id, command.Revision, command.Source, null, ct);
}
