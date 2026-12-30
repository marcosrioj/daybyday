// @vitest-environment node
import { readFile } from "node:fs/promises";
import { describe, expect, it } from "vitest";
import {
  actorText,
  kindText,
  natureText,
  reasonText,
  reminderReason,
  resultText,
  stageText,
  stateOf,
} from "../src/domains/messages/message-text";
import { operations } from "../src/domains/settings/message-ai-form";

const server = new URL("../../../dotnet/", import.meta.url);
const source = (path: string) => readFile(new URL(path, server), "utf8");
const feature = "DayByDay.Messages.Business.Conversation/";
const constants = async (path: string) =>
  [...(await source(path)).matchAll(/const string (\w+) = "(\w+)"/g)].map(([, , code]) => code);
const distinct = (values: string[]) => new Set(values).size;

// The codes that the server can give as a reason, by the file that decides about them. A new one belongs here with words
// of its own in message-text.
const reasons: Record<string, { sms?: string[]; email?: string[]; both?: string[] }> = {
  "BusinessRules/PreferenceRules.cs": {
    both: ["paused", "not_allowed", "new_notice", "disconnected", "needs_replies", "needs_sorting"],
    email: ["not_kept"],
    sms: ["commands_off", "actions_off"],
  },
  "BusinessRules/CapabilityRules.cs": { both: ["unsupported", "permission", "not_set_up"] },
  "BusinessRules/ReminderRules.cs": { both: ["announced", "completed", "no_time", "past"] },
  "Commands/ApplyReceipt/ApplyReceiptCommandHandler.cs": {
    both: [
      ...["actions_not_chosen", "closed", "interrupted", "nothing_waits", "reading_limit"],
      ...["relay_not_chosen", "several", "unclear"],
    ],
    sms: ["file"],
  },
  "Commands/SortMessage/SortMessageCommandHandler.cs": {
    both: [
      ...["already_linked", "changed", "creation_off", "interrupted", "linking_off"],
      ...["nothing_chosen", "nothing_to_add", "read_only", "repeated", "sorting_off"],
      "suggestions_off",
    ],
  },
  "Commands/SnoozeByReply/SnoozeByReplyCommandHandler.cs": {
    both: ["item_changed", "not_enabled", "reminder_off", "too_late"],
  },
  "Queries/GetThread/GetThreadQueryHandler.cs": {
    both: ["own_conversation", "item_removed", "participant_removed"],
    email: ["nothing_to_answer"],
  },
  "Queries/GetRecordMessages/GetRecordMessagesQueryHandler.cs": {
    both: ["choose_occurrence", "no_key"],
  },
  "Email/Compose/EmailOutbox.cs": { email: ["blocked", "disconnected", "no_recipient"] },
  "Email/Compose/EmailDrafts.cs": { email: ["draft_gone", "draft_locked"] },
  "Email/Commands/DispatchEmail/DispatchEmailCommandHandler.cs": {
    email: ["account_disabled", "draft_changed", "email_busy", "email_send_unconfirmed", "stopped"],
  },
  "Email/EmailChannel.cs": { email: ["account_changed", "email_disconnected"] },
  "Email/EmailReminders.cs": { email: ["replaced", "message_unsupported"] },
  "Sms/SmsChannel.cs": { sms: ["code", "list_full", "number_changed", "phone_changed"] },
  "Sms/Compose/SmsComposer.cs": {
    sms: [
      ...["country", "declined", "disabled", "no_consent", "no_number", "no_phone", "no_sender"],
      ...["no_text", "opted_out", "person_blocked", "sends_only", "too_long", "unanswered"],
    ],
  },
  "Sms/BusinessRules/DispatchRules.cs": {
    sms: [
      ...["budget", "catching_up", "daily_limit", "held", "mode_changed", "number_not_ready"],
      "quiet_hours",
    ],
  },
  "Sms/BusinessRules/StatusRules.cs": {
    sms: [
      ...["blocked", "country_blocked", "credentials", "filtered", "invalid_number"],
      ...["not_a_mobile", "provider_error", "sender_invalid", "unreachable", "unregistered"],
    ],
  },
  "Sms/SmsReminders.cs": { sms: ["reminders_off"] },
  "Sms/Commands/MaintainSms/MaintainSmsCommandHandler.cs": { sms: ["restored"] },
  "Sms/Commands/DispatchSms/DispatchSmsCommandHandler.cs": { sms: ["retrying"] },
};

describe("the words for what the server tells with a code", () => {
  it("has words for every reason on its channel", async () => {
    const general = reasonText("not a reason");
    for (const [path, { sms = [], email = [], both = [] }] of Object.entries(reasons)) {
      const file = await source(feature + path);
      for (const code of [...sms, ...email, ...both])
        expect(file, `${code} in ${path}`).toContain(`"${code}"`);
      for (const code of [...sms, ...both]) expect(reasonText(code, "sms"), code).not.toBe(general);
      for (const code of [...email, ...both])
        expect(reasonText(code, "email"), code).not.toBe(general);
    }
    for (const code of await constants(feature + "Email/EmailReasons.cs"))
      expect(reasonText(code, "email", true), code).not.toBe(general);
  });

  it("speaks of texts only about a text, and of mail only about an email", () => {
    for (const code of ["closed", "disconnected", "reminder_off", "paused", "stopped", "blocked"])
      expect(reasonText(code, "email", true)).not.toMatch(/\btexts?\b|phone|carrier/i);
    for (const code of ["disconnected", "paused", "stopped", "blocked"])
      expect(reasonText(code, "sms")).not.toMatch(/mailbox|email/i);
    // What a message arrived for is not what keeps one from going out.
    expect(reasonText("bounce", "email", true)).not.toBe(reasonText("bounce", "email"));
    expect(reminderReason("disconnected", "email")).toContain("Connect the same one again");
  });

  it("names each state, stage, result and kind of writer once", async () => {
    const models = "DayByDay.Models.Messages/Constants/";
    const states = await constants(models + "MessageStates.cs");
    for (const channel of ["sms", "email"]) {
      const known = states.map((state) => stateOf(state, channel));
      expect(distinct(known.map(({ label }) => label))).toBe(states.length);
      expect(distinct(known.map(({ detail }) => detail))).toBe(states.length);
      expect(known.map(({ detail }) => detail)).not.toContain(stateOf("none", channel).detail);
    }
    const stages = await constants(models + "MessageStages.cs");
    expect(stages).toHaveLength(4);
    expect(distinct([...stages, "another"].map(stageText))).toBe(stages.length + 1);

    const results = await constants(models + "MessageResults.cs");
    expect(results.length).toBeGreaterThan(15);
    const words = [...results, "another"].map((status) => resultText({ status, itemKind: "task" }));
    expect(distinct(words)).toBe(words.length);
    expect(resultText({ status: "created", itemKind: "event" })).toBe("Added an event");

    const natures = ["automatic", "list", "calendar", "away", "bounce"];
    expect(distinct(natures.map((nature) => natureText(nature) ?? ""))).toBe(natures.length);
    expect(natureText("person")).toBeUndefined();
    const actors = ["rule", "ai", "user", "assistant"];
    expect(distinct(actors.map((actor) => actorText({ actor, agent: null })))).toBe(actors.length);
    expect(kindText("forward")).toBe("Forwarded message");
  });

  it("offers a choice for every operation that the server knows, and no other", async () => {
    const known = await constants("DayByDay.Models.Messages/Constants/MessageOperations.cs");
    expect(Object.keys(operations).toSorted()).toEqual(known.toSorted());
  });
});
