using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Queries.GetQuestionVersions;

internal sealed class GetQuestionVersionsQueryHandler(KnowledgeDbContext db)
    : IRequestHandler<GetQuestionVersionsQuery, QuestionVersionPageDto>
{
    public async Task<QuestionVersionPageDto> Handle(GetQuestionVersionsQuery query, CancellationToken ct)
    {
        if (query.Offset < 0)
        {
            throw ApiErrorException.Rejected("invalid_page", "offset", "Use 0 or more.");
        }
        if (query.Limit is < 1 or > 100)
        {
            throw ApiErrorException.Rejected("invalid_page", "limit", "Use 1 to 100.");
        }
        var rows = db.QuestionVersions.AsNoTracking();
        if (query.QuestionId is { } id)
        {
            rows = rows.Where(row => row.QuestionId == id);
        }
        var page = await rows.OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.RecordVersion)
            .Skip(query.Offset)
            .Take(query.Limit + 1)
            .ToArrayAsync(ct);
        return new(
            page.Take(query.Limit)
                .Select(row => new QuestionVersionDto(
                    row.Id,
                    row.QuestionId,
                    row.RecordVersion,
                    row.Operation,
                    row.OperationId,
                    row.Source,
                    row.CreatedUtc,
                    row.UndoneUtc != null,
                    QuestionSnapshot.Changed(
                        QuestionSnapshot.Read(row.BeforeJson),
                        QuestionSnapshot.Read(row.AfterJson)
                    ),
                    row.Agent
                ))
                .ToArray(),
            page.Length > query.Limit
        );
    }
}
