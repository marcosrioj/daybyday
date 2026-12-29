import { defaultZone } from "../src/shared/constants/app";
import { asInstant, shift } from "../src/shared/lib/time";
import type {
  Schema,
  SmsAdmin,
  SmsEffect,
  SmsLine,
  SmsMessage,
  SmsParticipant,
  SmsPhone,
  SmsPreview,
  SmsStatus,
  SmsThreadSummary,
} from "../src/shared/types/contracts";
import type { demoActivity } from "./activity";

type Item = {
  title: string;
  startUtc?: string | null;
  endUtc?: string | null;
  date?: string | null;
  location?: string | null;
  completed?: boolean;
  etag?: string;
};
type Change = Schema["SmsChangeDto"];
type Planner = {
  find: (kind: string, id: string) => Promise<Item | undefined>;
  addTask: (title: string) => string;
  change: (kind: string, id: string, change: Change) => Promise<void>;
};
type Link = { itemKind: string; itemId: string };
// The title and the time are what the messages told. A page shows those that the record has now.
type Conversation = Omit<
  SmsThreadSummary,
  "itemRemoved" | "date" | "links" | "participant" | "introducedUtc" | "lastText" | "lastState"
> & { links: Link[]; messages: SmsMessage[] };
type Draft = { text: string; includeTitle: boolean };

export const simulatedCode = "246810";
const owner = "+1 ••• ••• 0142";
// The ten digits as a phone shows them, and as they stand where the whole number is not needed.
const shown = (digits: string) =>
  `+1 ${digits.slice(0, 3)}-${digits.slice(3, 6)}-${digits.slice(6)}`;
const masked = (digits: string) => "+1 ••• ••• " + digits.slice(-4);

// The rules that a page depends on, in memory. No message leaves the demo, as in the simulation of the server.
export function demoSms(
  today: string,
  { find, addTask, change }: Planner,
  record: ReturnType<typeof demoActivity>["recordChange"],
  on: boolean,
) {
  const at = (day: number, time: string) => shift(today, day) + "T" + time + ":00Z";
  // The demo of a browser runs at the real time. A test that chose another day starts at noon of that day in Vancouver.
  const started = Date.now();
  const chosen = Date.parse(at(0, "19:00"));
  const ahead = Math.abs(chosen - started) < 86_400_000 ? 0 : chosen - started;
  const now = (seconds = 0) => new Date(Date.now() + ahead + seconds * 1000).toISOString();
  const refuse = (errorCode: string, status = 409) => Response.json({ errorCode }, { status });

  let phone: SmsPhone | null = {
    maskedNumber: owner,
    verifiedUtc: at(-3, "17:00"),
    zone: "America/Vancouver",
    quietFrom: "22:00",
    quietTo: "08:00",
    leadMinutes: 60,
    dayTime: "09:00",
    senderName: "Dana Rivers",
    reminders: true,
    commands: true,
    forwarding: true,
    previews: false,
    reading: true,
    sorting: true,
    responsibleSinceUtc: null,
    paused: false,
    suppressed: false,
    version: 1,
  };
  let verification: (SmsStatus["verification"] & { number: string }) | null = null;
  const consent = (granted: boolean, method: string, evidence: string, obtainedUtc: string) =>
    ({
      id: crypto.randomUUID(),
      purpose: "appointments",
      granted,
      method,
      evidence,
      noticeVersion: "2026-12-29",
      obtainedUtc,
      recordedUtc: obtainedUtc,
    }) satisfies Schema["SmsConsentDto"];
  const sam = "00000000-0000-4000-8000-0000000000a1";
  const lee = "00000000-0000-4000-8000-0000000000a2";
  const somebody = "00000000-0000-4000-8000-0000000000a3";
  const company = "00000000-0000-4000-8000-0000000000a4";
  const consents = new Map([
    [sam, [consent(true, "form", "Workshop form, folder 12", at(-10, "18:00"))]],
  ]);
  // The ten digits of a number, or the name that a company writes under.
  const senders = new Map<string, string>();
  const number = (id?: string | null) => {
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
      const label = row.name || number(row.id);
      return { ...row, label, consent: latest, consented, declined, responsible };
    });
  };
  function join(sender: string, name = "", language = "en", id: string = crypto.randomUUID()) {
    senders.set(id, sender);
    participants.push({
      ...{ id, name, language, label: "", version: 1 },
      maskedNumber: /^\d{10}$/.test(sender) ? masked(sender) : sender,
      ...{ consented: false, responsible: false, declined: false, suppressed: false },
      ...{ blocked: false, consent: null },
    });
    refresh();
    return participants.at(-1)!;
  }
  join("6045550120", "Sam Guest", "en", sam);
  join("5145550121", "Lee Sample", "fr", lee);
  join("7785550163", "", "en", somebody);
  join("Parcel Co", "Parcel Co", "en", company);

  const message = (patch: Partial<SmsMessage> & Pick<SmsMessage, "text" | "createdUtc">) =>
    ({
      id: crypto.randomUUID(),
      threadId: null,
      direction: "out",
      leg: "participant",
      participant: null,
      kind: "text",
      state: "delivered",
      reason: null,
      segments: 1,
      currency: "USD",
      estimateMicros: patch.direction === "in" ? 8_300 : 17_000,
      priceMicros: null,
      source: "web",
      agent: null,
      needsReview: false,
      effect: null,
      version: 1,
      acceptedUtc: patch.createdUtc,
      deliveredUtc: patch.direction === "in" ? null : patch.createdUtc,
      ...patch,
    }) satisfies SmsMessage;
  // What a text did in the planner. The page gets the title and the times that the record has now.
  const effect = (outcome: string, item: Link, wanted?: Partial<Change>): SmsEffect => ({
    ...item,
    outcome,
    ...{ title: null, startUtc: null, endUtc: null, date: null, location: null },
    change: wanted
      ? {
          version: "",
          ...{ startUtc: null, endUtc: null, date: null, location: null, note: null },
          ...wanted,
        }
      : null,
  });
  const free = { itemKind: null, itemId: null, title: null, startUtc: null, confirmedUtc: null };
  const first = "00000000-0000-4000-8000-0000000000b1";
  const second = "00000000-0000-4000-8000-0000000000b2";
  const third = "00000000-0000-4000-8000-0000000000b3";
  const fourth = "00000000-0000-4000-8000-0000000000b4";
  const conversations: Conversation[] = [
    {
      id: first,
      kind: "guest",
      itemKind: "event",
      itemId: "sketch",
      title: "Life drawing class",
      startUtc: at(4, "21:00"),
      links: [{ itemKind: "task", itemId: "supplies" }],
      participantId: sam,
      state: "open",
      confirmedUtc: null,
      needsReview: true,
      unread: 1,
      updatedUtc: at(0, "16:20"),
      messages: [
        message({
          threadId: first,
          kind: "invitation",
          text: "Dana Rivers: your appointment: Mon, 1:00 pm (Vancouver). Reply CONFIRM, or write your question. Reply STOP to opt out.",
          createdUtc: at(0, "16:00"),
        }),
        message({
          threadId: first,
          direction: "in",
          kind: "answer",
          state: "received",
          text: "Could we do 3 pm?",
          createdUtc: at(0, "16:19"),
        }),
        message({
          threadId: first,
          leg: "owner",
          kind: "notification",
          state: "sent",
          deliveredUtc: null,
          text: "DayByDay: a participant wrote about Mon, 1:00 pm. Reply with your answer, or open DayByDay.",
          createdUtc: at(0, "16:20"),
        }),
      ],
    },
    {
      id: second,
      kind: "personal",
      itemKind: "task",
      itemId: "weekend",
      title: "Plan the weekend",
      startUtc: null,
      links: [],
      participantId: null,
      state: "open",
      confirmedUtc: null,
      needsReview: false,
      unread: 0,
      updatedUtc: at(0, "15:00"),
      messages: [
        message({
          threadId: second,
          leg: "owner",
          kind: "reminder",
          text: "DayByDay reminder: a task for today. Reply DONE, or SNOOZE 30.",
          createdUtc: at(0, "15:00"),
        }),
      ],
    },
    {
      ...free,
      id: third,
      kind: "guest",
      links: [],
      participantId: somebody,
      state: "open",
      needsReview: false,
      unread: 1,
      updatedUtc: at(0, "14:40"),
      messages: [
        message({
          threadId: third,
          direction: "in",
          kind: "answer",
          state: "received",
          text: "Hi, is this still the number of the drawing studio?",
          createdUtc: at(0, "14:40"),
        }),
      ],
    },
    {
      ...free,
      id: fourth,
      kind: "guest",
      links: [{ itemKind: "event", itemId: "delivery" }],
      participantId: company,
      state: "open",
      needsReview: true,
      unread: 1,
      updatedUtc: at(0, "14:20"),
      messages: [
        message({
          threadId: fourth,
          direction: "in",
          kind: "answer",
          state: "received",
          needsReview: true,
          text: "Your art supplies arrive tomorrow between 2 and 4 pm. Leave them at the back door? Tell the driver.",
          createdUtc: at(0, "14:20"),
          effect: effect(
            "suggested",
            { itemKind: "event", itemId: "delivery" },
            {
              startUtc: asInstant(shift(today, 1), "14:00", defaultZone),
              endUtc: asInstant(shift(today, 1), "16:00", defaultZone),
              note: "The driver asks whether to leave it at the back door.",
            },
          ),
        }),
      ],
    },
  ];
  let reviews: SmsMessage[] = [
    message({
      direction: "in",
      leg: "owner",
      kind: "unmatched",
      state: "received",
      reason: "nothing_waits",
      needsReview: true,
      text: "Snooze 30",
      createdUtc: at(0, "14:10"),
    }),
  ];
  const drafts = new Map<string, Draft>();
  const reminders = new Map<string, { lead: number | null }>([["task:weekend", { lead: null }]]);
  let mode = on ? "simulation" : "disabled";
  let stopped = false;

  const name = (id?: string | null) => participants.find((row) => row.id === id)?.label ?? null;
  // The first message that went to the person. Before that there is only a draft.
  const introduced = ({ messages }: Conversation) =>
    messages.find(
      (item) => item.leg === "participant" && item.direction === "out" && item.state !== "draft",
    );
  type Named = { itemKind: string | null; itemId: string | null };
  const sameItem = (a: Named, b: Link) => a.itemKind === b.itemKind && a.itemId === b.itemId;
  const isAbout = (row: Conversation, item: Link) =>
    sameItem(row, item) || row.links.some((link) => sameItem(link, item));
  const facts = ({ title, startUtc = null, date = null }: Item) => ({ title, startUtc, date });
  const summary = async (conversation: Conversation): Promise<SmsThreadSummary> => {
    const { messages, links, ...row } = conversation;
    const last =
      messages.findLast(({ leg }) => leg === "participant") ??
      messages.findLast(({ kind }) => kind !== "result");
    const item = row.itemKind && row.itemId ? await find(row.itemKind, row.itemId) : undefined;
    const linked = await Promise.all(
      links.map(async (link) => {
        const known = await find(link.itemKind, link.itemId);
        return known ? [{ ...link, ...facts(known) }] : [];
      }),
    );
    return {
      ...row,
      date: null,
      ...(item && facts(item)),
      itemRemoved: !!row.itemKind && !item,
      links: linked.flat(),
      participant: name(row.participantId),
      // Whoever wrote first needs no introduction.
      introducedUtc: (row.itemKind ? introduced(conversation) : messages[0])?.createdUtc ?? null,
      lastText: last?.text ?? null,
      lastState: last?.state ?? null,
    };
  };
  const page = <T>(rows: T[], url: URL) => {
    const offset = Number(url.searchParams.get("offset") ?? 0);
    const limit = Number(url.searchParams.get("limit") ?? 25);
    return Response.json({
      items: rows.slice(offset, offset + limit),
      hasMore: offset + limit < rows.length,
      total: rows.length,
    });
  };
  const thread = (id?: string | null) => conversations.find((row) => row.id === id);
  // A message with what became of it in the planner, as the record is now.
  const present = async (item: SmsMessage): Promise<SmsMessage> => {
    if (!item.effect) return item;
    const { itemKind, itemId, change: wanted } = item.effect;
    const found = await find(itemKind, itemId);
    const { title, startUtc, endUtc, date, location, etag } = found ?? {};
    return {
      ...item,
      effect: {
        ...item.effect,
        title: title ?? null,
        startUtc: startUtc ?? null,
        endUtc: endUtc ?? null,
        date: date ?? null,
        location: (wanted && location) || null,
        change: found && wanted ? { ...wanted, version: etag ?? "" } : null,
      },
    };
  };

  // How many messages went to a person since they last wrote.
  function unanswered({ id }: SmsParticipant) {
    const all = conversations
      .filter((row) => row.participantId === id)
      .flatMap((row) => row.messages)
      .filter((item) => item.leg === "participant" && item.state !== "draft")
      .sort((a, b) => a.createdUtc.localeCompare(b.createdUtc));
    return all.length - 1 - all.findLastIndex((item) => item.direction === "in");
  }

  // Why a message to a person cannot go out. Whoever wrote first gets an answer in that conversation without a consent.
  function refusal(person: SmsParticipant, asked: boolean) {
    if (person.blocked) return "person_blocked";
    if (!number(person.id).startsWith("+")) return "sends_only";
    if (person.consented) return null;
    if (person.suppressed) return "opted_out";
    if (person.declined) return "declined";
    if (!person.responsible && !asked) return "no_consent";
    return unanswered(person) >= 2 ? "unanswered" : null;
  }

  // The last two digits stand for the approval of this text, which another text does not have.
  function preview(
    text: string,
    person: SmsParticipant | undefined,
    recipient: string,
    problem: string | null = null,
    asked = false,
  ): SmsPreview {
    const segments = text.length <= 160 ? 1 : Math.ceil(text.length / 153);
    return {
      text,
      maskedRecipient: recipient,
      characters: text.length,
      segments,
      encoding: "GSM-7",
      currency: "USD",
      estimateMicros: segments * 17_000,
      approval: String(text.length).padStart(32, "0"),
      problem: problem ?? (person ? refusal(person, asked) : null),
    };
  }
  function letter(row: Conversation, { text, includeTitle }: Draft) {
    const person = participants.find(({ id }) => id === row.participantId);
    const asked = !row.itemKind;
    const sent = asked || !!introduced(row);
    // Only the first message to a phone says how to stop.
    const stop = conversations.some(
      (known) => known.participantId === row.participantId && introduced(known),
    )
      ? ""
      : " Reply STOP to opt out.";
    const words = text && ` ${text}${!stop || /[.!?:]$/.test(text) ? "" : "."}`;
    const title = includeTitle ? ` "${row.title}"` : "";
    const sender = phone?.senderName ?? "";
    const problem = !sender.trim().includes(" ")
      ? "no_sender"
      : row.state === "closed"
        ? "closed"
        : null;
    // The words of the user stand alone until the person agreed to messages about appointments, and in an answer to
    // somebody who wrote about nothing in the planner.
    if (person && (asked || !person.consented)) {
      const about = !sent && title ? ` about${title}` : "";
      const shown = preview(
        `${sender}${about}:${words}${stop}`,
        person,
        person.maskedNumber,
        problem,
        asked,
      );
      return { ...shown, problem: shown.problem ?? (text ? null : "no_text") };
    }
    const note = text && ` ${text}${/[.!?:]$/.test(text) ? "" : "."}`;
    return preview(
      sent
        ? `${sender}:${words}${stop}`
        : `${sender}: your appointment${title}.${note} Reply CONFIRM, or write your question.${stop}`,
      person,
      person?.maskedNumber ?? "",
      problem,
    );
  }
  function send(row: Conversation, text: string): Schema["SmsSendResultDto"] {
    const shown = letter(row, { text, includeTitle: false });
    const sent = message({
      threadId: row.id,
      state: "pending",
      text: shown.text,
      segments: shown.segments,
      estimateMicros: shown.estimateMicros,
      createdUtc: now(),
      acceptedUtc: null,
      deliveredUtc: null,
    });
    row.messages.push(sent);
    row.updatedUtc = sent.createdUtc;
    return { messageId: sent.id, threadId: row.id, state: sent.state, message: shown };
  }
  // Everything that waits arrives at once.
  function run() {
    for (const row of conversations)
      for (const item of row.messages)
        if (item.state === "pending")
          Object.assign(item, { state: "delivered", acceptedUtc: now(), deliveredUtc: now() });
  }

  // As on a host where nobody set text messages up.
  const off: SmsStatus = {
    mode: "disabled",
    stopped: false,
    problem: "disabled",
    noticeVersion: "2026-12-29",
    features: {
      reminders: false,
      actions: false,
      participants: false,
      replies: false,
      responsibility: false,
    },
    serviceNumber: null,
    phone: null,
    earlierPhone: null,
    verification: null,
    participants: [],
    currency: "USD",
    sentToday: 0,
    dailyLimit: 30,
    unread: 0,
    needsReview: 0,
    waiting: 0,
    keepDays: 180,
  };
  const status = (): SmsStatus => ({
    mode,
    stopped,
    problem: stopped ? "stopped" : null,
    noticeVersion: "2026-12-29",
    features: {
      reminders: true,
      actions: true,
      participants: true,
      replies: true,
      responsibility: true,
    },
    serviceNumber: { number: "+16045550100", label: "Studio number", suspended: false },
    phone,
    earlierPhone: null,
    verification,
    participants,
    currency: "USD",
    sentToday: 2,
    dailyLimit: 30,
    unread: conversations.reduce((sum, row) => sum + Number(row.unread), 0),
    needsReview: conversations.filter((row) => row.needsReview).length + reviews.length,
    waiting:
      conversations.filter((row) => row.needsReview || Number(row.unread) > 0).length +
      reviews.length,
    keepDays: 180,
  });

  let lines: SmsLine[] = [
    {
      id: "00000000-0000-4000-8000-0000000000c1",
      provider: "simulated",
      label: "Studio number",
      maskedNumber: "+1 ••• ••• 0100",
      status: "active",
      generation: 1,
      registration: "not_required",
      registrationReference: "Simulation",
      registrationCheckedUtc: null,
      optOutReady: true,
      optOutCheckedUtc: null,
      quarantineUntilUtc: null,
      lastInboundUtc: at(0, "16:19"),
      lastStatusUtc: null,
      assignment: {
        userId: "00000000-0000-4000-8000-0000000000d1",
        email: "demo@example.invalid",
        createdUtc: at(-3, "16:00"),
        suspended: false,
      },
      version: 1,
    },
  ];
  const admin = (): SmsAdmin => ({
    mode,
    stopped,
    held: false,
    checks: [
      ["credentials", "The host has the account ID and an API key of the provider."],
      ["signing", "The host has the secret that checks what the provider sends."],
      ["hostname", "The installation has a public address for the provider."],
      ["installation", "The installation has a name, and nothing is held after a restore."],
      ["verify_service", "The service for one-time codes is set."],
      ["line", "An active service number of the provider is saved."],
      ["registration", "Every active number has a recorded registration."],
      ["opt_out", "The opt-out answers of every active number were checked."],
      ["budget", "The budget of this month pays for another message."],
      ["mode", "Text messages are in live mode."],
    ].map(([code, summary]) => ({
      code,
      summary,
      ready: ["hostname", "installation", "budget"].includes(code),
    })),
    endpoints: {
      inboundUrl: "https://mcp.example.invalid/api/sms/inbound",
      statusUrl: "https://mcp.example.invalid/api/sms/status/{attemptRef}",
    },
    lines,
    backlog: { queued: 1, received: 0, uncertain: 1, oldestUtc: at(0, "16:21") },
    errors: [{ reason: "unreachable", code: 30003, count: 2, lastUtc: at(-1, "18:30") }],
    spending: {
      currency: "USD",
      limitMicros: 10_000_000,
      spentMicros: 1_286_300,
      exhausted: false,
    },
    usage: [
      ["carrier", 6, 52_200],
      ["inbound", 2, 16_600],
      ["number", 1, 1_150_000],
      ["outbound", 6, 49_800],
    ].map(([category, units, estimatedMicros]) => ({
      month: today.slice(0, 7),
      provider: "simulated",
      category: String(category),
      currency: "USD",
      units,
      estimatedMicros,
      actualMicros: 0,
    })),
  });

  async function administer(request: Request, parts: string[]) {
    const { method } = request;
    if (!parts.length && method === "GET") return Response.json(admin());
    if (parts[0] === "maintenance" || parts[0] === "release" || parts[0] === "charges")
      return Response.json(true);
    if (parts[0] !== "lines") return Response.json({}, { status: 404 });
    if (method === "POST") {
      const draft: Schema["SmsLineRequestDto"] = await request.json();
      const id = crypto.randomUUID();
      const real = draft.provider !== "simulated";
      lines.push({
        ...lines[0],
        id,
        provider: draft.provider,
        label: draft.label,
        maskedNumber: real ? "+1 ••• ••• " + draft.number!.slice(-4) : "+1 ••• ••• 0101",
        registration: real ? "unverified" : "not_required",
        registrationReference: real ? "" : "Simulation",
        optOutReady: !real,
        lastInboundUtc: null,
        assignment: null,
        version: 1,
      });
      return Response.json(id, { status: 201 });
    }
    const line = lines.find((row) => row.id === parts[1]);
    if (!line) return refuse("sms_line_missing", 404);
    if (parts[2] === "assignment") {
      if (method === "DELETE") {
        Object.assign(line, {
          assignment: null,
          generation: Number(line.generation) + 1,
          quarantineUntilUtc: at(90, "16:00"),
        });
        return Response.json(true);
      }
      const { userId, suspended }: Schema["SmsAssignmentRequestDto"] = await request.json();
      line.assignment = {
        userId,
        email: "demo@example.invalid",
        createdUtc: now(),
        suspended: suspended ?? false,
      };
      return Response.json(true);
    }
    const draft: Schema["SmsLineUpdateRequestDto"] = await request.json();
    if (draft.version !== line.version) return refuse("revision_conflict");
    lines = lines.map((row) =>
      row === line ? { ...line, ...draft, version: Number(line.version) + 1 } : row,
    );
    return Response.json(true);
  }

  async function verify(request: Request, [, action]: string[]) {
    if (!action) {
      const { number }: Schema["SmsVerificationRequestDto"] = await request.json();
      const digits = number.replace(/\D/g, "").slice(-10);
      if (!/^\d{3}55501\d\d$/.test(digits)) return refuse("sms_number_invalid", 422);
      verification = {
        id: crypto.randomUUID(),
        maskedNumber: "+1 ••• ••• " + digits.slice(-4),
        expiresUtc: now(600),
        resendUtc: now(60),
        checksLeft: 5,
        simulatedCode,
        number: digits,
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
    phone = {
      maskedNumber: verification.maskedNumber,
      verifiedUtc: now(),
      zone,
      quietFrom: "22:00",
      quietTo: "08:00",
      leadMinutes: 60,
      dayTime: "09:00",
      senderName: phone?.senderName ?? "",
      reminders: false,
      commands: false,
      forwarding: false,
      previews: false,
      reading: false,
      sorting: false,
      responsibleSinceUtc: phone?.responsibleSinceUtc ?? null,
      paused: false,
      suppressed: false,
      version: Number(phone?.version ?? 0) + 1,
    };
    verification = null;
    return Response.json(true);
  }

  // The person a draft is for: somebody from the list, or the one who has this number. A new number joins the list.
  function recipient(draft: Schema["SmsDraftRequestDto"]) {
    if (!draft.number)
      return (
        participants.find((row) => row.id === draft.participantId) ??
        refuse("sms_participant_missing", 404)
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

  async function people(request: Request, [id, part]: string[]) {
    const { method } = request;
    const person = participants.find((row) => row.id === id);
    if (!person) return refuse("sms_participant_missing", 404);
    if (part === "block") {
      const { blocked }: Schema["SmsBlockRequestDto"] = await request.json();
      person.blocked = blocked;
      if (blocked)
        for (const row of conversations.filter(({ participantId }) => participantId === id))
          Object.assign(row, { state: "closed", unread: 0, needsReview: false });
      return Response.json(true);
    }
    if (part) {
      const history = consents.get(id) ?? [];
      consents.set(id, history);
      if (method === "GET") return Response.json(history);
      const draft: Schema["SmsConsentRequestDto"] = await request.json();
      if (draft.granted && person.suppressed) return refuse("sms_opted_out");
      history.unshift(
        consent(draft.granted, draft.method, draft.evidence ?? "", draft.obtainedUtc),
      );
      refresh();
      return Response.json(history[0].id, { status: 201 });
    }
    if (method === "DELETE") {
      participants = participants.filter((row) => row !== person);
      return Response.json(true);
    }
    const draft: Schema["SmsParticipantUpdateRequestDto"] = await request.json();
    if (draft.version !== person.version) return refuse("revision_conflict");
    Object.assign(person, {
      name: draft.name ?? "",
      language: draft.language,
      version: Number(person.version) + 1,
    });
    if (draft.number) {
      const digits = draft.number.replace(/\D/g, "").slice(-10);
      person.maskedNumber = masked(digits);
      senders.set(id, digits);
      consents.set(id, []);
    }
    refresh();
    return Response.json(true);
  }

  async function about(request: Request, [kind, id]: string[]) {
    const item = await find(kind, id);
    if (!item) return refuse("sms_item_missing", 404);
    const key = kind + ":" + id;
    if (request.method === "PUT") {
      const draft: Schema["SmsReminderRequestDto"] = await request.json();
      if (draft.enabled) reminders.set(key, { lead: Number(draft.leadMinutes ?? NaN) || null });
      else reminders.delete(key);
      record(
        "sms_reminder_update",
        kind === "task" ? `list=demo task=${id}` : `primary event=${id}`,
        {},
        {
          Reminder: draft.enabled ? "On" : "Off",
        },
      );
      return Response.json(true);
    }
    const reminder = reminders.get(key);
    const start = item.startUtc ?? (item.date ? item.date + "T17:00:00Z" : null);
    const lead = reminder?.lead ?? Number(phone?.leadMinutes ?? 60);
    const due = start ? new Date(Date.parse(start) - lead * 60_000).toISOString() : null;
    return Response.json({
      itemKind: kind,
      itemId: id,
      title: item.title,
      startUtc: item.startUtc ?? null,
      date: item.date ?? null,
      problem: !phone
        ? "no_phone"
        : !phone.reminders
          ? "reminders_off"
          : item.completed
            ? "completed"
            : !start
              ? "no_time"
              : null,
      reminder: reminder
        ? {
            id: crypto.randomUUID(),
            itemKind: kind,
            itemId: id,
            title: item.title,
            leadMinutes: lead,
            ownLead: reminder.lead !== null,
            dueUtc: due && due > now() ? due : null,
            snoozedUtc: null,
            reason: !start ? "no_time" : due! > now() ? null : "announced",
            lastState: null,
          }
        : null,
    } satisfies Schema["SmsItemDto"]);
  }

  // Puts one more task or event next to the first one of a conversation, or takes it away.
  async function connect(request: Request, row: Conversation, item: Link) {
    const { linked }: Schema["SmsLinkRequestDto"] = await request.json();
    if (linked && !(await find(item.itemKind, item.itemId))) return refuse("sms_item_missing", 404);
    if (row.kind !== "guest" && row.itemKind) return refuse("sms_own_conversation");
    if (sameItem(row, item)) return linked ? Response.json(true) : refuse("sms_first_item");
    if (isAbout(row, item) === linked) return Response.json(true);
    if (linked && row.links.length >= 20) return refuse("sms_link_limit");
    row.links = linked ? [...row.links, item] : row.links.filter((link) => !sameItem(link, item));
    record(
      "sms_link",
      item.itemKind === "task" ? `list=demo task=${item.itemId}` : `primary event=${item.itemId}`,
      { "Text conversation": linked ? "Not linked" : "Linked" },
      { "Text conversation": linked ? "Linked" : "Not linked" },
    );
    return Response.json(true);
  }

  async function talk(request: Request, [id, part, itemKind, itemId]: string[], url: URL) {
    if (!id) {
      const words = decodeURIComponent(request.headers.get("DayByDay-Search") ?? "").toLowerCase();
      const wanted = url.searchParams;
      const item = { itemKind: wanted.get("itemKind") ?? "", itemId: wanted.get("itemId") ?? "" };
      const rows = await Promise.all(
        conversations.filter((row) => !item.itemId || isAbout(row, item)).map(summary),
      );
      return page(
        rows
          .filter(
            (row) =>
              (!wanted.get("kind") || row.kind === wanted.get("kind")) &&
              (wanted.get("unread") !== "true" || Number(row.unread) > 0) &&
              (wanted.get("needsReview") !== "true" || row.needsReview) &&
              (!wanted.get("participantId") || row.participantId === wanted.get("participantId")) &&
              [
                row.title,
                ...row.links.map(({ title }) => title),
                row.participant,
                row.lastText,
              ].some((text) => text?.toLowerCase().includes(words)),
          )
          .sort((a, b) => b.updatedUtc.localeCompare(a.updatedUtc)),
        url,
      );
    }
    const row = thread(id);
    if (!row) return refuse("sms_conversation_missing", 404);
    if (part === "items") return connect(request, row, { itemKind, itemId });
    if (part === "reply") {
      const { text, approval }: Schema["SmsReplyRequestDto"] = await request.json();
      const shown = letter(row, { text, includeTitle: false });
      if (approval !== shown.approval) return refuse("sms_approval_changed");
      return Response.json(send(row, text));
    }
    if (request.method === "PATCH") {
      const change: Schema["SmsThreadChangeRequestDto"] = await request.json();
      if (change.read) row.unread = 0;
      if (change.reviewed) {
        row.needsReview = false;
        for (const item of row.messages) item.needsReview = false;
      }
      if (change.closed) row.state = "closed";
      return Response.json(true);
    }
    return Response.json({
      thread: await summary(row),
      messages: await Promise.all(
        row.messages.map(async (item) => ({
          ...(await present(item)),
          participant: name(row.participantId),
        })),
      ),
      hasEarlier: false,
      number: number(row.participantId) || null,
      problem:
        row.kind === "personal"
          ? "own_conversation"
          : row.state === "closed"
            ? "closed"
            : letter(row, { text: "Hello", includeTitle: false }).problem,
      expiresUtc: at(5, "16:00"),
    } satisfies Schema["SmsThreadDto"]);
  }

  async function write(request: Request, [id, sending]: string[]) {
    if (!id) {
      const draft: Schema["SmsDraftRequestDto"] = await request.json();
      const item = await find(draft.itemKind, draft.itemId);
      if (!item) return refuse("sms_item_missing", 404);
      const person = recipient(draft);
      if (person instanceof Response) return person;
      const participantId = person.id;
      const { itemKind, itemId } = draft;
      const open = conversations
        .filter((known) => known.participantId === participantId && known.state === "open")
        .sort((a, b) => b.updatedUtc.localeCompare(a.updatedUtc));
      // It goes on in the one that began with the record, else in one that has begun and is linked to it.
      let row =
        open.find((known) => sameItem(known, { itemKind, itemId })) ??
        open.find((known) => introduced(known) && isAbout(known, { itemKind, itemId }));
      if (!row) {
        row = {
          id: crypto.randomUUID(),
          kind: "guest",
          itemKind,
          itemId,
          title: item.title,
          startUtc: item.startUtc ?? null,
          links: [],
          participantId,
          state: "open",
          confirmedUtc: null,
          needsReview: false,
          unread: 0,
          updatedUtc: now(),
          messages: [],
        };
        conversations.unshift(row);
      }
      const saved = message({
        threadId: row.id,
        state: "draft",
        text: draft.text ?? "",
        createdUtc: now(),
        acceptedUtc: null,
        deliveredUtc: null,
      });
      row.messages.push(saved);
      const kept = { text: draft.text ?? "", includeTitle: draft.includeTitle ?? false };
      drafts.set(saved.id, kept);
      return Response.json(
        {
          id: saved.id,
          threadId: row.id,
          participantId,
          version: 1,
          preview: letter(row, kept),
        } satisfies Schema["SmsDraftResultDto"],
        { status: 201 },
      );
    }
    const row = conversations.find(({ messages }) => messages.some((item) => item.id === id));
    const kept = drafts.get(id);
    if (!row || !kept) return refuse("sms_draft_missing", 404);
    const saved = row.messages.find((item) => item.id === id)!;
    if (sending) {
      const { approval }: Schema["SmsSendRequestDto"] = await request.json();
      const shown = letter(row, kept);
      if (approval !== shown.approval) return refuse("sms_approval_changed");
      row.messages = row.messages.filter((item) => item !== saved);
      drafts.delete(id);
      return Response.json(send(row, kept.text));
    }
    if (request.method === "DELETE") {
      row.messages = row.messages.filter((item) => item !== saved);
      drafts.delete(id);
      // A conversation that never had another message goes with its draft.
      if (!row.messages.length) conversations.splice(conversations.indexOf(row), 1);
      return Response.json(true);
    }
    if (request.method === "PUT") {
      const draft: Schema["SmsDraftUpdateRequestDto"] = await request.json();
      if (draft.version !== saved.version) return refuse("revision_conflict");
      Object.assign(kept, { text: draft.text, includeTitle: draft.includeTitle });
      Object.assign(saved, { text: draft.text, version: Number(saved.version) + 1 });
    }
    return Response.json({
      id,
      threadId: row.id,
      ...kept,
      version: saved.version,
      preview: letter(row, kept),
    } satisfies Schema["SmsDraftDto"]);
  }

  // The words that end every message to a phone, from the user's own or from another person's.
  function optOut(person?: SmsParticipant) {
    if (person) {
      person.suppressed = true;
      consents.set(person.id, [
        consent(false, "reply", "", now()),
        ...(consents.get(person.id) ?? []),
      ]);
    } else if (phone)
      phone = { ...phone, suppressed: true, reminders: false, commands: false, forwarding: false };
    refresh();
  }

  // The conversation for a text about nothing that is known: with a person, or the notes of the user.
  function openFree(person?: SmsParticipant) {
    const participantId = person?.id ?? null;
    const known = conversations.find(
      (row) => !row.itemKind && row.participantId === participantId && row.state === "open",
    );
    if (known) return known;
    const row: Conversation = {
      ...free,
      id: crypto.randomUUID(),
      kind: person ? "guest" : "personal",
      links: [],
      participantId,
      state: "open",
      needsReview: false,
      unread: 0,
      updatedUtc: now(),
      messages: [],
    };
    conversations.unshift(row);
    return row;
  }

  // A small part of what the server understands: enough to see each kind of answer.
  async function arrive(request: Request) {
    const draft: Schema["SmsSimulationRequestDto"] = await request.json();
    const { text } = draft;
    const digits = draft.number?.replace(/\D/g, "") ?? "";
    const sender = digits.length >= 10 ? digits.slice(-10) : draft.number?.trim();
    let person = participants.find(
      ({ id }) => id === draft.participantId || (sender && senders.get(id) === sender),
    );
    const word = text.match(/^\s*(done|snooze|confirm|stop|arret)\b/i)?.[1].toLowerCase();
    if (word === "stop" || word === "arret") {
      if (person || !sender) optOut(person);
      return Response.json(true);
    }
    if (person?.blocked) return Response.json(true);
    if (sender) person ??= join(sender, /[a-z]/i.test(sender) ? sender : "");
    const open = conversations
      .filter((row) => row.state === "open")
      .sort((a, b) => b.updatedUtc.localeCompare(a.updatedUtc));
    const questions = open.filter((row) => row.itemKind && row.participantId && row.needsReview);
    // The person answers the last conversation with them. The user answers a reminder with one of the words, and with
    // anything else the only person who waits, or it is a note.
    const row = person
      ? (open.find((known) => known.participantId === person.id) ?? openFree(person))
      : word
        ? open.find((known) => known.kind === "personal" && known.itemKind)
        : questions.length === 1
          ? questions[0]
          : phone?.sorting && phone.commands
            ? openFree()
            : undefined;
    const arrived = message({
      threadId: row?.id ?? null,
      direction: "in",
      leg: person ? "participant" : "owner",
      participant: name(person?.id),
      kind: !row
        ? "unmatched"
        : person
          ? word === "confirm" && row.itemKind
            ? "confirm"
            : "answer"
          : row.kind === "guest"
            ? "reply"
            : (word ?? "note"),
      state: "received",
      reason: row ? null : "unclear",
      agent: row?.itemKind && !word && phone?.reading ? "OpenAI" : null,
      needsReview: !row,
      text,
      createdUtc: now(),
    });
    if (!row) {
      reviews.unshift(arrived);
      return Response.json(true);
    }
    // Whoever the user wrote to waits for an answer. Anybody else is only new.
    const expected = row.messages.some(
      ({ leg, direction }) => leg + direction === "participantout",
    );
    row.messages.push(arrived);
    row.updatedUtc = arrived.createdUtc;
    if (person) {
      row.unread = Number(row.unread) + 1;
      if (arrived.kind === "confirm") row.confirmedUtc = arrived.createdUtc;
      else row.needsReview ||= expected;
    } else if (row.kind === "guest") {
      send(row, text);
      row.needsReview = false;
    }
    if (phone?.sorting && ["answer", "note"].includes(arrived.kind)) sort(row, arrived);
    run();
    return Response.json(true);
  }

  // OpenAI finds something to do in a text that starts with one of these words, and in no other one.
  function sort(row: Conversation, item: SmsMessage) {
    const wanted = item.text
      .match(/^\s*((?:buy|call|send|book|pay|bring)\b[^.!?\n]*)/i)?.[1]
      .trim();
    const own = item.kind === "note";
    if (wanted) {
      const task = {
        itemKind: "task",
        itemId: addTask(wanted[0].toUpperCase() + wanted.slice(1)),
      };
      item.effect = effect("created", task);
      row.links = [...row.links, task];
    } else if (own) {
      Object.assign(item, { reason: "nothing_to_add", needsReview: true });
      row.needsReview = true;
    }
    if (own)
      row.messages.push(
        message({
          threadId: row.id,
          leg: "owner",
          kind: "result",
          state: "pending",
          text: wanted
            ? "DayByDay: added: a task."
            : "DayByDay: your text changed nothing and went to nobody. Open DayByDay to see why.",
          createdUtc: now(),
        }),
      );
  }

  // The yes or no of the user to what a text would change.
  async function decide(request: Request, row: Conversation, item: SmsMessage) {
    const { apply, version }: Schema["SmsSuggestionRequestDto"] = await request.json();
    const suggested = (await present(item)).effect;
    if (suggested?.outcome !== "suggested") return refuse("sms_suggestion_closed");
    const { itemKind, itemId, change: wanted } = suggested;
    if (apply) {
      if (!wanted) return refuse("sms_item_missing", 404);
      if (version !== wanted.version) return refuse("revision_conflict");
      await change(itemKind, itemId, wanted);
    }
    item.effect = effect(apply ? "applied" : "dismissed", { itemKind, itemId });
    item.needsReview = false;
    row.needsReview = row.messages.some(({ needsReview }) => needsReview);
    return Response.json(true);
  }

  // The settings of an admin that change what the pages show.
  const variable = (
    patch: Partial<Schema["VariableDto"]> & Pick<Schema["VariableDto"], "name" | "kind">,
  ) => ({
    group: "Text messages",
    value: "",
    default: "",
    source: "default",
    summary: "",
    min: 0,
    max: 100,
    choices: [],
    updatedUtc: null,
    ...patch,
  });
  const variables = () =>
    [
      variable({
        name: "ENV_SMS_MODE",
        kind: "choice",
        value: mode,
        summary: "Off, simulated on this host, or live.",
        choices: ["disabled", "simulation", "live"],
      }),
      variable({
        name: "ENV_SMS_STOP",
        kind: "flag",
        value: stopped ? "1" : "0",
        summary: "Stop every text message at once.",
      }),
      variable({
        name: "ENV_SMS_BUDGET",
        kind: "count",
        value: "1000",
        max: 100_000,
        summary: "What messages may cost in a month, in cents.",
      }),
    ] satisfies Schema["VariableDto"][];
  async function configure(request: Request, name?: string) {
    if (request.method === "GET") return Response.json({ items: variables() });
    const { value }: { value: string } = await request.json();
    if (name === "ENV_SMS_STOP") stopped = value === "1";
    if (name === "ENV_SMS_MODE") mode = value;
    return Response.json(true);
  }

  async function handle(request: Request): Promise<Response> {
    const url = new URL(request.url);
    const [, section, area, ...rest] = url.pathname.split("/").filter(Boolean);
    if (area === "variables") return configure(request, rest[0]);
    if (section === "admin") return administer(request, rest);
    if (!on) return area ? refuse("sms_disabled") : Response.json(off);
    const parts = rest.map(decodeURIComponent);
    switch (area) {
      case undefined:
        return Response.json(status());
      case "verifications":
        return verify(request, parts);
      case "phone":
        phone = null;
        return Response.json(true);
      case "settings": {
        const draft: Schema["SmsSettingsRequestDto"] = await request.json();
        if (!phone || draft.version !== phone.version) return refuse("revision_conflict");
        const { responsibility, ...choices } = draft;
        phone = {
          ...phone,
          ...choices,
          responsibleSinceUtc: responsibility ? (phone.responsibleSinceUtc ?? now()) : null,
          version: Number(phone.version) + 1,
        };
        refresh();
        return Response.json(true);
      }
      case "items":
        return about(request, parts);
      case "preview": {
        const draft: Schema["SmsPreviewRequestDto"] = await request.json();
        const row = thread(draft.threadId);
        return Response.json(
          row
            ? letter(row, { text: draft.text ?? "", includeTitle: false })
            : preview(
                `DayByDay reminder: ${draft.includeTitle ? "Dentist -" : "an event on"} Tue, 10:00 am. Reply SNOOZE 30.`,
                undefined,
                phone?.maskedNumber ?? "",
              ),
        );
      }
      case "participants":
        return people(request, parts);
      case "threads":
        return talk(request, parts, url);
      case "reviews":
        return page(reviews, url);
      case "messages": {
        const [id, action] = parts;
        if (action === "review") {
          reviews = reviews.filter((row) => row.id !== id);
          return Response.json(true);
        }
        const row = conversations.find(({ messages }) => messages.some((item) => item.id === id));
        const found = row?.messages.find((item) => item.id === id);
        if (!row || !found) return refuse("sms_message_missing", 404);
        if (action === "suggestion") return decide(request, row, found);
        const waiting = found.state === "pending";
        return Response.json({
          messageId: found.id,
          state: found.state,
          reason: found.reason,
          maskedDestination: found.leg === "owner" ? owner : "+1 ••• ••• 0120",
          notBeforeUtc: found.createdUtc,
          expiresUtc: at(1, "16:00"),
          attempts: waiting
            ? []
            : [
                {
                  state: found.state,
                  errorCode: null,
                  conflicted: false,
                  createdUtc: found.createdUtc,
                  transitions: ["accepted", "sent", "delivered"]
                    .slice(0, found.state === "delivered" ? 3 : 2)
                    .map((step, index) => ({
                      status: step,
                      source: index ? "callback" : "request",
                      errorCode: null,
                      timeUtc: found.createdUtc,
                    })),
                },
              ],
        } satisfies Schema["SmsDeliveryDto"]);
      }
      case "drafts":
        return write(request, parts);
      case "simulation":
        return arrive(request);
      case "run":
        run();
        return Response.json(true);
    }
    return Response.json({}, { status: 501 });
  }
  return handle;
}
