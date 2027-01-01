import type {
  Message,
  MessageAccountStatus,
  Schema,
  SmsParticipant,
  SmsPhone,
  SmsPreview,
  SmsStatus,
} from "../src/shared/types/contracts";
import {
  isAbout,
  message,
  outcome,
  post,
  refuse,
  sameItem,
  type Channel,
  type Conversation,
  type Finding,
  type Room,
} from "./message-data";

export const simulatedCode = "246810";
export const sam = "00000000-0000-4000-8000-0000000000a1";
const lee = "00000000-0000-4000-8000-0000000000a2";
export const stranger = "00000000-0000-4000-8000-0000000000a3";
export const company = "00000000-0000-4000-8000-0000000000a4";
export const phoneId = "00000000-0000-4000-8000-0000000000e0";
const noticeVersion = "2026-12-29";
const serviceNumber = "+16045550100";

// The ten digits as a phone shows them, and as they stand where the whole number is not needed.
const shown = (digits: string) =>
  `+1 ${digits.slice(0, 3)}-${digits.slice(3, 6)}-${digits.slice(6)}`;
const masked = (digits: string) => "+1 ••• ••• " + digits.slice(-4);
type Words = { text: string; includeTitle: boolean };

// The rules about text messages that a page depends on, in memory. No message leaves the demo, as in the simulation of the
// server.
export function demoSms(room: Room, on: boolean, host: { mode: string; stopped: boolean }) {
  const { at, now, conversations, reviews, planner, ai } = room;
  const active = () => on && host.mode !== "disabled";

  let phone: (SmsPhone & { id: string }) | null = on
    ? {
        ...{ id: phoneId, maskedNumber: "+1 ••• ••• 0142", verifiedUtc: at(-3, "17:00") },
        ...{ zone: "America/Vancouver", quietFrom: "22:00", quietTo: "08:00" },
        ...{ leadMinutes: 60, dayTime: "09:00", senderName: "Dana Rivers" },
        ...{ reminders: true, commands: true, forwarding: true, previews: false },
        ...{ responsibleSinceUtc: null, paused: false, suppressed: false, version: 1 },
      }
    : null;
  let verification: (Schema["SmsVerificationDto"] & { number: string }) | null = null;
  const consent = (granted: boolean, method: string, evidence: string, obtainedUtc: string) =>
    ({
      ...{ id: crypto.randomUUID(), purpose: "appointments", granted, method, evidence },
      ...{ noticeVersion, obtainedUtc, recordedUtc: obtainedUtc },
    }) satisfies Schema["SmsConsentDto"];
  const consents = new Map([
    [sam, [consent(true, "form", "Workshop form, folder 12", at(-10, "18:00"))]],
  ]);
  // The ten digits of a number, or the name that a company writes under.
  const senders = new Map<string, string>();
  const numberOf = (id?: string | null) => {
    const sender = senders.get(id ?? "") ?? "";
    return /^\d{10}$/.test(sender) ? shown(sender) : sender;
  };
  let participants: SmsParticipant[] = [];
  const refresh = () => {
    participants = participants.map((row) => {
      const latest = consents.get(row.id)?.[0] ?? null;
      const consented = !row.suppressed && !!latest?.granted;
      const declined = !consented && (row.suppressed || (!!latest && latest.method !== "web"));
      const responsible = !consented && !declined && !!phone?.responsibleSinceUtc;
      const label = row.name || numberOf(row.id);
      return { ...row, label, consent: latest, consented, declined, responsible };
    });
  };
  function join(sender: string, name = "", language = "en", id: string = crypto.randomUUID()) {
    senders.set(id, sender);
    participants.push({
      ...{ id, channel: "sms", name, language, label: "", version: 1 },
      maskedNumber: /^\d{10}$/.test(sender) ? masked(sender) : sender,
      ...{ consented: false, responsible: false, declined: false, suppressed: false },
      ...{ blocked: false, consent: null },
    });
    refresh();
    return participants.at(-1)!;
  }
  if (on) {
    join("6045550120", "Sam Guest", "en", sam);
    join("5145550121", "Lee Sample", "fr", lee);
    join("7785550163", "", "en", stranger);
    join("Parcel Co", "Parcel Co", "en", company);
  }
  const drafts = new Map<string, Words>();
  const texts = () => conversations.filter(({ channel }) => channel === "sms");
  const person = (row: Conversation) => participants.find(({ id }) => id === row.people[0]);
  // The first message that went to the person. Before that there is only a draft.
  const introduced = ({ messages }: Conversation) =>
    messages.find(
      (item) => item.leg === "participant" && item.direction === "out" && item.state !== "draft",
    );

  // How many messages went to a person since they last wrote.
  function unanswered({ id }: SmsParticipant) {
    const all = texts()
      .filter((row) => row.people.includes(id))
      .flatMap((row) => row.messages)
      .filter((item) => item.leg === "participant" && item.state !== "draft")
      .sort((a, b) => a.createdUtc.localeCompare(b.createdUtc));
    return all.length - 1 - all.findLastIndex((item) => item.direction === "in");
  }
  // Why a message to a person cannot go out. Whoever wrote first gets an answer in that conversation without a consent.
  function refusal(to: SmsParticipant, asked: boolean) {
    if (to.blocked) return "person_blocked";
    if (!numberOf(to.id).startsWith("+")) return "sends_only";
    if (to.consented) return null;
    if (to.suppressed) return "opted_out";
    if (to.declined) return "declined";
    if (!to.responsible && !asked) return "no_consent";
    return unanswered(to) >= 2 ? "unanswered" : null;
  }
  // The last two digits stand for the approval of this text, which another text does not have.
  function preview(text: string, maskedRecipient: string, problem: string | null): SmsPreview {
    const segments = text.length <= 160 ? 1 : Math.ceil(text.length / 153);
    return {
      ...{ text, maskedRecipient, characters: text.length, segments, encoding: "GSM-7" },
      ...{ currency: "USD", estimateMicros: segments * 17_000, problem },
      approval: String(text.length).padStart(32, "0"),
    };
  }
  function letter(row: Conversation, { text, includeTitle }: Words): SmsPreview {
    const to = person(row);
    const asked = !row.itemKind;
    const sent = asked || !!introduced(row);
    // Only the first message to a phone says how to stop.
    const stop = texts().some((known) => known.people[0] === row.people[0] && introduced(known))
      ? ""
      : " Reply STOP to opt out.";
    const words = text && ` ${text}${!stop || /[.!?:]$/.test(text) ? "" : "."}`;
    const title = includeTitle ? ` "${row.title}"` : "";
    const sender = phone?.senderName ?? "";
    const problem =
      (!sender.trim().includes(" ") ? "no_sender" : row.state === "closed" ? "closed" : null) ??
      (to ? refusal(to, asked) : null);
    // The words of the user stand alone until the person agreed to messages about appointments, and in an answer to
    // somebody who wrote about nothing in the planner.
    if (to && (asked || !to.consented)) {
      const about = !sent && title ? ` about${title}` : "";
      const whole = `${sender}${about}:${words}${stop}`;
      return preview(whole, to.maskedNumber, problem ?? (text ? null : "no_text"));
    }
    const note = text && ` ${text}${/[.!?:]$/.test(text) ? "" : "."}`;
    return preview(
      sent
        ? `${sender}:${words}${stop}`
        : `${sender}: your appointment${title}.${note} Reply CONFIRM, or write your question.${stop}`,
      to?.maskedNumber ?? "",
      problem,
    );
  }
  function send(row: Conversation, text: string): Schema["MessageSendResultDto"] {
    const { text: whole, segments, estimateMicros } = letter(row, { text, includeTitle: false });
    const sent = message({
      ...{ channel: "sms", threadId: row.id, state: "pending", text: whole, createdUtc: now() },
      ...{ segments, estimateMicros, acceptedUtc: null, deliveredUtc: null },
    });
    return post(row, sent);
  }

  // The person a draft is for: somebody from the list, or the one who has this number. A new number joins the list.
  function recipient(draft: Schema["SmsDraftRequestDto"]) {
    if (!draft.number)
      return (
        participants.find((row) => row.id === draft.participantId) ??
        refuse("message_participant_missing", 404)
      );
    const digits = draft.number.replace(/\D/g, "").slice(-10);
    if (!/^\d{3}55501\d\d$/.test(digits)) return refuse("sms_number_invalid", 422);
    if (masked(digits) === phone?.maskedNumber) return refuse("sms_own_number");
    const known = participants.find((row) => senders.get(row.id) === digits);
    if (!known) return join(digits, draft.name ?? "", draft.language ?? "en");
    known.name ||= draft.name ?? "";
    refresh();
    return known;
  }
  async function create({ sms: draft }: Schema["MessageDraftRequestDto"]) {
    if (!draft || !phone) return refuse("sms_phone_required");
    const { itemKind, itemId } = draft;
    const item = await planner.find(itemKind, itemId);
    if (!item) return refuse("message_record_missing", 404);
    const to = recipient(draft);
    if (to instanceof Response) return to;
    const open = texts()
      .filter((known) => known.people[0] === to.id && known.state === "open")
      .sort((a, b) => b.updatedUtc.localeCompare(a.updatedUtc));
    // It goes on in the one that began with the record, else in one that has begun and is linked to it.
    let row =
      open.find((known) => sameItem(known, { itemKind, itemId })) ??
      open.find((known) => introduced(known) && isAbout(known, { itemKind, itemId }));
    if (!row) {
      row = {
        ...empty(phone.id, to.id),
        ...{ itemKind, itemId, title: item.title, startUtc: item.startUtc ?? null },
      };
      conversations.unshift(row);
    }
    const saved = message({
      ...{ channel: "sms", threadId: row.id, state: "draft", text: draft.text ?? "" },
      ...{ createdUtc: now(), acceptedUtc: null, deliveredUtc: null },
    });
    row.messages.push(saved);
    const words = { text: draft.text ?? "", includeTitle: draft.includeTitle ?? false };
    drafts.set(saved.id, words);
    return Response.json(
      {
        ...{ id: saved.id, threadId: row.id, participantId: to.id, version: 1 },
        preview: { channel: "sms", sms: letter(row, words), email: null },
      } satisfies Schema["MessageDraftResultDto"],
      { status: 201 },
    );
  }

  const empty = (accountId: string, participantId?: string): Conversation => ({
    ...{ id: crypto.randomUUID(), channel: "sms", accountId },
    kind: participantId ? "guest" : "personal",
    ...{ title: null, itemKind: null, itemId: null, startUtc: null, links: [] },
    people: participantId ? [participantId] : [],
    ...{ state: "open", confirmedUtc: null, needsReview: false, unread: 0 },
    ...{ updatedUtc: now(), messages: [] },
  });
  // The conversation for a text about nothing that is known: with a person, or the notes of the user.
  function openFree(to?: SmsParticipant) {
    const known = texts().find(
      (row) => !row.itemKind && row.people[0] === to?.id && row.state === "open",
    );
    if (known) return known;
    const row = empty(phone?.id ?? phoneId, to?.id);
    conversations.unshift(row);
    return row;
  }

  // The words that end every message to a phone, from the user's own or from another person's.
  function optOut(to?: SmsParticipant) {
    if (to) {
      to.suppressed = true;
      consents.set(to.id, [consent(false, "reply", "", now()), ...(consents.get(to.id) ?? [])]);
    } else if (phone)
      phone = { ...phone, suppressed: true, reminders: false, commands: false, forwarding: false };
    refresh();
  }

  // OpenAI finds something to do in a text that starts with one of these words, and in no other one.
  function found(text: string): Finding | null {
    const words = text.match(/^\s*((?:buy|call|send|book|pay|bring)\b[^.!?\n]*)/i)?.[1].trim();
    return words
      ? { itemKind: "task", offer: { title: words[0].toUpperCase() + words.slice(1) } }
      : null;
  }

  // A small part of what the server understands: enough to see each kind of answer.
  async function arrive(draft: Schema["SmsSimulationRequestDto"]) {
    const { text } = draft;
    const digits = draft.number?.replace(/\D/g, "") ?? "";
    const sender = digits.length >= 10 ? digits.slice(-10) : draft.number?.trim();
    let from = participants.find(
      ({ id }) => id === draft.participantId || (sender && senders.get(id) === sender),
    );
    const word = text.match(/^\s*(done|snooze|confirm|stop|arret)\b/i)?.[1].toLowerCase();
    if (word === "stop" || word === "arret") return from || !sender ? optOut(from) : undefined;
    if (from?.blocked) return;
    if (sender) from ??= join(sender, /[a-z]/i.test(sender) ? sender : "");
    const open = texts()
      .filter((row) => row.state === "open")
      .sort((a, b) => b.updatedUtc.localeCompare(a.updatedUtc));
    const questions = open.filter((row) => row.itemKind && row.people.length && row.needsReview);
    const account = phone?.id ?? "";
    // The person answers the last conversation with them. The user answers a reminder with one of the words, and with
    // anything else the only person who waits, or it is a note.
    const row = from
      ? (open.find((known) => known.people[0] === from.id) ?? openFree(from))
      : word
        ? open.find((known) => known.kind === "personal" && known.itemKind)
        : questions.length === 1 && ai.is(account, "relay")
          ? questions[0]
          : ai.is(account, "sorting")
            ? openFree()
            : undefined;
    const asked = !word && !!row?.itemKind && ai.is(account, "replies");
    const kind = !row
      ? "unmatched"
      : from
        ? word === "confirm" && row.itemKind
          ? "confirm"
          : "answer"
        : row.kind === "guest"
          ? "reply"
          : (word ?? "note");
    const time = now();
    const arrived = message({
      ...{ channel: "sms", threadId: row?.id ?? null, direction: "in", source: "sms", kind, text },
      leg: from ? "participant" : "owner",
      participant: from?.label ?? null,
      ...{ reason: row ? null : "unclear", agent: asked ? "OpenAI" : null, needsReview: !row },
      createdUtc: time,
      outcomes: [
        outcome("intake", "saved", "rule", time),
        row
          ? outcome(
              "reply",
              kind === "reply"
                ? "passed"
                : kind === "confirm"
                  ? "confirmed"
                  : kind === "note"
                    ? "noted"
                    : "filed",
              asked ? "ai" : "rule",
              time,
            )
          : outcome("reply", "unclear", "rule", time, { reason: "unclear" }),
      ],
    });
    if (asked) ai.ask("replies", "sms");
    if (!row) return void reviews.unshift(arrived);
    // Whoever the user wrote to waits for an answer. Anybody else is only new.
    const expected = row.messages.some(
      ({ leg, direction }) => leg + direction === "participantout",
    );
    row.messages.push(arrived);
    row.updatedUtc = arrived.createdUtc;
    if (from) {
      row.unread++;
      if (kind === "confirm") row.confirmedUtc = arrived.createdUtc;
      else row.needsReview ||= expected;
    } else if (row.kind === "guest") {
      send(row, text);
      row.needsReview = false;
    }
    if (kind !== "answer" && kind !== "note") return;
    await room.sort(row, arrived, found(text));
    if (kind === "note") tell(row, arrived);
  }
  // The answer to a note says what came of it.
  function tell(row: Conversation, note: Message) {
    const added = note.effect?.outcome === "created";
    if (!added) {
      note.reason = note.outcomes.at(-1)?.reason ?? null;
      note.needsReview = row.needsReview = true;
    }
    if (!row.itemId && !row.links.length) return;
    const text = added
      ? "DayByDay: added: a task."
      : "DayByDay: your text changed nothing and went to nobody. Open DayByDay to see why.";
    row.messages.push(
      message({
        ...{ channel: "sms", threadId: row.id, leg: "owner", kind: "result", state: "pending" },
        ...{ text, createdUtc: now(), acceptedUtc: null, deliveredUtc: null },
      }),
    );
  }

  const status = (): SmsStatus => ({
    mode: on ? host.mode : "disabled",
    stopped: host.stopped,
    problem: active() ? (host.stopped ? "stopped" : null) : "disabled",
    noticeVersion,
    features: {
      ...{ reminders: active(), actions: active(), participants: active() },
      ...{ replies: active(), responsibility: active() },
    },
    serviceNumber: active()
      ? { number: serviceNumber, label: "Studio number", suspended: false }
      : null,
    ...{ phone, earlierPhone: null, verification, participants },
    ...{ currency: "USD", sentToday: active() ? 2 : 0, dailyLimit: 30 },
  });
  const accounts = (): MessageAccountStatus[] =>
    phone
      ? [
          {
            account: {
              ...{ id: phone.id, channel: "sms", provider: "simulated" },
              ...{ label: phone.maskedNumber, sender: serviceNumber },
            },
            ...{ connected: true, problem: null, blocked: [] },
            can: ["send", "reply", "drafts", "reminders", "capture"],
            ...{ keptUtc: null, keptNoticeOld: false, watchedUntilUtc: null, checkedUtc: null },
            ...{ checked: 0, skipped: 0, ignored: 0, created: 0, failed: 0, error: null },
            messages: texts().reduce((sum, row) => sum + row.messages.length, 0),
            import: null,
          },
        ]
      : [];

  async function verify(request: Request, action?: string) {
    if (!action) {
      const { number }: Schema["SmsVerificationRequestDto"] = await request.json();
      const digits = number.replace(/\D/g, "").slice(-10);
      if (!/^\d{3}55501\d\d$/.test(digits)) return refuse("sms_number_invalid", 422);
      verification = {
        ...{ id: crypto.randomUUID(), maskedNumber: masked(digits), number: digits },
        ...{ expiresUtc: now(600), resendUtc: now(60), checksLeft: 5, simulatedCode },
      };
      return Response.json(verification.id, { status: 201 });
    }
    if (!verification) return refuse("sms_verification_ended");
    if (action === "resend") return Response.json(true);
    const { code, zone }: Schema["SmsVerificationCheckRequestDto"] = await request.json();
    if (code !== simulatedCode) {
      verification.checksLeft = Number(verification.checksLeft) - 1;
      return Response.json(false);
    }
    // Another phone is another account, so every choice about it starts off.
    phone = {
      ...{ id: crypto.randomUUID(), maskedNumber: verification.maskedNumber, verifiedUtc: now() },
      ...{ zone, quietFrom: "22:00", quietTo: "08:00", leadMinutes: 60, dayTime: "09:00" },
      ...{ senderName: "", reminders: false, commands: false, forwarding: false, previews: false },
      ...{ responsibleSinceUtc: null, paused: false, suppressed: false, version: 1 },
    };
    verification = null;
    return Response.json(true);
  }
  async function saveSettings(request: Request) {
    const { responsibility, ...choices }: Schema["SmsSettingsRequestDto"] = await request.json();
    if (!phone || choices.version !== phone.version) return refuse("revision_conflict");
    phone = {
      ...phone,
      ...choices,
      responsibleSinceUtc: responsibility ? (phone.responsibleSinceUtc ?? now()) : null,
      version: Number(phone.version) + 1,
    };
    refresh();
    return Response.json(true);
  }
  async function saveConsent(request: Request, id: string) {
    const to = participants.find((row) => row.id === id);
    if (!to) return refuse("message_participant_missing", 404);
    const history = consents.get(id) ?? [];
    consents.set(id, history);
    if (request.method === "GET") return Response.json(history);
    const draft: Schema["SmsConsentRequestDto"] = await request.json();
    if (draft.granted && to.suppressed) return refuse("sms_opted_out");
    history.unshift(consent(draft.granted, draft.method, draft.evidence ?? "", draft.obtainedUtc));
    refresh();
    return Response.json(history[0].id, { status: 201 });
  }

  return {
    status,
    phone: () => phone,
    accounts,
    // A person of the phone's list, changed or taken off it.
    async person(request: Request, id: string) {
      const to = participants.find((row) => row.id === id);
      if (!to) return refuse("message_participant_missing", 404);
      if (request.method === "DELETE") {
        participants = participants.filter((row) => row !== to);
        return Response.json(true);
      }
      const draft: Schema["MessageParticipantUpdateRequestDto"] = await request.json();
      if (draft.version !== to.version) return refuse("revision_conflict");
      const { name, language, number } = draft;
      Object.assign(to, { name: name ?? "", language, version: Number(to.version) + 1 });
      if (number) {
        const digits = number.replace(/\D/g, "").slice(-10);
        to.maskedNumber = masked(digits);
        senders.set(id, digits);
        consents.set(id, []);
      }
      refresh();
      return Response.json(true);
    },
    async handle(request: Request, [area, id, part]: string[]): Promise<Response> {
      if (!area) return Response.json(status());
      if (!active()) return refuse("sms_disabled");
      switch (area) {
        case "verifications":
          return verify(request, part);
        case "phone":
          phone = null;
          return Response.json(true);
        case "settings":
          return saveSettings(request);
        case "people":
          return saveConsent(request, id);
        case "simulation":
          await arrive(await request.json());
          return Response.json(true);
      }
      return Response.json({}, { status: 501 });
    },
    // What the first message or a reminder would say, before there is a conversation.
    sample(draft: Schema["SmsPreviewRequestDto"]) {
      const row = conversations.find(({ id }) => id === draft.threadId);
      return row
        ? letter(row, { text: draft.text ?? "", includeTitle: false })
        : preview(
            `DayByDay reminder: ${draft.includeTitle ? "Dentist -" : "an event on"} Tue, 10:00 am. Reply SNOOZE 30.`,
            phone?.maskedNumber ?? "",
            null,
          );
    },
    people: () =>
      participants.map(({ id, label, name, blocked }) => ({
        ...{ id, channel: "sms", name: name || label, address: numberOf(id), blocked },
      })),
    block(id, blocked) {
      const to = participants.find((row) => row.id === id);
      if (to) to.blocked = blocked;
      return !!to;
    },
    number: (row) => numberOf(row.people[0]) || null,
    problem: (row) =>
      row.kind === "personal"
        ? "own_conversation"
        : row.state === "closed"
          ? "closed"
          : letter(row, { text: "Hello", includeTitle: false }).problem,
    draft(row, saved) {
      const words = drafts.get(saved.id) ?? { text: saved.text, includeTitle: false };
      return { ...words, preview: { channel: "sms", sms: letter(row, words), email: null } };
    },
    create,
    update(_, saved, { sms: draft }) {
      if (!draft) return refuse("invalid_message", 422);
      if (draft.version !== saved.version) return refuse("revision_conflict");
      drafts.set(saved.id, { text: draft.text, includeTitle: !!draft.includeTitle });
      Object.assign(saved, { text: draft.text, version: Number(saved.version) + 1 });
      return Response.json({
        ...{ id: saved.id, threadId: saved.threadId!, participantId: null },
        ...{ version: saved.version, preview: null },
      } satisfies Schema["MessageDraftResultDto"]);
    },
    release(row, saved, approval) {
      const words = drafts.get(saved.id) ?? { text: saved.text, includeTitle: false };
      if (approval !== letter(row, words).approval) return refuse("message_approval_changed");
      row.messages = row.messages.filter((item) => item !== saved);
      drafts.delete(saved.id);
      return Response.json(send(row, words.text));
    },
    reply(row, { text, approval }) {
      if (approval !== letter(row, { text, includeTitle: false }).approval)
        return refuse("message_approval_changed");
      return Response.json(send(row, text));
    },
  } satisfies Channel & Record<string, unknown>;
}
