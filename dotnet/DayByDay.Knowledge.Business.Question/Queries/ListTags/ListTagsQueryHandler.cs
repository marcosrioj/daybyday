using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Queries.ListTags;

internal sealed class ListTagsQueryHandler(KnowledgeDbContext db)
    : IRequestHandler<ListTagsQuery, QuestionTagPageDto>
{
    public async Task<QuestionTagPageDto> Handle(ListTagsQuery query, CancellationToken ct)
    {
        var page = await Build(query).ToArrayAsync(ct);
        return page.Length > query.Limit ? new(page[..^1], true) : new(page, false);
    }

    internal IQueryable<QuestionTagDto> Build(ListTagsQuery query)
    {
        var search = QuestionRules.Search(query.Search, 48, query.Offset, query.Limit);
        var tags = db.QuestionTags.AsNoTracking().Select(link => new { link.TagId, link.Tag.Name });
        if (search != null)
        {
            var term = search.Normalize().ToLowerInvariant();
            tags = tags.Where(tag => tag.Name.Contains(term));
        }

        return tags.GroupBy(tag => new { tag.TagId, tag.Name })
            .OrderBy(group => group.Key.Name)
            .Skip(query.Offset)
            .Take(query.Limit + 1)
            .Select(group => new QuestionTagDto(group.Key.TagId, group.Key.Name, group.Count()));
    }
}
