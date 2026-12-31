import type {
  Message,
  MessageEffect,
  MessageNotification,
  MessageRecord,
  MessageStatus,
  MessageThreadSummary,
  Schema,
} from "../src/shared/types/contracts";
import { demoAi } from "./message-ai";
import {
  demoClock,
  effect,
  isAbout,
  outcome,
  refuse,
  sameItem,
  suggested,
  type Channel,
  type Conversation,
  type Finding,
  type Item,
  type Link,
  type Planner,
  type Room,
} from "./message-data";
import { demoEmail } from "./message-email";
import { googleId, sampleEmails, sampleTexts } from "./message-samples";
import { demoSms, phoneId } from "./message-sms";

const second = "studio@example.invalid";
const facts = ({ title, startUtc = null, date = null }: Item) => ({ title, startUtc, date });
const without = <T>(rows: T[], gone: T) => rows.splice(rows.indexOf(gone), 1);

// Email and text messages in one place, in memory and with the rules that the pages depend on. Each channel decides what
// is its own, and what both share is here, as on the server.
export function demoMessages(
  today: string,
  planner: Planner,
  record: Room["record"],
  own: string,
  {
    messages: texts,
    email,
    host,
  }: { messages: boolean; email: boolean; host: { mode: string; stopped: boolean } },
) {
  const clock = demoClock(today);
  const { at, now } = clock;
  const sampled = texts ? sampleTexts(today, clock) : { conversations: [], reviews: [] };
  const written = email
    ? sampleEmails(today, clock, own, second)
    : { conversations: [], waiting: {} };
  const conversations = [...sampled.conversations, ...written.conversations];
  const linked = (row: Conversation) => !!row.itemId || row.links.length > 0;
  let unlinkedKeepDays = 7;
  const { reviews } = sampled;
  const ai = demoAi(now, () =>
    [...mail.accounts(), ...sms.accounts()].map(({ account, connected, keptUtc }) => ({
      ...{ channel: account.channel, accountId: account.id, provider: account.provider, connected },
      ...{ account: account.label, kept: account.channel === "sms" || !!keptUtc },
      commands: account.channel !== "sms" || !!sms.phone()?.commands,
    })),
  );
  const room: Room = { ...clock, conversations, reviews, planner, record, ai, sort };
  const sms = demoSms(room, texts, host);
  const mail = demoEmail(room, email, { own, second, waiting: written.waiting });
  const allowed = { allowedUtc: at(-3, "17:00") };
  const chosen = { sorting: true, linking: true, suggestions: true };
  if (texts)
    ai.start(phoneId, {
      ...{ ...allowed, ...chosen, creation: "automatic" },
      ...{ replies: true, matching: true, confirmations: true, actions: true, relay: true },
    });
  if (email) ai.start(googleId, { ...allowed, ...chosen, creation: "review" });

  const channelOf = (row: { channel: string }): Channel => (row.channel === "sms" ? sms : mail);
  const thread = (id?: string | null) => conversations.find((row) => row.id === id);
  const holder = (id: string) =>
    conversations.find(({ messages }) => messages.some((item) => item.id === id));
  const messageOf = (id: string) =>
    [...conversations.flatMap(({ messages }) => messages), ...reviews].find(
      (item) => item.id === id,
    );
  const people = () => [...mail.people(), ...sms.people()];

  const notice = (patch: Partial<MessageNotification>): MessageNotification => ({
    ...{ id: crypto.randomUUID(), messageId: null, threadId: null, channel: "email" },
    ...{ kind: "record", itemKind: null, itemId: null, listId: null, title: null },
    ...{ createdUtc: now(), read: false },
    ...patch,
  });
  const notifications = [
    notice({
      ...{ itemKind: "event", itemId: "delivery", title: "Art supply delivery" },
      createdUtc: today + "T16:00:00Z",
    }),
    notice({
      ...{ itemKind: "task", itemId: "weekend", listId: "demo", title: "Plan the weekend" },
      ...{ createdUtc: today + "T15:30:00Z", read: true },
    }),
  ];
  function tell(row: Conversation, item: Message, patch: Partial<MessageNotification>) {
    if (!linked(row) || ai.value(row.accountId, "notices") === "off") return;
    notifications.unshift(
      notice({ messageId: item.id, threadId: row.id, channel: row.channel, ...patch }),
    );
  }

  // The planner's part of a message that arrived, for both channels. What OpenAI would find in it is given.
  async function sort(row: Conversation, item: Message, found: Finding | null) {
    const time = now();
    const { accountId, channel } = row;
    const end = (status: string, actor: string, more: { reason?: string } & Partial<Link> = {}) =>
      void item.outcomes.push(outcome("sorting", status, actor, time, more));
    // A choice that is off is told as such, and every other thing in the way with its own reason.
    const held = (operation: string) =>
      ai.is(accountId, operation) ? null : (ai.why(accountId, operation) ?? operation + "_off");
    const before = held("sorting");
    if (before) return end("skipped", "rule", { reason: before });
    ai.ask("sorting", channel);
    if (!found) return end("ignored", "ai", { reason: "nothing_to_add" });
    if ("item" in found) {
      const reason = held("suggestions");
      if (reason) return end("skipped", "ai", { reason, ...found.item });
      item.effect = suggested(found.item, found.change);
      item.needsReview = row.needsReview = true;
      if (!isAbout(row, found.item)) row.links = [...row.links, found.item];
      tell(row, item, { kind: "decision", ...found.item });
      return end("suggested", "ai", found.item);
    }
    const reason = held("creation");
    if (reason) return end("skipped", "ai", { reason });
    const { itemKind } = found;
    if (ai.value(accountId, "creation") === "review") {
      const offer = {
        ...{ notes: "", startUtc: null, endUtc: null, date: null, location: null },
        ...{ zone: "America/Vancouver", ...found.offer },
      };
      const { title, startUtc, endUtc, date, location } = offer;
      item.effect = effect("offered", {
        ...{ itemKind, title, startUtc, endUtc, date, location, offer },
      });
      item.needsReview = row.needsReview = true;
      tell(row, item, { kind: "decision", itemKind, title });
      return end("offered", "ai", { itemKind });
    }
    const added = { itemKind, itemId: await planner.add(itemKind, found.offer) };
    item.effect = effect("created", added);
    row.links = [...row.links, added];
    tell(row, item, { ...added, listId: "demo", title: found.offer.title });
    end("created", "ai", added);
  }

  async function summary(row: Conversation): Promise<MessageThreadSummary> {
    const { messages, links, ...rest } = row;
    const last =
      messages.findLast(({ leg }) => leg === "participant") ??
      messages.findLast(({ kind }) => kind !== "result");
    const first = row.itemKind ? { itemKind: row.itemKind, itemId: row.itemId! } : undefined;
    const item = first && (await planner.find(first.itemKind, first.itemId));
    const isEmail = row.channel === "email";
    const linked = await Promise.all(
      (isEmail && first && item ? [first, ...links] : links).map(async (link) => {
        const known = await planner.find(link.itemKind, link.itemId);
        return known ? [{ ...link, ...facts(known) }] : [];
      }),
    );
    const known = people().filter(({ id }) => row.people.includes(id));
    const { accountId, ...shown } = rest;
    const account = [...mail.accounts(), ...sms.accounts()].find(
      ({ account }) => account.id === accountId,
    );
    const sent = messages.find(
      (one) => one.leg === "participant" && one.direction === "out" && one.state !== "draft",
    );
    return {
      ...shown,
      ...{ account: account?.account ?? null, date: null, ...(item && facts(item)) },
      title: isEmail ? row.title : (item?.title ?? row.title),
      ...{ itemRemoved: !!first && !item, links: linked.flat() },
      ...{ participantId: known[0]?.id ?? null, people: known },
      participant: known[0]?.name ?? last?.email?.from.replace(/\s*<.+>/, "") ?? null,
      // Whoever wrote first needs no introduction.
      introducedUtc: (row.itemKind ? sent : messages[0])?.createdUtc ?? null,
      lastText: last?.text ?? null,
      lastState: last?.state ?? null,
      lastUtc: last?.createdUtc ?? row.updatedUtc,
    };
  }
  // A message with what became of it in the planner, as the record is now.
  async function present(row: Conversation, item: Message): Promise<Message> {
    const shown = { ...item, participant: people().find(({ id }) => id === row.people[0])?.name };
    const { itemKind, itemId, change } = item.effect ?? {};
    if (!item.effect || !itemKind || !itemId)
      return { ...shown, participant: shown.participant ?? item.participant };
    const found = await planner.find(itemKind, itemId);
    const current: Partial<MessageEffect> = {
      title: found?.title ?? null,
      ...{ startUtc: found?.startUtc ?? null, endUtc: found?.endUtc ?? null },
      ...{ date: found?.date ?? null, location: (change && found?.location) || null },
      change: found && change ? { ...change, version: found.etag ?? "" } : null,
    };
    return {
      ...shown,
      participant: shown.participant ?? item.participant,
      effect: { ...item.effect, ...current },
    };
  }

  const page = <T>(rows: T[], url: URL) => {
    const offset = Number(url.searchParams.get("offset") ?? 0);
    const limit = Number(url.searchParams.get("limit") ?? 20);
    return Response.json({
      items: rows.slice(offset, offset + limit),
      hasMore: offset + limit < rows.length,
      total: rows.length,
    });
  };

  const isDraft = ({ state }: Message) => state === "draft";
  const all = () => conversations.flatMap(({ messages }) => messages);
  const status = (): MessageStatus => ({
    accounts: [...mail.accounts(), ...sms.accounts()],
    channels: ["email", "sms"],
    unread: conversations.reduce((sum, row) => sum + row.unread, 0),
    needsReview: conversations.filter((row) => row.needsReview).length + reviews.length,
    waiting: conversations.filter((row) => linked(row) && (row.needsReview || row.unread > 0))
      .length,
    drafts: all().filter(isDraft).length,
    ...{ keepDays: 180, unlinkedKeepDays, keepingNotice: "2026-12-31" },
    email: {
      ...{ recipients: 50, subjectCharacters: 250, bodyCharacters: 16_000 },
      ...{ files: 10, fileBytes: 10_485_760 },
    },
    sms: sms.status(),
    hasHistory: conversations.length + reviews.length > 0,
  });

  // Puts one more task or event next to the first one of a conversation, or takes it away.
  async function connect(request: Request, row: Conversation, item: Link) {
    const { linked }: Schema["MessageLinkRequestDto"] = await request.json();
    if (linked && !(await planner.find(item.itemKind, item.itemId)))
      return refuse("message_record_missing", 404);
    if (row.kind !== "guest" && row.itemKind) return refuse("message_own_thread");
    if (sameItem(row, item)) return linked ? Response.json(true) : refuse("message_first_record");
    if (isAbout(row, item) === linked) return Response.json(true);
    if (linked && row.links.length >= 20) return refuse("message_link_limit");
    row.links = linked ? [...row.links, item] : row.links.filter((link) => !sameItem(link, item));
    record(
      "messages_link",
      item.itemKind === "task" ? `list=demo task=${item.itemId}` : `primary event=${item.itemId}`,
      { Conversation: linked ? "Not linked" : "Linked" },
      { Conversation: linked ? "Linked" : "Not linked" },
    );
    return Response.json(true);
  }

  async function list(request: Request, url: URL) {
    const words = decodeURIComponent(request.headers.get("DayByDay-Search") ?? "").toLowerCase();
    const wanted = (name: string) => url.searchParams.get(name);
    const item = { itemKind: wanted("itemKind") ?? "", itemId: wanted("itemId") ?? "" };
    const same = (name: string, ...values: string[]) =>
      !wanted(name) || values.includes(wanted(name)!);
    const rows = conversations.filter(
      (row) =>
        (!item.itemId || isAbout(row, item)) &&
        (wanted("linkedOnly") !== "true" || linked(row)) &&
        same("channel", row.channel) &&
        same("accountId", row.accountId) &&
        same("kind", row.kind) &&
        same("state", row.state) &&
        same("participantId", ...row.people) &&
        (wanted("unread") !== "true" || row.unread > 0) &&
        (wanted("needsReview") !== "true" || row.needsReview),
    );
    const found = (await Promise.all(rows.map(summary))).filter((row) =>
      [row.title, row.participant, row.lastText]
        .concat(row.links.map(({ title }) => title))
        .concat(row.people.map(({ name, address }) => name + " " + address))
        .some((text) => text?.toLowerCase().includes(words)),
    );
    return page(
      found.sort((a, b) => b.updatedUtc.localeCompare(a.updatedUtc)),
      url,
    );
  }

  async function talk(request: Request, [id, part, itemKind, itemId]: string[], url: URL) {
    if (!id) return list(request, url);
    const row = thread(id);
    if (!row) return refuse("message_thread_missing", 404);
    if (part === "items") return connect(request, row, { itemKind, itemId });
    if (part === "reply") return channelOf(row).reply(row, await request.json());
    if (request.method === "DELETE") {
      if (row.channel === "sms") return refuse("message_unsupported");
      without(conversations, row);
      return Response.json(true);
    }
    if (request.method === "PATCH") {
      const change: Schema["MessageThreadChangeRequestDto"] = await request.json();
      if (change.read) row.unread = 0;
      if (change.reviewed) {
        row.needsReview = false;
        for (const item of row.messages) item.needsReview = false;
      }
      if (change.closed != null) row.state = change.closed ? "closed" : "open";
      return Response.json(true);
    }
    return Response.json({
      thread: await summary(row),
      messages: await Promise.all(row.messages.map((item) => present(row, item))),
      hasEarlier: false,
      number: channelOf(row).number(row),
      problem: channelOf(row).problem(row),
      expiresUtc: at(180, "16:00"),
    } satisfies Schema["MessageThreadDto"]);
  }

  const nameOf = (row: Conversation) => people().find(({ id }) => id === row.people[0])?.name;
  async function write(request: Request, [id, action]: string[], url: URL) {
    if (!id && request.method === "POST") {
      const body: Schema["MessageDraftRequestDto"] = await request.json();
      return (body.sms ? sms : mail).create(body);
    }
    if (!id)
      return page(
        conversations
          .flatMap((row) =>
            row.messages.filter(isDraft).map((item): Schema["MessageDraftSummaryDto"] => ({
              ...{ id: item.id, threadId: row.id, channel: row.channel },
              account:
                status().accounts.find(({ account }) => account.id === row.accountId)?.account ??
                null,
              ...{ subject: item.email?.subject ?? null, recipient: nameOf(row) ?? null },
              ...{ text: item.text, needsReview: false, version: item.version },
              updatedUtc: item.createdUtc,
            })),
          )
          .sort((a, b) => b.updatedUtc.localeCompare(a.updatedUtc)),
        url,
      );
    const row = holder(id);
    const saved = row?.messages.find((item) => item.id === id);
    if (!row || !saved || !isDraft(saved)) return refuse("message_draft_missing", 404);
    if (action === "send") {
      const { approval }: Schema["MessageSendRequestDto"] = await request.json();
      return channelOf(row).release(row, saved, approval);
    }
    if (request.method === "PUT") return channelOf(row).update(row, saved, await request.json());
    if (request.method === "DELETE") {
      without(row.messages, saved);
      // A conversation that never had another message goes with its draft.
      if (!row.messages.length) without(conversations, row);
      return Response.json(true);
    }
    return Response.json({
      ...{ id, threadId: row.id, version: saved.version, updatedUtc: saved.createdUtc },
      ...channelOf(row).draft(row, saved),
    } satisfies Schema["MessageDraftDto"]);
  }

  async function person(request: Request, [id, part]: string[]) {
    if (id === "blocked") return Response.json(people().filter(({ blocked }) => blocked));
    if (part !== "block") return sms.person(request, id);
    const { blocked }: Schema["MessageBlockRequestDto"] = await request.json();
    if (![sms, mail].some((channel) => channel.block(id, blocked)))
      return refuse("message_participant_missing", 404);
    if (blocked)
      for (const row of conversations.filter((one) => one.people.includes(id)))
        Object.assign(row, { state: "closed", unread: 0, needsReview: false });
    return Response.json(true);
  }

  // The yes or no of the user to what a message would add or change.
  async function decide(request: Request, row: Conversation, item: Message) {
    const { apply, version }: Schema["MessageSuggestionRequestDto"] = await request.json();
    const waits = (await present(row, item)).effect;
    if (waits?.outcome !== "suggested" && waits?.outcome !== "offered")
      return refuse("message_suggestion_closed");
    let about: Partial<Link> = {};
    if (waits.offer) {
      const itemKind = waits.itemKind!;
      if (apply) about = { itemKind, itemId: await planner.add(itemKind, waits.offer) };
    } else {
      about = { itemKind: waits.itemKind!, itemId: waits.itemId! };
      if (apply && !waits.change) return refuse("message_record_missing", 404);
      if (apply && version !== waits.change!.version) return refuse("revision_conflict");
      if (apply) await planner.change(waits.itemKind!, waits.itemId!, waits.change!);
    }
    if (about.itemId && !isAbout(row, about as Link)) row.links = [...row.links, about as Link];
    item.effect = effect(apply ? "applied" : "dismissed", about);
    item.outcomes.push(outcome("review", apply ? "applied" : "dismissed", "user", now(), about));
    item.needsReview = false;
    row.needsReview = row.messages.some(({ needsReview }) => needsReview);
    return Response.json(true);
  }

  function delivery(item: Message) {
    const done = item.state === "delivered" ? 3 : item.channel === "email" ? 1 : 2;
    const steps = ["accepted", "sent", "delivered"].slice(0, done);
    return Response.json({
      ...{ messageId: item.id, state: item.state, reason: item.reason },
      maskedDestination:
        item.channel === "email"
          ? (item.email?.to[0] ?? null)
          : item.leg === "owner"
            ? (sms.phone()?.maskedNumber ?? null)
            : "+1 ••• ••• 0120",
      ...{ notBeforeUtc: item.createdUtc, expiresUtc: at(1, "16:00") },
      attempts:
        item.state === "pending"
          ? []
          : [
              {
                ...{ state: item.state, errorCode: null, conflicted: false },
                createdUtc: item.createdUtc,
                transitions: steps.map((step, index) => ({
                  ...{ status: step, source: index ? "callback" : "request", errorCode: null },
                  timeUtc: item.createdUtc,
                })),
              },
            ],
    } satisfies Schema["MessageDeliveryDto"]);
  }

  async function single(request: Request, [id, action, file]: string[]) {
    const item = messageOf(id);
    const row = thread(item?.threadId);
    if (!item) return refuse("message_missing", 404);
    if (action === "review") {
      if (reviews.includes(item)) without(reviews, item);
      item.needsReview = false;
      return Response.json(true);
    }
    if (action === "delivery") return delivery(item);
    if (!row) return refuse("message_missing", 404);
    switch (action) {
      case undefined:
        return Response.json(await present(row, item));
      case "suggestion":
        return decide(request, row, item);
      case "reply":
        return channelOf(row).reply(row, await request.json(), item);
      case "forward":
        return mail.forward(row, item, await request.json());
      case "mailbox":
        return mail.change(row, item, await request.json());
      case "files": {
        const known = item.email?.files.find((one) => one.id === file);
        return known
          ? Response.json({
              ...{ fileName: known.fileName, contentType: known.contentType, size: known.size },
              ...{ text: null, base64: btoa("Sample ticket\n") },
            } satisfies Schema["EmailAttachmentContentDto"])
          : refuse("email_file_missing", 404);
      }
    }
    return Response.json({}, { status: 501 });
  }

  type Reminder = { lead: number | null; accountId: string | null };
  const reminders = new Map<string, Reminder>(
    texts ? [["task:weekend:sms", { lead: null, accountId: null }]] : [],
  );
  async function about(request: Request, [kind, id]: string[]) {
    const item = await planner.find(kind, id);
    if (!item) return refuse("message_record_missing", 404);
    const keyOf = (channel: string) => [kind, id, channel].join(":");
    if (request.method === "PUT") {
      const draft: Schema["MessageReminderRequestDto"] = await request.json();
      const { enabled, leadMinutes, accountId = null } = draft;
      const channel = draft.channel ?? "sms";
      if (enabled)
        reminders.set(keyOf(channel), { lead: Number(leadMinutes ?? NaN) || null, accountId });
      else reminders.delete(keyOf(channel));
      record(
        "messages_reminder_update",
        kind === "task" ? `list=demo task=${id}` : `primary event=${id}`,
        {},
        { Reminder: enabled ? "On" : "Off" },
      );
      return Response.json(true);
    }
    const start = item.startUtc ?? (item.date ? item.date + "T17:00:00Z" : null);
    const shared = item.completed ? "completed" : !start ? "no_time" : null;
    const phone = sms.phone();
    const shown = ["sms", "email"].flatMap((channel): MessageRecord["reminders"] => {
      const reminder = reminders.get(keyOf(channel));
      if (!reminder) return [];
      const lead = reminder.lead ?? (channel === "sms" ? Number(phone?.leadMinutes ?? 60) : 60);
      const due = start ? new Date(Date.parse(start) - lead * 60_000).toISOString() : null;
      return [
        {
          ...{ id: crypto.randomUUID(), channel, accountId: reminder.accountId },
          ...{ itemKind: kind, itemId: id, title: item.title, leadMinutes: lead },
          ...{ ownLead: reminder.lead !== null, dueUtc: due && due > now() ? due : null },
          ...{ snoozedUtc: null, lastState: null },
          reason: !start ? "no_time" : due! > now() ? null : "announced",
        },
      ];
    });
    return Response.json({
      ...{ itemKind: kind, itemId: id, title: item.title },
      ...{ startUtc: item.startUtc ?? null, date: item.date ?? null },
      problem: !phone ? "no_phone" : !phone.reminders ? "reminders_off" : shared,
      emailProblem: mail.accounts().length ? shared : "disconnected",
      reminders: shown,
    } satisfies MessageRecord);
  }

  // What came of the messages lately. Their arrival is not counted.
  function activity() {
    const counts = new Map<string, Schema["MessageActivityCountDto"]>();
    for (const row of conversations)
      for (const { stage, status: result, actor } of row.messages.flatMap((one) => one.outcomes)) {
        if (stage === "intake") continue;
        const { channel } = row;
        const accountId = channel === "sms" ? null : row.accountId;
        const key = [channel, accountId, stage, result, actor].join(" ");
        const known = counts.get(key);
        counts.set(key, {
          ...{ channel, accountId, stage, status: result, actor },
          count: Number(known?.count ?? 0) + 1,
        });
      }
    return Response.json({
      days: 7,
      counts: [...counts.values()],
      failures: email
        ? [
            {
              ...{ messageId: null, threadId: null, channel: "email", accountId: googleId },
              ...{ stage: "sorting", status: "failed", reason: "openai_timeout" },
              ...{ link: "https://mail.example.invalid/sample", timeUtc: at(-1, "18:05") },
            },
          ]
        : [],
    } satisfies Schema["MessageActivityDto"]);
  }

  // Everything that waits goes out and arrives at once.
  function run() {
    for (const item of all())
      if (item.state === "pending")
        Object.assign(item, { state: "delivered", acceptedUtc: now(), deliveredUtc: now() });
  }

  async function handle(request: Request): Promise<Response> {
    const url = new URL(request.url);
    const [area, ...parts] = url.pathname
      .split("/")
      .slice(3)
      .filter(Boolean)
      .map(decodeURIComponent);
    switch (area) {
      case undefined:
        return request.method === "POST"
          ? mail.compose(await request.json())
          : Response.json(status());
      case "threads":
        return talk(request, parts, url);
      case "drafts":
        return write(request, parts, url);
      case "people":
        return person(request, parts);
      case "records":
        return about(request, parts);
      case "reviews":
        return page(reviews, url);
      case "settings":
        if (parts[0] === "retention" && request.method === "PUT") {
          const { days, previousDays }: Schema["MessageRetentionRequestDto"] = await request.json();
          if (Number(previousDays) !== unlinkedKeepDays) return refuse("revision_conflict", 409);
          if (!Number.isInteger(days) || Number(days) < 1 || Number(days) > 180)
            return refuse("invalid_message", 422);
          unlinkedKeepDays = Number(days);
          return Response.json(true);
        }
        return parts[0] === "ai" ? ai.handle(request) : activity();
      case "mailboxes":
        return mail.handle(request, parts);
      case "sms": {
        const answer = await sms.handle(request, parts);
        // What the simulation sends arrives with it.
        if (parts[0] === "simulation") run();
        return answer;
      }
      case "preview": {
        const { sms: draft }: Schema["MessagePreviewRequestDto"] = await request.json();
        return draft
          ? Response.json({
              ...{ channel: "sms", sms: sms.sample(draft), email: null },
            } satisfies Schema["MessagePreviewResultDto"])
          : refuse("invalid_message", 422);
      }
      case "notifications": {
        if (request.method === "GET")
          return Response.json(
            notifications.filter(
              (item) =>
                item.kind === "record" ||
                conversations.some((row) => row.id === item.threadId && linked(row)),
            ),
          );
        const { ids }: Schema["MessageNotificationsReadRequestDto"] = await request.json();
        for (const item of notifications) if (ids.includes(item.id)) item.read = true;
        return Response.json(true);
      }
      case "run":
        run();
        return Response.json(true);
    }
    return single(request, [area, ...parts]);
  }

  return handle;
}
