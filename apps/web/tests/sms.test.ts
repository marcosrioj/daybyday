// @vitest-environment node
import { readFile } from "node:fs/promises";
import { afterEach, describe, expect, it, vi } from "vitest";
import { createDemo } from "../dev/demo";
import { visiblePages } from "../src/app/navigation";
import { activityRecord, itemRef, targetOf } from "../src/domains/planning/record-route";
import { listed, manual, permissions } from "../src/domains/settings/permissions";
import { leadChoices, leadText } from "../src/domains/sms/lead";
import {
  noticeVersion,
  participantNotice,
  personalNotice,
  responsibilityNotice,
} from "../src/domains/sms/sms-notice";
import { isFullName } from "../src/domains/sms/sms-others";
import {
  kindText,
  reasonText,
  reminderReason,
  stateOf,
} from "../src/domains/messages/message-text";
import { onlySends } from "../src/domains/sms/sms-text";
import { firstOf, itemKey, itemsOf, itemTitle, personOf } from "../src/domains/messages/thread-row";
import { shownNumber } from "../src/domains/sms/use-sms";
import { ApiFailure, client, message } from "../src/platform/api";
import type { MessageThreadSummary } from "../src/shared/types/contracts";

const root = new URL("../../../", import.meta.url);
const source = (path: string) => readFile(new URL(path, root), "utf8");

describe("the words about text messages", () => {
  it("asks with the version that the server expects", async () => {
    const constants = await source("dotnet/DayByDay.Models.Messages/Constants/SmsNotice.cs");
    expect(constants).toContain(`Version = "${noticeVersion}"`);
  });

  it("keeps the words that a person and a user accept in the guide", async () => {
    const guide = await source("docs/integrations/sms.md");
    for (const language of ["en", "fr"]) expect(guide).toContain(participantNotice("", language));
    expect(guide).toContain(responsibilityNotice);
  });

  it("never calls the responsibility of the user a consent of the person", () => {
    expect(responsibilityNotice).toMatch(/^I text people on my own responsibility/);
    expect(responsibilityNotice).toContain("did not agree to it");
    expect(responsibilityNotice).toContain("can block the service number or the account");
    expect(reasonText("no_consent")).toContain("did not agree");
    expect(reasonText("declined")).toContain("Only their own new agreement in writing");
    expect(message(new ApiFailure(409, "sms_responsibility_off"))).toContain("An admin");
  });

  it("names the user in what another person reads, and never DayByDay", () => {
    const english = participantNotice(" Dana Rivers ", "en");
    expect(english).toMatch(/^I agree that Dana Rivers texts me about our appointments/);
    expect(english).toContain("STOP");
    const french = participantNotice("Dana Rivers", "fr");
    expect(french).toMatch(/^J’accepte que Dana Rivers m’envoie des textos/);
    expect(french).toContain("ARRET");
    for (const words of [english, french]) expect(words).not.toContain("DayByDay");
    // The server refuses the same names.
    for (const name of ["Dana Rivers", " Dana  M. Rivers ", "Zoé Côté"])
      expect(isFullName(name)).toBe(true);
    for (const name of ["", "Dana", " Dana ", "Dana 2", "Dana -"])
      expect(isFullName(name)).toBe(false);
  });

  it("tells a company that only sends from a phone, and writes a number as a phone does", () => {
    for (const maskedNumber of ["+1 ••• ••• 0188", "••• ••• 4567", "••••"])
      expect(onlySends({ maskedNumber })).toBe(false);
    for (const maskedNumber of ["Parcel Co", "72345"])
      expect(onlySends({ maskedNumber })).toBe(true);
    expect(shownNumber("+16045550100")).toBe("+1 604-555-0100");
    expect(shownNumber("+442071234567")).toBe("+442071234567");
  });

  it("asks an account holder for each choice about their own phone on its own", () => {
    expect(personalNotice.map(({ id }) => id)).toEqual([
      "reminders",
      "commands",
      "forwarding",
      "previews",
    ]);
  });

  it("never claims that a message was read or arrived without a report", () => {
    expect(stateOf("delivered", "sms").detail).toContain("Nobody can tell whether it was read");
    expect(stateOf("sent", "sms").detail).toContain("Nothing says yet");
    expect(stateOf("unknown", "sms").detail).toContain("never sends it a second time");
    expect(stateOf("accepted", "email").detail).toContain("Nothing says yet whether it arrived");
  });

  it("shows a general sentence for a reason that it does not know", () => {
    expect(reasonText("opted_out")).toBe("This phone opted out by text.");
    expect(reasonText("<b>21610</b>")).toBe("Something keeps this back.");
    expect(reminderReason("quiet_hours")).not.toBe(reasonText("quiet_hours"));
    expect(message(new ApiFailure(409, "message_approval_changed"))).toContain("Nothing was sent");
    expect(message(new ApiFailure(422, "sms_number_invalid"))).toContain("Canadian mobile number");
  });

  it("says why a text did nothing, also when OpenAI could not read it", async () => {
    const general = reasonText("not a reason");
    for (const code of ["unclear", "several", "nothing_waits", "closed", "reading_limit", "file"])
      expect(reasonText(code)).not.toBe(general);
    // The same for a text that OpenAI could put into the planner, and for whoever wrote it.
    for (const code of ["nothing_to_add", "task_limit", "event_limit", "list_full"])
      expect(reasonText(code)).not.toBe(general);
    expect(reasonText("person_blocked")).toBe("You blocked this person.");
    expect(reasonText("sends_only")).toBe("This sender takes no answers.");
    expect(reasonText("openai_quota")).toMatch(/^It was not understood\. The OpenAI account/);
    expect(reasonText("openai_new_problem")).toMatch(/^It was not understood\. /);
    // Every kind of message that the server keeps has a name of its own.
    const entity = await source(
      "dotnet/DayByDay.Messages.Common.Persistence/Entities/MessageEntry.cs",
    );
    const block = entity.slice(entity.indexOf("string Reminder"), entity.indexOf("string Created"));
    const kinds = [...block.matchAll(/string \w+ = "(\w+)"/g)].map(([, kind]) => kind);
    expect(kinds).toHaveLength(16);
    expect(new Set(kinds.map(kindText)).size).toBe(kinds.length);
  });

  it("writes how long before a reminder comes and keeps an unusual choice", () => {
    expect([0, 1, 15, 60, 120, 1440, 10_080].map(leadText)).toEqual([
      "At the time",
      "1 minute before",
      "15 minutes before",
      "1 hour before",
      "2 hours before",
      "1 day before",
      "7 days before",
    ]);
    expect(leadChoices(60)).not.toContain(45);
    expect(leadChoices(45).slice(3, 6)).toEqual([30, 45, 60]);
  });
});

describe("where text messages show", () => {
  it("offers the page only where the installation has text messages", () => {
    expect(visiblePages(false, false)).not.toContain("messages");
    expect(visiblePages(true, false)).not.toContain("messages");
    expect(visiblePages(false, true)).toContain("messages");
    expect(visiblePages(false, true)).not.toContain("admin");
  });

  it("names everything that a conversation is about, the task or event with which it began first", () => {
    const link = (itemKind: string, title: string) => ({
      ...{ itemKind, itemId: "lunch", title, startUtc: null, date: null },
    });
    const thread = {
      ...link("event", "Lunch"),
      kind: "guest",
      participant: "Sam Guest",
      links: [link("task", "")],
    } as MessageThreadSummary;
    // A task and an event can have the same ID, and they are two.
    expect(itemsOf(thread).map(itemKey)).toEqual(["event:lunch", "task:lunch"]);
    expect(itemsOf(thread).map(itemTitle)).toEqual(["Lunch", "Untitled task"]);
    expect(personOf(thread)).toBe("Sam Guest");
    expect(personOf({ ...thread, participant: null })).toBe("Removed person");
    expect(personOf({ ...thread, kind: "personal", participant: null })).toBe("Your phone");

    // Somebody wrote about none of them, and what was linked later is all that there is.
    const free = { ...thread, itemKind: null, itemId: null, title: null, itemRemoved: false };
    expect(firstOf(free)).toBeUndefined();
    expect(itemsOf(free).map(itemKey)).toEqual(["task:lunch"]);
    expect(itemsOf({ ...free, links: [] })).toEqual([]);
    expect(personOf({ ...free, participant: "+1 514-555-0129" })).toBe("+1 514-555-0129");
    expect(personOf({ ...free, kind: "personal", participant: null })).toBe("Your notes");
  });

  it("links a conversation and its activity to the exact task or event", () => {
    expect(itemRef("task", "row")).toEqual({ kind: "task", listId: "@default", id: "row" });
    expect(itemRef("event", "lunch")).toEqual({ kind: "event", id: "lunch" });
    const target = targetOf({ kind: "task", listId: "demo", id: "row" });
    expect(activityRecord({ action: "sms_send", target })).toEqual({
      kind: "task",
      listId: "demo",
      id: "row",
    });
    expect(activityRecord({ action: "messages_link", target })).toEqual({
      kind: "task",
      listId: "demo",
      id: "row",
    });
    // Settings and people belong to no record.
    expect(activityRecord({ action: "sms_consent_record", target: "sms" })).toBeUndefined();
  });

  it("leaves every permission about text messages to the user", () => {
    const sms = [...permissions.keys()].filter((scope) => scope.startsWith("messages:sms:"));
    expect(sms).toEqual(["messages:sms:read", "messages:sms:write", "messages:sms:send"]);
    for (const scope of sms) expect(manual.has(scope)).toBe(true);
    expect(listed([])).toBe("");
    expect(listed(["a"])).toBe("a");
    expect(listed(["a", "b", "c"])).toBe("a, b and c");
  });
});

describe("requests about text messages", () => {
  afterEach(() => vi.unstubAllGlobals());
  const session = { providers: [], email: "sam@example.invalid", csrf: "unit-test" };

  it("keeps names and words out of the address and sends only what was approved", async () => {
    const fetch = vi.fn(async (url: string) =>
      Response.json(url.includes("reply") ? { state: "pending" } : { items: [], hasMore: false }),
    );
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    const { signal } = new AbortController();
    await api.messageThreads({ search: "Zoé & 3 pm?", unread: true, offset: 0, limit: 25 }, signal);
    const [address, options] = fetch.mock.calls[0] as unknown as [string, RequestInit];
    expect(address).toBe("/api/messages/threads?unread=true&offset=0&limit=25");
    expect(options.headers).toMatchObject({ "DayByDay-Search": "Zo%C3%A9%20%26%203%20pm%3F" });

    await api.replyMessageThread("a/b", "Yes", "approval-1");
    expect(fetch).toHaveBeenLastCalledWith(
      "/api/messages/threads/a%2Fb/reply",
      expect.objectContaining({
        method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF": session.csrf },
        body: JSON.stringify({ text: "Yes", approval: "approval-1", preview: false }),
      }),
    );
    await api.sendMessageDraft("draft", "approval-2");
    expect(fetch).toHaveBeenLastCalledWith(
      "/api/messages/drafts/draft/send",
      expect.objectContaining({ body: JSON.stringify({ approval: "approval-2" }) }),
    );
  });

  it("names the conversation, the kind and the record in the address of a link", async () => {
    const fetch = vi.fn(async () => Response.json(true));
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    await api.linkMessageThread("a/b", "task", "c/d", false);
    expect(fetch).toHaveBeenLastCalledWith(
      "/api/messages/threads/a%2Fb/items/task/c%2Fd",
      expect.objectContaining({ method: "PUT", body: JSON.stringify({ linked: false }) }),
    );
    // What can be linked is searched in tasks and events alone, and the server wants each type on its own.
    const { signal } = new AbortController();
    const only = { types: ["tasks", "events"], from: "2026-10-16" } as const;
    await api.search("walk", "UTC", signal, only);
    expect(fetch).toHaveBeenLastCalledWith(
      "/api/overview/search?query=walk&zone=UTC&limit=25&types=tasks&types=events&from=2026-10-16",
      expect.objectContaining({ method: "GET" }),
    );
    await api.blockMessagePerson("a/b", true);
    expect(fetch).toHaveBeenLastCalledWith(
      "/api/messages/people/a%2Fb/block",
      expect.objectContaining({ method: "POST", body: JSON.stringify({ blocked: true }) }),
    );
    await api.decideMessageSuggestion("a/b", true, "version-1");
    expect(fetch).toHaveBeenLastCalledWith(
      "/api/messages/a%2Fb/suggestion",
      expect.objectContaining({
        method: "POST",
        body: JSON.stringify({ apply: true, version: "version-1" }),
      }),
    );
    expect(message(new ApiFailure(409, "message_suggestion_closed"))).toContain("already decided");
    expect(message(new ApiFailure(409, "message_link_limit"))).toContain(
      "20 more tasks and events",
    );
    expect(message(new ApiFailure(409, "message_first_record"))).toContain("began with this");
  });
});

describe("the demo of text messages", () => {
  const request = (path: string, method = "GET", body?: unknown) =>
    new Request(new URL("/api/messages" + path, "http://127.0.0.1:5173"), {
      method,
      body: JSON.stringify(body),
    });

  it("answers like a host without text messages unless a test asks for them", async () => {
    const off = createDemo("2026-12-17");
    expect(await (await off(request("/sms"))).json()).toMatchObject({
      mode: "disabled",
      problem: "disabled",
      participants: [],
    });
    expect((await off(request("/sms/phone", "DELETE"))).status).toBe(409);
  });

  it("refuses an approval of other words and counts only linked conversations awaiting attention", async () => {
    const demo = createDemo("2026-12-17", { messages: true });
    const status = await (await demo(request(""))).json();
    expect(status).toMatchObject({
      sms: { mode: "simulation" },
      unread: 3,
      needsReview: 3,
      waiting: 2,
    });
    const { items } = await (await demo(request("/threads"))).json();
    const [thread] = items;
    // The list shows what the other person said, and not the notice about it.
    expect(thread).toMatchObject({ participant: "Sam Guest", lastState: "received" });
    const shown = await (
      await demo(request("/preview", "POST", { sms: { threadId: thread.id, text: "Yes" } }))
    ).json();
    const reply = (text: string) =>
      demo(request(`/threads/${thread.id}/reply`, "POST", { text, approval: shown.sms.approval }));
    expect((await reply("Yes, and bring the money")).status).toBe(409);
    expect((await reply("Yes")).ok).toBe(true);
  });

  it("links a conversation as often as somebody asks and sends nothing", async () => {
    const demo = createDemo("2026-12-17", { messages: true });
    const [first, own] = (await (await demo(request("/threads"))).json()).items;
    const link = (id: string, item: string, linked: boolean) =>
      demo(request(`/threads/${id}/items/${item}`, "PUT", { linked }));
    const about = async (item: string) => {
      const [itemKind, itemId] = item.split("/");
      const filter = new URLSearchParams({ itemKind, itemId });
      return (await (await demo(request("/threads?" + filter))).json()).total;
    };
    for (const linked of [true, true])
      expect((await link(first.id, "event/walk", linked)).ok).toBe(true);
    expect(await about("event/walk")).toBe(1);
    expect(await about("task/walk")).toBe(0);
    for (const linked of [false, false]) await link(first.id, "event/walk", linked);
    expect(await about("event/walk")).toBe(0);
    // The record with which it began stays, and nobody else is in the reminders to the user's own phone.
    expect((await link(first.id, "event/sketch", true)).ok).toBe(true);
    expect((await link(first.id, "event/sketch", false)).status).toBe(409);
    expect((await link(own.id, "event/walk", true)).status).toBe(409);
    expect((await link(first.id, "event/nothing", true)).status).toBe(404);
    const { items } = await (await demo(request("/threads"))).json();
    expect(items[0].lastText).toBe(first.lastText);
  });

  it("knows a number that was typed before and keeps the name that it has", async () => {
    const demo = createDemo("2026-12-17", { messages: true });
    const draft = (person: object) =>
      demo(
        request("/drafts", "POST", {
          sms: {
            itemKind: "event",
            itemId: "sketch",
            text: "Is it still on?",
            ...person,
          },
        }),
      );
    async function participant(response: Response) {
      const { threadId } = await response.json();
      return (await (await demo(request("/threads/" + threadId))).json()).thread
        .participantId as string;
    }
    const write = async (number: string, name: string | null) =>
      participant(await draft({ number, name }));
    const id = await write("604 555 0188", null);
    expect(await write("+16045550188", "Kim Example")).toBe(id);
    expect(await write("(604) 555-0188", "Somebody")).toBe(id);
    expect(await participant(await draft({ participantId: id }))).toBe(id);
    expect((await draft({ number: "604 555 2368" })).status).toBe(422);
    expect((await draft({})).status).toBe(404);
    const { participants } = await (await demo(request("/sms"))).json();
    expect(participants).toHaveLength(5);
    expect(participants.at(-1)).toMatchObject({ id, label: "Kim Example", responsible: false });
  });

  it("keeps the text of anybody, and changes a record only after a yes to what it is now", async () => {
    const demo = createDemo("2026-12-17", { messages: true });
    const text = (body: object) => demo(request("/sms/simulation/inbound", "POST", body));
    const threads = async () => (await (await demo(request("/threads"))).json()).items;
    await text({ number: "514 555 0129", text: "Are you open today?" });
    await text({ number: "514 555 0129", text: "Hello?" });
    const wrote = (await threads()).find(
      (row: MessageThreadSummary) => row.participant === "+1 514-555-0129",
    );
    expect(wrote).toMatchObject({ itemKind: null, title: null, unread: 2, needsReview: false });
    // Nothing of a blocked person is kept, and nothing of a stranger who only wants no texts.
    await demo(request(`/people/${wrote.participantId}/block`, "POST", { blocked: true }));
    await text({ number: "514 555 0129", text: "Still there?" });
    await text({ number: "514 555 0128", text: "STOP" });
    expect(await threads()).toHaveLength(5);

    const parcel = "/threads/00000000-0000-4000-8000-0000000000b4";
    const suggestion = async () => (await (await demo(request(parcel))).json()).messages[0];
    const { id, effect } = await suggestion();
    expect(effect).toMatchObject({ outcome: "suggested", title: "Art supply delivery" });
    const decide = (apply: boolean, version: string) =>
      demo(request(`/${id}/suggestion`, "POST", { apply, version }));
    expect((await decide(true, "an earlier version")).status).toBe(409);
    expect((await decide(true, effect.change.version)).ok).toBe(true);
    const done = (await suggestion()).effect;
    expect(done).toMatchObject({ outcome: "applied", change: null });
    expect(done.startUtc).toBe(effect.change.startUtc);
    expect((await decide(false, effect.change.version)).status).toBe(409);
  });
});
