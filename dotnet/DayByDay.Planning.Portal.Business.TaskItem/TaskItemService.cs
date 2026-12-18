using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
namespace DayByDay.Planning;

public static class Registration
{
    public static IServiceCollection AddTaskItemBusiness(this IServiceCollection services)
    {
        services.AddScoped(sp => sp.GetRequiredService<NpgsqlDataSource>().CreateConnection());
        services.AddDbContext<PlanningDb>((sp, opt) => opt.UseNpgsql(sp.GetRequiredService<NpgsqlConnection>()));
        services.AddMediatR(o => o.RegisterServicesFromAssembly(typeof(Registration).Assembly));
        return services.AddScoped<PlanningTransaction>().AddScoped<TaskItemService>();
    }
}
public sealed class TaskItemService(ISender sender)
{
    private static readonly ActivitySource Source = new("DayByDay.Planning");
    public async Task<Guid> Save(TaskItemDto dto, bool create, CancellationToken ct)
    {
        using var activity = Source.StartActivity("save");
        return await sender.Send(new SaveItemCommand(dto, create), ct);
    }
    public Task<TaskItemDto[]> List(int offset, int limit, CancellationToken ct) => sender.Send(new ListItemsQuery(offset, limit), ct);
    public Task<TaskItemDto[]> History(Guid id, CancellationToken ct) => sender.Send(new HistoryQuery(id), ct);
    public Task<TodayDto> Today(CancellationToken ct) => sender.Send(new TodayQuery(), ct);
}
