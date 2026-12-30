using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Settings;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// The settings for OpenAI as the page sends them.
internal static class MessageAi
{
    // The request that changes nothing in this scope.
    public static MessageAiRequestDto Same(MessageAiScopeDto scope)
    {
        bool? Own(string operation) => Choice(scope, operation) is { } choice ? choice == "on" : null;
        return new(
            scope.Channel,
            scope.AccountId,
            scope.Version,
            scope.Paused,
            scope.AllowedUtc != null,
            MessageNotices.Reading,
            Own(MessageOperations.Replies),
            Own(MessageOperations.Matching),
            Own(MessageOperations.Confirmations),
            Own(MessageOperations.Actions),
            Own(MessageOperations.Relay),
            Own(MessageOperations.Sorting),
            Choice(scope, MessageOperations.Creation),
            Own(MessageOperations.Linking),
            Own(MessageOperations.Suggestions),
            scope.Notices.Choice is { } notices ? notices == "on" : null,
            scope.TaskList.Choice,
            scope.Zone?.Choice
        );
    }

    public static MessageAiOperationDto Of(this MessageAiScopeDto scope, string operation) =>
        scope.Operations.Single(item => item.Operation == operation);

    private static string? Choice(MessageAiScopeDto scope, string operation) => scope.Of(operation).Choice;
}
