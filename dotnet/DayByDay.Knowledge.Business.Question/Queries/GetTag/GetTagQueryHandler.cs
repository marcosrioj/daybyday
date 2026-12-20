using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Queries.GetTag;

internal sealed class GetTagQueryHandler(KnowledgeDbContext db)
    : IRequestHandler<GetTagQuery, QuestionTagDetailDto>
{
    public Task<QuestionTagDetailDto> Handle(GetTagQuery query, CancellationToken ct) =>
        TagProjection.Read(db, query.Id, ct);
}
