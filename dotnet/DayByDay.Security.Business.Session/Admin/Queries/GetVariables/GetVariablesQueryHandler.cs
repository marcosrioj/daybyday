using DayByDay.Models.Security.Dtos.Admin;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Queries.GetVariables;

internal sealed class GetVariablesQueryHandler(DatabaseVariables variables)
    : IRequestHandler<GetVariablesQuery, VariablePageDto>
{
    public Task<VariablePageDto> Handle(GetVariablesQuery query, CancellationToken ct)
    {
        variables.Invalidate();
        var saved = variables.Saved();
        return Task.FromResult(
            new VariablePageDto([
                .. Variables.All.Select(item => new VariableDto(
                    item.Name,
                    item.Group,
                    item.Kind.ToString().ToLowerInvariant(),
                    variables.Get(item.Name),
                    item.Default,
                    variables.Source(item.Name),
                    item.Summary,
                    item.Min,
                    item.Max,
                    item.Choices ?? [],
                    saved.TryGetValue(item.Name, out var updated) ? updated : null
                )),
            ])
        );
    }
}
