using DayByDay.Memory.Business.Question.Projections;
using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Queries.GetTag;

internal sealed class GetTagQueryHandler(MemoryDbContext db)
    : IRequestHandler<GetTagQuery, QuestionTagDetailDto>
{
    public Task<QuestionTagDetailDto> Handle(GetTagQuery query, CancellationToken ct) =>
        TagProjection.Read(db, query.Id, ct);
}
