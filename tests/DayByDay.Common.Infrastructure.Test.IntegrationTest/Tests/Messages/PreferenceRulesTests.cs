using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// What a choice comes to: whose choice counts, what stops it, and what it needs. No row is no choice.
public sealed class PreferenceRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly PreferenceRules.Facts Email = new(MessageChannels.Email);
    private static readonly PreferenceRules.Facts Sms = new(MessageChannels.Sms);

    private static PreferenceEntry Row(bool? all = null, string? creation = null, bool allowed = false) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Channel = MessageChannels.Email,
            Replies = all,
            Matching = all,
            Confirmations = all,
            Actions = all,
            Relay = all,
            Sorting = all,
            Creation = creation
                ?? (
                    all == null ? null
                    : all.Value ? PreferenceEntry.Automatic
                    : PreferenceEntry.Off
                ),
            Linking = all,
            Suggestions = all,
            AllowedUtc = allowed ? Now : null,
            AllowedNotice = allowed ? MessageNotices.Reading : null,
            CreatedUtc = Now,
            UpdatedUtc = Now,
        };

    private static string[] On(PreferenceRules.Scopes scopes, PreferenceRules.Facts facts) =>
        [.. MessageOperations.All.Where(PreferenceRules.Resolve(scopes, facts).Is)];

    [Fact]
    public void EverythingIsOffUntilTheUserTurnsItOn()
    {
        var none = new PreferenceRules.Scopes();
        foreach (var operation in MessageOperations.All)
        {
            Assert.Equal(
                new(PreferenceRules.Off, PreferenceRules.Default),
                PreferenceRules.Choose(none, operation)
            );
            Assert.Equal((PreferenceRules.Disabled, null), PreferenceRules.State(none, operation, Email));
        }
        Assert.Equal((true, PreferenceRules.Default), PreferenceRules.Notices(none));
        var resolved = PreferenceRules.Resolve(none, Email);
        Assert.Equal(
            (PreferenceEntry.Off, null, PreferenceRules.UsualZone),
            (resolved.Creation, resolved.TaskListId, resolved.Zone)
        );
        // An agreement alone turns nothing on.
        Assert.Empty(On(new(Account: Row(allowed: true)), Email));
    }

    [Fact]
    public void TheNarrowestChoiceCounts()
    {
        var personal = Row(all: true);
        var channel = Row();
        channel.Sorting = false;
        var account = Row(allowed: true);
        account.Linking = false;
        account.Creation = PreferenceEntry.Review;
        var scopes = new PreferenceRules.Scopes(personal, channel, account);
        Assert.Equal(new("on", "personal"), PreferenceRules.Choose(scopes, MessageOperations.Replies));
        Assert.Equal(new("off", "channel"), PreferenceRules.Choose(scopes, MessageOperations.Sorting));
        Assert.Equal(new("off", "account"), PreferenceRules.Choose(scopes, MessageOperations.Linking));
        Assert.Equal(new("review", "account"), PreferenceRules.Choose(scopes, MessageOperations.Creation));
        // Without sorting there is nothing to create or to suggest from.
        Assert.Equal(
            [
                MessageOperations.Replies,
                MessageOperations.Matching,
                MessageOperations.Confirmations,
                MessageOperations.Actions,
                MessageOperations.Relay,
            ],
            On(scopes, Email)
        );
        Assert.Equal(
            (PreferenceRules.Blocked, "needs_sorting"),
            PreferenceRules.State(scopes, MessageOperations.Suggestions, Email)
        );
        // Taking a choice back returns to the wider one.
        channel.Sorting = null;
        Assert.Equal(new("on", "personal"), PreferenceRules.Choose(scopes, MessageOperations.Sorting));
        Assert.Equal(PreferenceEntry.Review, PreferenceRules.Resolve(scopes, Email).Creation);
        Assert.DoesNotContain(MessageOperations.Linking, On(scopes, Email));
    }

    [Fact]
    public void TheListTheZoneAndTheBellFollowTheSameOrder()
    {
        var personal = Row();
        (personal.TaskListId, personal.Zone, personal.Notices) = ("list-1", "America/Toronto", false);
        var account = Row(allowed: true);
        account.Zone = "America/Vancouver";
        var scopes = new PreferenceRules.Scopes(personal, null, account);
        Assert.Equal(("list-1", "personal"), PreferenceRules.List(scopes));
        Assert.Equal(("America/Vancouver", "account"), PreferenceRules.Zone(scopes));
        // Nobody chose a time zone, and dates in email still mean something.
        Assert.Equal((PreferenceRules.UsualZone, "default"), PreferenceRules.Zone(new()));
        Assert.Equal(PreferenceRules.UsualZone, PreferenceRules.Resolve(new(), Email).Local.Id);
        Assert.Equal((false, "personal"), PreferenceRules.Notices(scopes));
        var resolved = PreferenceRules.Resolve(scopes, Email);
        Assert.Equal(
            ("list-1", "America/Vancouver", false),
            (resolved.TaskListId, resolved.Local.Id, resolved.Notices)
        );
        account.Zone = "Nowhere/Place";
        Assert.Equal(TimeZoneInfo.Utc, PreferenceRules.Resolve(scopes, Email).Local);
    }

    // A pause anywhere above the account holds it, and no choice changes by it.
    [Fact]
    public void APauseStopsEverythingBelowItAndForgetsNothing()
    {
        var (personal, channel, account) = (Row(), Row(), Row(all: true, allowed: true));
        var scopes = new PreferenceRules.Scopes(personal, channel, account);
        Assert.Equal(MessageOperations.All, On(scopes, Email));
        foreach (var row in new[] { personal, channel, account })
        {
            row.PausedUtc = Now;
            Assert.Empty(On(scopes, Email));
            Assert.All(MessageOperations.All, operation =>
            {
                Assert.Equal(
                    (PreferenceRules.Paused, "paused"),
                    PreferenceRules.State(scopes, operation, Email)
                );
                Assert.Equal(PreferenceRules.Account, PreferenceRules.Choose(scopes, operation).Origin);
            });
            // Something that waits says so and is not wanted at the moment, so no mailbox is read for it.
            Assert.False(PreferenceRules.Resolve(scopes, Email).Wants(MessageOperations.Sorting));
            row.PausedUtc = null;
        }
        Assert.Equal(MessageOperations.All, On(scopes, Email));
    }

    // Choices for everything never agree for an account. That includes the one that the user connects tomorrow.
    [Fact]
    public void AWideChoiceIsNoPermission()
    {
        var scopes = new PreferenceRules.Scopes(Row(all: true), Row(all: true), null);
        Assert.Empty(On(scopes, Email));
        Assert.Equal(
            (PreferenceRules.Permission, "not_allowed"),
            PreferenceRules.State(scopes, MessageOperations.Sorting, Email)
        );
        Assert.Equal(
            (PreferenceRules.Enabled, null),
            PreferenceRules.Wide(scopes, MessageOperations.Sorting, Email)
        );
        Assert.Equal(MessageOperations.All, On(scopes with { Account = Row(allowed: true) }, Email));
    }

    // Who had turned on the sorting of mail before Messages agreed to that alone.
    [Fact]
    public void AnEarlierAgreementCoversOnlyWhatTheAccountDidThen()
    {
        var account = Row(all: false, allowed: true);
        (account.AllowedNotice, account.Sorting, account.Creation) = (
            MessageNotices.Former,
            true,
            PreferenceEntry.Automatic
        );
        var scopes = new PreferenceRules.Scopes(Row(all: true), null, account);
        Assert.Equal([MessageOperations.Sorting, MessageOperations.Creation], On(scopes, Email));
        // An operation that begins to follow the wider choice needs the present notice.
        account.Replies = null;
        Assert.Equal(
            (PreferenceRules.Permission, "new_notice"),
            PreferenceRules.State(scopes, MessageOperations.Replies, Email)
        );
        account.AllowedNotice = MessageNotices.Reading;
        Assert.Equal(
            (PreferenceRules.Enabled, null),
            PreferenceRules.State(scopes, MessageOperations.Replies, Email)
        );
    }

    [Fact]
    public void WhatIsInTheWayIsNamedOneByOne()
    {
        var account = Row(all: true, allowed: true);
        var scopes = new PreferenceRules.Scopes(null, null, account);
        var facts = Email with { Connected = false, Service = "openai_key_required", Kept = false };
        (string, string?) Now() => PreferenceRules.State(scopes, MessageOperations.Replies, facts);
        Assert.Equal((PreferenceRules.Unavailable, "disconnected"), Now());
        facts = facts with { Connected = true };
        Assert.Equal((PreferenceRules.Unavailable, "openai_key_required"), Now());
        facts = facts with { Service = null };
        Assert.Equal((PreferenceRules.Blocked, "not_kept"), Now());
        facts = facts with { Kept = true };
        Assert.Equal((PreferenceRules.Enabled, null), Now());
        // What the user chose and does not work now is still wanted, so a message says why nobody looked at it.
        var resolved = PreferenceRules.Resolve(scopes, facts with { Service = "openai_quota" });
        Assert.True(resolved.Wants(MessageOperations.Sorting));
        Assert.Equal("openai_quota", resolved.Problem(MessageOperations.Sorting));
        Assert.Null(PreferenceRules.Resolve(scopes, facts).Problem(MessageOperations.Sorting));
        Assert.Null(PreferenceRules.Resolve(new(), facts).Problem(MessageOperations.Sorting));
    }

    [Theory]
    // Text messages: the replies come first, and what the user says themselves needs their agreement for the phone.
    [InlineData("sms", "replies", "matching", "needs_replies")]
    [InlineData("sms", "replies", "confirmations", "needs_replies")]
    [InlineData("sms", "replies", "actions", "needs_replies")]
    [InlineData("sms", "replies", "relay", "needs_replies")]
    [InlineData("sms", "replies", "sorting", "needs_replies")]
    [InlineData("sms", "replies", "creation", "needs_replies")]
    [InlineData("sms", "sorting", "creation", "needs_sorting")]
    [InlineData("sms", "sorting", "linking", "needs_sorting")]
    [InlineData("sms", "sorting", "suggestions", "needs_sorting")]
    // A mailbox has no phone, so its sorting asks for nothing about replies.
    [InlineData("email", "replies", "matching", "needs_replies")]
    [InlineData("email", "replies", "actions", "needs_replies")]
    [InlineData("email", "replies", "sorting", null)]
    [InlineData("email", "replies", "creation", null)]
    [InlineData("email", "replies", "suggestions", null)]
    [InlineData("email", "sorting", "creation", "needs_sorting")]
    [InlineData("email", "sorting", "replies", null)]
    [InlineData("email", "matching", "relay", null)]
    public void AnOperationNamesTheOneThatItNeeds(
        string channel,
        string off,
        string operation,
        string? reason
    )
    {
        var account = Row(all: true, allowed: true);
        switch (off)
        {
            case MessageOperations.Replies:
                account.Replies = false;
                break;
            case MessageOperations.Matching:
                account.Matching = false;
                break;
            default:
                account.Sorting = false;
                break;
        }
        var state = PreferenceRules.State(
            new(null, null, account),
            operation,
            channel == MessageChannels.Sms ? Sms : Email
        );
        Assert.Equal((reason == null ? PreferenceRules.Enabled : PreferenceRules.Blocked, reason), state);
    }

    [Fact]
    public void ThePhoneAndTheAdminHaveTheirSayAboutTextMessages()
    {
        var scopes = new PreferenceRules.Scopes(null, null, Row(all: true, allowed: true));
        var silent = Sms with { Commands = false };
        Assert.Equal(
            (PreferenceRules.Blocked, "commands_off"),
            PreferenceRules.State(scopes, MessageOperations.Actions, silent)
        );
        Assert.Equal(
            (PreferenceRules.Blocked, "commands_off"),
            PreferenceRules.State(scopes, MessageOperations.Relay, silent)
        );
        Assert.True(PreferenceRules.Resolve(scopes, silent).Is(MessageOperations.Sorting));
        var still = Sms with { Actions = false };
        Assert.Equal(
            (PreferenceRules.Blocked, "actions_off"),
            PreferenceRules.State(scopes, MessageOperations.Actions, still)
        );
        Assert.True(PreferenceRules.Resolve(scopes, still).Is(MessageOperations.Relay));
    }

    // Sorting that adds by itself needs no copy of the message. Everything that points back to it does.
    [Fact]
    public void OnlyAutomaticCreationWorksWithoutASavedCopy()
    {
        var facts = Email with { Kept = false };
        var account = Row(all: true, allowed: true);
        var scopes = new PreferenceRules.Scopes(null, null, account);
        Assert.Equal([MessageOperations.Sorting, MessageOperations.Creation], On(scopes, facts));
        account.Creation = PreferenceEntry.Review;
        Assert.Equal([MessageOperations.Sorting], On(scopes, facts));
        Assert.Equal(
            (PreferenceRules.Blocked, "not_kept"),
            PreferenceRules.State(scopes, MessageOperations.Creation, facts)
        );
        Assert.Equal(PreferenceEntry.Off, PreferenceRules.Resolve(scopes, facts).Creation);
    }

    [Fact]
    public void OnlyWhatIsTurnedOnAsksForANewAgreement()
    {
        var row = Row(all: false);
        row.Sorting = true;
        row.Creation = PreferenceEntry.Review;
        var same = ChoiceRules.Of(row, null, null);
        Assert.False(ChoiceRules.Widens(row, same));
        Assert.False(ChoiceRules.Widens(row, same with { Sorting = false, Creation = PreferenceEntry.Off }));
        Assert.True(ChoiceRules.Widens(row, same with { Replies = true }));
        // Following a wider choice can turn on more later.
        Assert.True(ChoiceRules.Widens(row, same with { Linking = null }));
        Assert.True(ChoiceRules.Widens(row, same with { Creation = PreferenceEntry.Automatic }));
        row.Creation = PreferenceEntry.Automatic;
        Assert.False(ChoiceRules.Widens(row, same with { Creation = PreferenceEntry.Review }));
        // The list, the zone and the bell say nothing about what is read.
        Assert.False(
            ChoiceRules.Widens(
                row,
                ChoiceRules.Of(row, null, null) with
                {
                    Zone = "UTC",
                    TaskListId = "x",
                    Notices = true,
                }
            )
        );
    }
}
