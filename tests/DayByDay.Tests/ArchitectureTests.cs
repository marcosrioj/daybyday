using System.Reflection;
using System.Xml.Linq;
using DayByDay.Automation;
using DayByDay.Operations;
using DayByDay.Planning;
using DayByDay.Planning.Common.Persistence;
using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;
using Xunit;

namespace DayByDay.Tests;

public sealed class ArchitectureTests
{
    private static readonly Assembly[] Features = [typeof(TaskItemService).Assembly, typeof(BackupService).Assembly, typeof(RoutineService).Assembly];
    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "DayByDay.slnx")))
            folder = folder.Parent!;
        return folder.FullName;
    }
    [Fact]
    public void CommandsHaveSimpleResults()
    {
        var commands = Features.SelectMany(a => a.GetTypes()).Where(t => t.Name.EndsWith("Command", StringComparison.Ordinal)).ToArray();
        Assert.True(commands.Length >= 6);
        foreach (var command in commands)
        {
            var request = Assert.Single(command.GetInterfaces(), t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IRequest<>));
            Assert.Contains(request.GenericTypeArguments.Single(), new[] { typeof(Guid), typeof(bool), typeof(string) });
        }
    }
    [Fact]
    public void FeatureBoundariesAndNoLinkedCode()
    {
        Assert.Equal(3, Features.Distinct().Count());
        var folder = Path.Combine(Root(), "dotnet");
        var projects = Directory.GetFiles(folder, "*.csproj", SearchOption.AllDirectories);
        foreach (var file in projects)
        {
            var project = XDocument.Load(file);
            Assert.Empty(project.Descendants("Compile"));
            Assert.DoesNotContain(project.Descendants("PackageReference"), x => x.Attribute("Version") != null);
            if (Path.GetFileName(file).Contains("Planning."))
                Assert.DoesNotContain(project.Descendants("ProjectReference"), x => x.Attribute("Include")!.Value.Contains("Automation"));
        }
        Assert.DoesNotContain(typeof(Item).Assembly.GetReferencedAssemblies(), x => x.Name!.Contains("Business"));
    }
    [Fact]
    public void FlatDtosAndReadProjection()
    {
        foreach (var type in typeof(TaskItemDto).Assembly.GetTypes().Where(t => t.Name.EndsWith("Dto", StringComparison.Ordinal)))
        {
            Assert.Equal(typeof(object), type.BaseType);
            Assert.True(File.Exists(Path.Combine(Root(), "dotnet", "DayByDay.Models.Planning", "Dtos", "TaskItem", type.Name + ".cs")));
        }
        var path = Path.Combine(Root(), "dotnet", "DayByDay.Planning.Portal.Business.TaskItem", "Queries");
        foreach (var file in Directory.GetFiles(path, "*.cs", SearchOption.AllDirectories))
        {
            var src = File.ReadAllText(file);
            if (!src.Contains("PlanningDb"))
                continue;
            Assert.Contains(".AsNoTracking()", src);
            Assert.Contains(".Select(", src);
            Assert.True(src.IndexOf(".OrderBy", StringComparison.Ordinal) < src.IndexOf(".Take(", StringComparison.Ordinal));
            Assert.DoesNotContain(".Include(", src);
        }
    }

    [Fact]
    public void RequestsLiveInActionFolders()
    {
        foreach (var assembly in Features)
        {
            var location = Path.Combine(Root(), "dotnet", assembly.GetName().Name!);
            var requests = assembly.GetTypes().Where(t => t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)));
            foreach (var request in requests)
            {
                var command = request.Name.EndsWith("Command", StringComparison.Ordinal);
                var name = request.Name[..^(command ? 7 : 5)];
                var folder = Path.Combine(location, command ? "Commands" : "Queries", name);
                Assert.True(File.Exists(Path.Combine(folder, request.Name + ".cs")));
                Assert.True(File.Exists(Path.Combine(folder, request.Name + "Handler.cs")));
            }
        }
    }
}
