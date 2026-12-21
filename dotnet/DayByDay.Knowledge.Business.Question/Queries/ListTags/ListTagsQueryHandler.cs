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
        // Count the distinct matching tags so an offset past the end still reports the real total.
        var total = await Filter(query).Select(tag => tag.TagId).Distinct().CountAsync(ct);
        var items = total > query.Offset ? await Build(query).ToArrayAsync(ct) : [];
        return new(items, query.Offset + items.Length < total, total);
    }

    internal IQueryable<QuestionTagDto> Build(ListTagsQuery query)
    {
        var groups = Filter(query).GroupBy(tag => new { tag.TagId, tag.Name });
        var ordered =
            QuestionRules.TagSort(query.Sort) == QuestionRules.SortCount
                ? groups.OrderByDescending(group => group.Count()).ThenBy(group => group.Key.Name)
                : groups.OrderBy(group => group.Key.Name).ThenBy(group => group.Key.TagId);
        return ordered
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(group => new QuestionTagDto(group.Key.TagId, group.Key.Name, group.Count()));
    }

    internal IQueryable<TagKey> Filter(ListTagsQuery query)
    {
        var search = QuestionRules.Search(query.Search, 48, query.Offset, query.Limit);
        QuestionRules.TagSort(query.Sort);
        var tags = db
            .QuestionTags.AsNoTracking()
            .Select(link => new TagKey { TagId = link.TagId, Name = link.Tag.Name });
        if (search != null)
        {
            var term = search.Normalize().ToLowerInvariant();
            tags = tags.Where(tag => tag.Name.Contains(term));
        }
        return tags;
    }

    internal sealed class TagKey
    {
        public Guid TagId { get; init; }
        public string Name { get; init; } = "";
    }
}
