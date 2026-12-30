using System.Reflection;
using System.Text.RegularExpressions;
using DayByDay.Api.Mcp;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using ModelContextProtocol.Server;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest;

// Every behaviour is one command or query, and its handler holds the flow. These tests keep business logic from settling
// in a service, a controller, an MCP tool or a helper. docs/backend/patterns.md#where-logic-lives explains the rule.
public sealed partial class HandlerArchitectureTests
{
    // Requests that no HTTP route reaches, by reason. A new command or query gets a route, whether the web app uses it
    // or not. It joins this list only when one of these reasons holds.
    private static readonly Dictionary<string, string[]> WithoutRoute = new()
    {
        ["A step of another command, which has the route"] =
        [
            "EditEventCommand",
            "EditTaskCommand",
            "SignInUserCommand",
        ],
        ["What one channel does in a request of api/messages, which has the route"] =
        [
            "CreateEmailDraftCommand",
            "CreateSmsDraftCommand",
            "DeleteEmailDraftCommand",
            "DeleteSmsDraftCommand",
            "ForwardEmailCommand",
            "GetEmailDraftQuery",
            "GetEmailPreviewQuery",
            "GetSmsDraftQuery",
            "GetSmsPreviewQuery",
            "ReplyEmailCommand",
            "ReplySmsCommand",
            "SendEmailCommand",
            "SendEmailDraftCommand",
            "SendSmsDraftCommand",
            "UpdateEmailDraftCommand",
            "UpdateSmsDraftCommand",
        ],
        ["The choices for messages in a backup, which api/backups writes and restores"] =
        [
            "ListMessageChoicesQuery",
            "RestoreMessageChoicesCommand",
        ],
        ["A step of api/messages/run, which the host repeats for every user with messages to handle"] =
        [
            "ApplyReceiptCommand",
            "CheckEmailAttemptCommand",
            "CheckSmsAttemptCommand",
            "CompleteByReplyCommand",
            "ControlSmsCommand",
            "CopyMailboxDraftsCommand",
            "CopyMailboxMessagesCommand",
            "DispatchEmailCommand",
            "DispatchSmsCommand",
            "FileReplyCommand",
            "FindRepeatedEventQuery",
            "FindRepeatedTaskQuery",
            "GetSourceRecordsQuery",
            "KeepNoteCommand",
            "LinkMailboxRecordsCommand",
            "ListBusyUsersQuery",
            "PlanReminderCommand",
            "PurgeMessagesCommand",
            "RelayReplyCommand",
            "RunMailboxImportCommand",
            "SnoozeByReplyCommand",
            "SortMessageCommand",
            "SyncMailboxCommand",
        ],
        ["What api/sms/inbound, api/sms/status and api/admin/messages/sms save from the provider"] =
        [
            "AcceptSmsCommand",
            "CatchUpSmsCommand",
            "RecordSmsReportCommand",
        ],
        ["Part of a copy with a provider, which api/planning/sync starts and the host repeats"] =
        [
            "CopyProviderRecordsCommand",
            "DeleteProviderListsCommand",
            "GetSyncDueQuery",
            "LinkProviderRecordsCommand",
            "PushEventsCommand",
            "PushTaskListsCommand",
            "PushTasksCommand",
            "SyncProviderCommand",
            "WatchProviderCommand",
        ],
        ["What reading and sorting a message ask OpenAI"] = ["CreateOpenAiResponseCommand"],
        ["The history of a question, which api/planning/history serves for every kind of record"] =
        [
            "GetQuestionVersionsQuery",
            "UndoQuestionChangeCommand",
        ],
        [
            "Runs around a request: who it acts for, what that user confirmed, its activity and its idempotency key"
        ] =
        [
            "AbandonIdempotencyKeyCommand",
            "AnswerCentralMemoryCommand",
            "AskCentralMemoryCommand",
            "AuthenticateAccessTokenQuery",
            "CompleteIdempotencyKeyCommand",
            "FinishActivityCommand",
            "HasReadMemoryQuery",
            "RecordChangesCommand",
            "ReserveIdempotencyKeyCommand",
            "StartActivityCommand",
        ],
        ["Opens the mailbox, which only an assistant with a permission for email may do"] =
        [
            "AdoptEmailDraftCommand",
            "CreateEmailLabelCommand",
            "DeleteEmailLabelCommand",
            "FindDraftsQuery",
            "FindEmailQuery",
            "GetEmailAttachmentQuery",
            "GetEmailMessageQuery",
            "GetEmailThreadQuery",
            "GetMailboxDraftQuery",
            "ListEmailDraftsQuery",
            "ListEmailLabelsQuery",
            "ModifyEmailCommand",
            "ReadDraftQuery",
            "ReadMessageQuery",
            "ReadThreadQuery",
            "SearchEmailQuery",
            "SearchMessagesQuery",
            "TrashEmailCommand",
            "UpdateEmailLabelCommand",
        ],
    };

    // Code outside a command that saves rows, documents or files, by reason. A write that only one command makes belongs in
    // its handler.
    private static readonly Dictionary<string, string[]> SharedWriters = new()
    {
        ["Ends the writes of several commands"] = ["PlanningWrites", "QuestionWrites"],
        ["A step that several commands share"] =
        [
            "AttachmentStore",
            "BackupFiles",
            "ChecklistWrites",
            "EmailDrafts",
            "EmailMarks",
            "EmailOutbox",
            "EmailParcels",
            "EmailRows",
            "Letters",
            "MessageAttempts",
            "MessageCounters",
            "MessageOrders",
            "MessageThreads",
            "Outcomes",
            "People",
            "ProviderPush",
            "QuestionTags",
            "SmsLedger",
            "SmsOptOuts",
            "SmsRoutes",
            "SyncLinks",
            "TagWrites",
        ],
        ["Keeps the documents, tokens and activity of a user for every feature"] =
        [
            "ChangeEntries",
            "IntegrationVault",
            "UserDocuments",
        ],
        ["Removes everything of one user, one class for each module"] =
        [
            "BackupEraser",
            "MemoryEraser",
            "PlanningEraser",
            "PlanningRows",
            "MessageRows",
            "UserEraser",
        ],
        ["Ends what waited in a module when a user restores a backup"] = ["MessageRestore"],
        ["Encrypts the rows of one user with a new key, for every module"] = ["RowRewriter"],
        ["Removes unused files for the storage page of Admin, one class for each area"] =
        [
            "AttachmentArea",
            "BackupArea",
            "MessageArea",
        ],
        ["Removes history past its bound, with every save"] =
        [
            "HistoryRetention",
            "QuestionHistoryRetention",
        ],
        ["Imports an export of the files from the command line"] = ["StoreArchive"],
    };

    private static readonly string Source = Path.Combine(ArchitectureTests.Root, "dotnet");

    private static readonly string[] Files = Directory
        .EnumerateFiles(Source, "*.cs", SearchOption.AllDirectories)
        .Where(file => !Folders(file).Any(part => part is "obj" or "bin" or "Migrations"))
        .ToArray();

    private static readonly Type[] Types = ArchitectureTests
        .Features.SelectMany(feature => feature.GetTypes())
        .ToArray();

    private static readonly Type[] Controllers = Types
        .Where(type => type.IsAssignableTo(typeof(ControllerBase)))
        .ToArray();

    private static readonly Type[] Services = Types
        .Where(type =>
            type is { IsClass: true, IsNested: false }
            && type.Namespace?.EndsWith(".Service", StringComparison.Ordinal) == true
        )
        .ToArray();

    [GeneratedRegex(@"\bservice\s*\.\s*(\w+)\(")]
    private static partial Regex ServiceCall();

    [GeneratedRegex(@"\bnew (\w+(?:Command|Query))\(")]
    private static partial Regex NewRequest();

    [GeneratedRegex(@"\b(if|for|foreach|while|switch|try|catch|throw)\b|\?\?| \? ")]
    private static partial Regex Decision();

    [GeneratedRegex(
        @"\b(SaveChanges|ExecuteUpdate|ExecuteDelete)(Async)?\(|\w+Writes\.Save\(|\bdocuments\.Write\("
    )]
    private static partial Regex Save();

    [GeneratedRegex(@"\.(Put|Delete|DeletePrefix)\(")]
    private static partial Regex SaveFile();

    [GeneratedRegex(
        @"\b(await|\w*DbContext|ISender|HttpClient|HttpContext|TimeProvider|IServiceProvider|File\.\w+|(DateTime|DateTimeOffset)\.(UtcNow|Now|Today))\b"
    )]
    private static partial Regex Outside();

    private static string[] Folders(string file) =>
        Path.GetDirectoryName(Path.GetRelativePath(Source, file))!.Split(Path.DirectorySeparatorChar);

    private static string Text(Type type) => File.ReadAllText(ArchitectureTests.FileFor(type));

    private static MethodInfo[] Declared(Type type) =>
        type.GetMethods(
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly
        );

    // The source of each action or tool: from its attribute to the next one.
    private static string[] Blocks(string source, string attribute) => source.Split(attribute)[1..];

    // The requests that the methods of this name send.
    private static IEnumerable<string> Sent(string service, string method) =>
        Blocks(service, "\n    public ")
            .Where(block => Regex.IsMatch(block, $@"^[^(\n]*\b{method}\("))
            .SelectMany(block => NewRequest().Matches(block).Select(match => match.Groups[1].Value));

    [Fact]
    public void AServiceMethodSendsOneRequestAndDecidesNothing()
    {
        Assert.NotEmpty(Services);
        foreach (var service in Services)
        {
            var source = Text(service);
            var dependency = Assert.Single(Assert.Single(service.GetConstructors()).GetParameters());
            Assert.Equal(typeof(ISender), dependency.ParameterType);
            var decision = Decision().Match(source);
            Assert.False(
                decision.Success,
                $"{service.Name} uses '{decision.Value}'. Move it to the handler."
            );
            foreach (var overloads in Declared(service).GroupBy(method => method.Name))
            {
                Assert.True(
                    Sent(source, overloads.Key).Count() == overloads.Count(),
                    $"{service.Name}.{overloads.Key} must send one request."
                );
            }
        }
    }

    [Fact]
    public void AnActionAndAToolMakeOneServiceCall()
    {
        Assert.NotEmpty(Controllers);
        foreach (var controller in Controllers)
        {
            foreach (var action in Blocks(Text(controller), "[Http"))
            {
                Assert.True(ServiceCall().Count(action) <= 1, $"{controller.Name}: [Http{action}");
            }
        }

        var tools = typeof(McpAccess)
            .Assembly.GetTypes()
            .Where(type => Declared(type).Any(method => method.IsDefined(typeof(McpServerToolAttribute))))
            .ToArray();
        Assert.NotEmpty(tools);
        foreach (var type in tools)
        {
            var methods = Declared(type)
                .Where(method => method.IsDefined(typeof(McpServerToolAttribute)))
                .ToArray();
            foreach (var method in methods)
            {
                var service = Assert.Single(method.GetParameters(), item => item.ParameterType.IsInterface);
                Assert.Equal("service", service.Name);
                Assert.Contains(service.ParameterType.Assembly, ArchitectureTests.Features);
            }
            var source = File.ReadAllText(
                Path.Combine(Source, type.Assembly.GetName().Name!, type.Name + ".cs")
            );
            var blocks = Blocks(source, "[McpServerTool(");
            Assert.Equal(methods.Length, blocks.Length);
            Assert.All(blocks, tool =>
                Assert.True(ServiceCall().Count(tool) == 1, $"{type.Name}: [McpServerTool({tool}")
            );
        }
    }

    [Fact]
    public void EveryRequestHasARouteOrAReasonNotToHaveOne()
    {
        var routed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var controller in Controllers)
        {
            var contract = controller.GetConstructors().Single().GetParameters().Single().ParameterType;
            var service = Text(Assert.Single(Services, type => type.IsAssignableTo(contract)));
            foreach (Match call in ServiceCall().Matches(Text(controller)))
            {
                routed.UnionWith(Sent(service, call.Groups[1].Value));
            }
        }
        var requests = Types
            .Where(type => type.IsAssignableTo(typeof(IBaseRequest)))
            .Select(type => type.Name);
        AssertSame(WithoutRoute, requests.Except(routed), "has no route");
    }

    [Fact]
    public void OnlyACommandSavesUnlessSeveralShareTheWrite()
    {
        // The object store itself is a provider adapter, so its own project does not count.
        var saving = Files
            .Where(file => !Folders(file).Contains("Commands") && !Folders(file)[0].EndsWith(".Storage"))
            .Where(file => Saves(File.ReadAllText(file)))
            .Select(file => Path.GetFileNameWithoutExtension(file));
        AssertSame(SharedWriters, saving, "saves outside a command");
    }

    private static bool Saves(string source) =>
        Save().IsMatch(source) || (source.Contains("IObjectStore") && SaveFile().IsMatch(source));

    private static void AssertSame(
        Dictionary<string, string[]> listed,
        IEnumerable<string> found,
        string problem
    )
    {
        var names = listed.Values.SelectMany(group => group).ToArray();
        var actual = found.ToArray();
        Assert.Equal(names.Distinct().Count(), names.Length);
        Assert.True(!actual.Except(names).Any(), $"{string.Join(", ", actual.Except(names))} {problem}.");
        Assert.True(
            !names.Except(actual).Any(),
            $"Remove {string.Join(", ", names.Except(actual))} from the list."
        );
    }

    [Fact]
    public void ABusinessRuleReadsNothingAndWritesNothing()
    {
        var rules = Files
            .Where(file =>
                Folders(file)[^1] == "BusinessRules" || file.EndsWith("Rules.cs", StringComparison.Ordinal)
            )
            .ToArray();
        Assert.NotEmpty(rules);
        foreach (var file in rules)
        {
            var found = Outside().Match(File.ReadAllText(file));
            Assert.False(found.Success, $"{Path.GetFileName(file)} uses {found.Value}. A rule only decides.");
        }
    }

    // The host accepts 64 KiB. A route that forgot its own bound once refused every file and long text from the browser,
    // while MCP, which has other bounds, accepted them.
    [Fact]
    public void ARouteThatTakesALongTextOrAFileNamesItsBound()
    {
        var actions = Controllers
            .SelectMany(Declared)
            .Where(method => method.IsDefined(typeof(HttpMethodAttribute)))
            .Where(method =>
                method
                    .GetParameters()
                    .Any(item => item.IsDefined(typeof(FromBodyAttribute)) && IsLong(item.ParameterType))
            )
            .ToArray();
        Assert.NotEmpty(actions);
        Assert.All(actions, action =>
            Assert.True(
                action.IsDefined(typeof(RequestSizeLimitAttribute)),
                $"{action.DeclaringType!.Name}.{action.Name} needs RequestSizeLimit."
            )
        );
    }

    private static bool IsLong(Type body, bool list = false)
    {
        var type = body.IsArray ? body.GetElementType()! : body;
        list |= body.IsArray;
        return type.GetProperties()
            .Any(item =>
                item.Name is "Description" or "Body" or "ContentBase64"
                || (list && item.Name is "Text" or "Answer")
                || (
                    item.PropertyType.Name.EndsWith("Dto", StringComparison.Ordinal)
                    && IsLong(item.PropertyType, list)
                )
            );
    }
}
