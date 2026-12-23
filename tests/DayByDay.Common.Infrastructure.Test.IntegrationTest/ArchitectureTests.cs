using System.Reflection;
using System.Xml.Linq;
using DayByDay.Api.Host.Extensions;
using DayByDay.Api.Host.Middleware;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest;

public sealed class ArchitectureTests
{
    internal static readonly string Root = FindRoot();
    private static readonly string Source = Path.Combine(Root, "dotnet");
    private static readonly string[] Projects = Directory.GetFiles(
        Source,
        "*.csproj",
        SearchOption.AllDirectories
    );
    internal static readonly Assembly[] Features = Assemblies(".Business.");
    private static readonly Assembly[] Models = Assemblies(".Models.");
    private static readonly Type[] Simple = [typeof(Guid), typeof(bool), typeof(string)];

    // A command says what it did: an ID, an etag, a flag, or a small result or report. It never answers the record itself,
    // which a query reads.
    private static bool IsWriteResult(Type? type) =>
        type is { IsArray: true }
            ? IsWriteResult(type.GetElementType())
            : type != null
                && (
                    Simple.Contains(type)
                    || System.Text.RegularExpressions.Regex.IsMatch(type.Name, "(Result|Report)(Dto)?$")
                );

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "DayByDay.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("DayByDay.slnx");
    }

    private static Assembly[] Assemblies(string segment) =>
        Projects
            .Where(file => Path.GetFileName(file).Contains(segment, StringComparison.Ordinal))
            .Select(file => Assembly.Load(Path.GetFileNameWithoutExtension(file)))
            .ToArray();

    internal static string FileFor(Type type)
    {
        var project = type.Assembly.GetName().Name!;
        var relative = type.Namespace![(project.Length + 1)..].Replace('.', Path.DirectorySeparatorChar);
        var path = Path.Combine(Source, project, relative, type.Name + ".cs");
        Assert.True(File.Exists(path), path);
        return path;
    }

    [Fact]
    public void SolutionFoldersMatchModuleOwnership()
    {
        var solution = XDocument.Load(Path.Combine(Root, "DayByDay.slnx"));
        var entries = solution
            .Descendants("Project")
            .ToDictionary(
                node => node.Attribute("Path")!.Value,
                node => node.Parent!.Attribute("Name")?.Value
            );
        var testProjects = Directory.GetFiles(
            Path.Combine(Root, "tests"),
            "*.csproj",
            SearchOption.AllDirectories
        );
        var files = Projects.Concat(testProjects).ToArray();
        Assert.Equal(files.Length, entries.Count);
        foreach (var file in files)
        {
            var path = Path.GetRelativePath(Root, file).Replace('\\', '/');
            var name = Path.GetFileNameWithoutExtension(file);
            var directory = Path.GetDirectoryName(file)!;
            Assert.Equal(name, Path.GetFileName(directory));
            var folder = entries[path]!.Trim('/').Replace('/', '.');
            var prefix = "DayByDay." + folder;
            Assert.True(
                name == prefix
                    || (
                        name.StartsWith(prefix + ".", StringComparison.Ordinal)
                        && !name[(prefix.Length + 1)..].Contains('.')
                    ),
                $"{path} does not match {folder}"
            );
            var project = XDocument.Load(file);
            foreach (
                var identity in project
                    .Descendants()
                    .Where(node => node.Name.LocalName is "AssemblyName" or "RootNamespace")
            )
            {
                Assert.Equal(name, identity.Value);
            }

            foreach (var source in SourceFiles(directory))
            {
                var relative = Path.GetRelativePath(directory, Path.GetDirectoryName(source)!);
                var expected =
                    relative == "." ? name : name + "." + relative.Replace(Path.DirectorySeparatorChar, '.');
                var declarations = System.Text.RegularExpressions.Regex.Matches(
                    File.ReadAllText(source),
                    @"(?m)^\s*namespace\s+([\w.]+)\b"
                );
                Assert.True(
                    declarations.Count == 1 && declarations[0].Groups[1].Value == expected,
                    $"{source} must declare namespace {expected}"
                );
            }
        }
        foreach (var entry in solution.Descendants("File"))
        {
            Assert.True(File.Exists(Path.Combine(Root, entry.Attribute("Path")!.Value)), entry.ToString());
        }
    }

    private static IEnumerable<string> SourceFiles(string directory) =>
        Directory
            .EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(file =>
                !Path.GetRelativePath(directory, file)
                    .Split(Path.DirectorySeparatorChar)
                    .Any(part => part is "obj" or "bin")
            );

    [Fact]
    public void AllDatabaseOperationsUseEntityFramework()
    {
        const string directDatabaseCall =
            @"\b(NpgsqlCommand|DbCommand|CreateCommand"
            + @"|Execute(Scalar|NonQuery|Reader)(Async)?"
            + @"|(?:FromSql|SqlQuery|ExecuteSql)(?:Raw|Interpolated)?(?:Async)?"
            + @"|GenerateScript|Sql)\s*[<(]";

        Assert.Empty(Directory.EnumerateFiles(Source, "*.sql", SearchOption.AllDirectories));
        foreach (var file in SourceFiles(Source))
        {
            Assert.DoesNotMatch(directDatabaseCall, File.ReadAllText(file));
        }

        foreach (var module in new[] { "Security", "Knowledge" })
        {
            var folder = Path.Combine(Source, $"DayByDay.{module}.Common.Persistence", "Migrations");
            Assert.True(File.Exists(Path.Combine(folder, $"{module}DbContextModelSnapshot.cs")));
            Assert.NotEmpty(Directory.EnumerateFiles(folder, "*.Designer.cs"));
        }
    }

    [Fact]
    public void FeatureBoundariesAndNoLinkedCode()
    {
        var solution = XDocument.Load(Path.Combine(Root, "DayByDay.slnx"));
        var testProject = XDocument.Load(
            Path.Combine(
                Root,
                "tests",
                "DayByDay.Common.Infrastructure.Test.IntegrationTest",
                "DayByDay.Common.Infrastructure.Test.IntegrationTest.csproj"
            )
        );
        var references = testProject
            .Descendants("ProjectReference")
            .Select(x => Path.GetFileNameWithoutExtension(x.Attribute("Include")!.Value))
            .ToArray();
        Assert.NotEmpty(Features);
        foreach (var feature in Features)
        {
            var name = feature.GetName().Name!;
            Assert.Contains(name, references);
            Assert.Matches(@"^DayByDay\.\w+\.Business\.\w+$", name);
            Assert.NotNull(feature.GetType(name + ".Extensions.ServiceCollectionExtensions"));
            Assert.DoesNotContain(feature.GetTypes(), type =>
                type.Name.EndsWith("Dto", StringComparison.Ordinal)
            );
        }
        foreach (var file in Projects)
        {
            var name = Path.GetFileName(file);
            Assert.Contains(solution.Descendants("Project"), node =>
                node.Attribute("Path")!.Value == Path.GetRelativePath(Root, file).Replace('\\', '/')
            );
            var project = XDocument.Load(file);
            Assert.Empty(project.Descendants("Compile"));
            Assert.DoesNotContain(project.Descendants("PackageReference"), x =>
                x.Attribute("Version") != null
            );
            foreach (var reference in project.Descendants("ProjectReference"))
            {
                var target = reference.Attribute("Include")!.Value;
                if (
                    name.Contains(".Models.")
                    || name.Contains(".Common.Domain.")
                    || name.Contains(".Common.Persistence.")
                )
                {
                    Assert.DoesNotContain(".Business.", target);
                }

                Assert.DoesNotContain("DayByDay.Api.Host", target);
            }
        }
    }

    [Fact]
    public void RequestsAndHandlersShareOneActionAndOneRegistration()
    {
        var services = new ServiceCollection().AddFeatures();
        var registeredFiles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var feature in Features)
        {
            var requests = feature.GetTypes().Where(t => t.IsAssignableTo(typeof(IBaseRequest))).ToArray();
            Assert.NotEmpty(requests);
            foreach (var type in requests)
            {
                var command = type.Name.EndsWith("Command", StringComparison.Ordinal);
                var suffix = command ? "Command" : "Query";
                Assert.EndsWith(suffix, type.Name);
                var folder = type.Namespace!.Split('.');
                Assert.Equal(command ? "Commands" : "Queries", folder[^2]);
                Assert.EndsWith(folder[^1] + suffix, type.Name);
                var request = type.GetInterfaces()
                    .SingleOrDefault(i =>
                        i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)
                    );
                Type handlerContract;
                if (request == null)
                {
                    Assert.True(command && type.IsAssignableTo(typeof(IRequest)));
                    handlerContract = typeof(IRequestHandler<>).MakeGenericType(type);
                }
                else
                {
                    var response = request.GenericTypeArguments.Single();
                    if (command)
                    {
                        Assert.True(IsWriteResult(response), $"{type.Name} answers {response.Name}");
                    }

                    handlerContract = typeof(IRequestHandler<,>).MakeGenericType(type, response);
                }
                var handler = Assert
                    .Single(services, d => d.ServiceType == handlerContract)
                    .ImplementationType!;
                Assert.Equal(type.FullName + "Handler", handler.FullName);
                Assert.Equal(feature, handler.Assembly);
                var requestFile = FileFor(type);
                var handlerFile = FileFor(handler);
                Assert.Equal(Path.GetDirectoryName(requestFile), Path.GetDirectoryName(handlerFile));
                registeredFiles.Add(requestFile);
                registeredFiles.Add(handlerFile);
            }
        }

        var cqrsFiles = SourceFiles(Source)
            .Where(file =>
                Path.GetRelativePath(Source, file)
                    .Split(Path.DirectorySeparatorChar)
                    .Any(part => part is "Commands" or "Queries")
            );
        Assert.Empty(cqrsFiles.Except(registeredFiles).Select(Path.GetFileName));
    }

    [Fact]
    public void ControllersUseFeatureInterfacesAndDeclareWriteResults()
    {
        Assert.DoesNotContain(typeof(LocalAccessMiddleware).Assembly.GetTypes(), t =>
            t.IsAssignableTo(typeof(ControllerBase))
        );
        var controllers = Features
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsAssignableTo(typeof(ControllerBase)));
        Assert.NotEmpty(controllers);
        foreach (var controller in controllers)
        {
            var service = Assert
                .Single(Assert.Single(controller.GetConstructors()).GetParameters())
                .ParameterType;
            Assert.True(service.IsInterface && service.Assembly == controller.Assembly);
            Assert.EndsWith(".Abstractions", service.Namespace!);
            var source = File.ReadAllText(FileFor(controller));
            Assert.DoesNotContain("Npgsql", source);
            Assert.DoesNotContain("FeatureTelemetry", source);
            Assert.DoesNotContain(".Send(", source);
            foreach (
                var method in controller.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            {
                var route = method.GetCustomAttribute<HttpMethodAttribute>();
                if (route is not (HttpPostAttribute or HttpPutAttribute or HttpPatchAttribute))
                {
                    continue;
                }

                var response = Assert.Single(
                    method.GetCustomAttributes<ProducesResponseTypeAttribute>(),
                    attribute => attribute.StatusCode is >= 200 and < 300
                );
                Assert.True(
                    IsWriteResult(response.Type),
                    $"{controller.Name}.{method.Name} answers {response.Type}"
                );
                if (response.StatusCode is 201 or 202)
                {
                    Assert.Equal(typeof(Guid), response.Type);
                }

                if (route is HttpPutAttribute or HttpPatchAttribute)
                {
                    Assert.Equal(200, response.StatusCode);
                }
            }
        }
    }

    [Fact]
    public void DtosAreFlatAndBelongToTheirFeature()
    {
        Assert.NotEmpty(Models);
        foreach (var assembly in Models)
        {
            var dtos = assembly
                .GetTypes()
                .Where(t => t.Name.EndsWith("Dto", StringComparison.Ordinal))
                .ToArray();
            Assert.NotEmpty(dtos);
            foreach (var dto in dtos)
            {
                Assert.Equal(typeof(object), dto.BaseType);
                Assert.Matches(@"\.Dtos\.\w+$", dto.Namespace!);
                FileFor(dto);
                foreach (var property in dto.GetProperties())
                {
                    var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                    if (type == typeof(DateTimeOffset) || type == typeof(DateTime))
                    {
                        Assert.EndsWith("Utc", property.Name);
                    }
                }
            }
        }
    }

    [Fact]
    public void QueriesDoNotWriteAndActivityReadsUseBoundedProjections()
    {
        var handlers = Features
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Name.EndsWith("QueryHandler", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(handlers);
        foreach (var handler in handlers)
        {
            var source = File.ReadAllText(FileFor(handler));
            Assert.DoesNotMatch(
                @"(?i)\b(insert into|delete from|update \w+\.|SaveChanges(?:Async)?|ExecuteNonQueryAsync)\b",
                source
            );
            if (!source.Contains("SecurityDbContext"))
            {
                continue;
            }

            Assert.Contains(".AsNoTracking()", source);
            Assert.Contains(".Select(", source);
            Assert.Contains(".Take(", source);
            Assert.Contains(".OrderBy", source);
            Assert.True(
                source.IndexOf(".OrderBy", StringComparison.Ordinal)
                    < source.IndexOf(".Take(", StringComparison.Ordinal)
            );
            Assert.DoesNotContain(".Include(", source);
        }
    }

    [Fact]
    public void OnlyServiceLayerStartsFeatureSpansAndNoBackgroundServicesAreRegistered()
    {
        Assert.DoesNotContain(new ServiceCollection().AddFeatures(), registration =>
            registration.ServiceType == typeof(IHostedService)
        );
        foreach (var type in Features.SelectMany(a => a.GetTypes()).Where(t => t.IsClass && !t.IsNested))
        {
            if (type.Namespace?.EndsWith(".Service", StringComparison.Ordinal) != true)
            {
                continue;
            }

            var service = File.ReadAllText(FileFor(type));
            Assert.Contains("FeatureTelemetry.Start(", service);
            Assert.Contains(".Send(", service);
            Assert.DoesNotContain("Npgsql", service);
            Assert.DoesNotContain("DbContext", service);
        }
    }

    [Fact]
    public void PersistenceModelsHaveNoBehaviorAndBackendUsesUtc()
    {
        var entities = Assemblies(".Common.Persistence")
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Namespace?.EndsWith(".Entities", StringComparison.Ordinal) == true);
        Assert.NotEmpty(entities);
        foreach (var entity in entities)
        {
            var methods = entity.GetMethods(
                BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly
            );
            Assert.DoesNotContain(methods, m => !m.IsSpecialName);
            Assert.All(entity.GetProperties(), p => Assert.True(p.CanWrite, p.Name));
        }
        foreach (var file in Directory.EnumerateFiles(Source, "*.cs", SearchOption.AllDirectories))
        {
            var parts = Path.GetRelativePath(Source, file).Split(Path.DirectorySeparatorChar);
            if (parts.Any(p => p is "obj" or "bin"))
            {
                continue;
            }

            var source = File.ReadAllText(file);
            Assert.DoesNotMatch(@"\b(DateTime(?:Offset)?\.(Now|Today)|ToLocalTime\s*\()", source);
            if (!parts.Contains("Service"))
            {
                Assert.DoesNotContain("FeatureTelemetry.Start(", source);
            }
        }
    }
}
