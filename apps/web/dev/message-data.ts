import { shift } from "../src/shared/lib/time";
import type { Message, MessageAccountStatus, Schema } from "../src/shared/types/contracts";
import type { demoActivity } from "./activity";
import type { DemoAi } from "./message-ai";

// What the parts of the demo of messages share: a conversation of either channel, and the planner beside it.
export type Item = {
  title: string;
  startUtc?: string | null;
  endUtc?: string | null;
  date?: string | null;
  location?: string | null;
  completed?: boolean;
  etag?: string;
};
export type Link = { itemKind: string; itemId: string };
export type Change = Schema["MessageChangeDto"];
export type Offer = Schema["MessageOfferDto"];
export type Planner = {
  find: (kind: string, id: string) => Promise<Item | undefined>;
  add: (kind: string, offer: Partial<Offer> & Pick<Offer, "title">) => Promise<string>;
  change: (kind: string, id: string, change: Change) => Promise<void>;
};
// The title is the subject of an email, or what the texts told about a record. A page shows the title that the record has
// now.
export type Conversation = {
  id: string;
  channel: "email" | "sms";
  accountId: string;
  kind: "guest" | "personal";
  title: string | null;
  itemKind: string | null;
  itemId: string | null;
  startUtc: string | null;
  links: Link[];
  people: string[];
  state: "open" | "closed";
  confirmedUtc: string | null;
  needsReview: boolean;
  unread: number;
  updatedUtc: string;
  messages: Message[];
};
export type Clock = ReturnType<typeof demoClock>;
export type Room = Clock & {
  conversations: Conversation[];
  reviews: Message[];
  planner: Planner;
  record: ReturnType<typeof demoActivity>["recordChange"];
  ai: DemoAi;
  // Puts a message that arrived into the planner, as far as the choices of its account allow.
  sort: (row: Conversation, item: Message, found: Finding | null) => Promise<void>;
};
// What OpenAI would find in a message.
export type Finding =
  | { itemKind: string; offer: Partial<Offer> & Pick<Offer, "title"> }
  | { item: Link; change: Partial<Change> };
// What a channel does for the pages that show both.
export type Channel = {
  accounts: () => MessageAccountStatus[];
  people: () => Schema["MessagePersonDto"][];
  block: (id: string, blocked: boolean) => boolean;
  number: (row: Conversation) => string | null;
  // Why nothing can be written in a conversation now.
  problem: (row: Conversation) => string | null;
  draft: (row: Conversation, saved: Message) => DraftView;
  create: (body: Schema["MessageDraftRequestDto"]) => Promise<Response>;
  update: (
    row: Conversation,
    saved: Message,
    body: Schema["MessageDraftUpdateRequestDto"],
  ) => Response;
  // Sends a draft when its approval still fits.
  release: (row: Conversation, saved: Message, approval?: string | null) => Response;
  reply: (row: Conversation, body: Schema["MessageReplyRequestDto"], parent?: Message) => Response;
};
export type DraftView = {
  text: string;
  includeTitle: boolean;
  preview: Schema["MessagePreviewResultDto"];
};

// The demo of a browser runs at the real time. A test that chose another day starts at noon of that day in Vancouver.
export function demoClock(today: string) {
  const at = (day: number, time: string) => shift(today, day) + "T" + time + ":00Z";
  const started = Date.now();
  const chosen = Date.parse(at(0, "19:00"));
  const ahead = Math.abs(chosen - started) < 86_400_000 ? 0 : chosen - started;
  const now = (seconds = 0) => new Date(Date.now() + ahead + seconds * 1000).toISOString();
  return { at, now };
}

export const refuse = (errorCode: string, status = 409) => Response.json({ errorCode }, { status });

export function message(
  patch: Partial<Message> & Pick<Message, "channel" | "text" | "createdUtc">,
): Message {
  const sms = patch.channel === "sms";
  const arrived = patch.direction === "in";
  return {
    id: crypto.randomUUID(),
    ...{ threadId: null, parentId: null, direction: "out", leg: "participant" },
    ...{ participant: null, kind: arrived ? "answer" : "text" },
    ...{ state: arrived ? "received" : sms ? "delivered" : "sent", reason: null },
    ...{ segments: sms ? 1 : 0, currency: sms ? "USD" : "" },
    estimateMicros: sms ? (arrived ? 8_300 : 17_000) : 0,
    ...{ priceMicros: null, source: arrived ? "mailbox" : "web", agent: null },
    ...{ needsReview: false, effect: null, outcomes: [], email: null, origin: null, version: 1 },
    acceptedUtc: patch.createdUtc,
    deliveredUtc: sms && !arrived ? patch.createdUtc : null,
    ...patch,
  };
}

// What DayByDay did with a message in one step.
export const outcome = (
  stage: string,
  status: string,
  actor: string,
  utc: string,
  more: Partial<Schema["MessageOutcomeDto"]> = {},
): Schema["MessageOutcomeDto"] => ({
  ...{ stage, status, actor, agent: null, reason: null, itemKind: null, itemId: null },
  ...{ startedUtc: utc, finishedUtc: utc },
  ...more,
});

// What a message did in the planner. The page gets the title and the times that the record has now.
export const effect = (
  result: string,
  more: Partial<Schema["MessageEffectDto"]> = {},
): Schema["MessageEffectDto"] => ({
  ...{ outcome: result, itemKind: null, itemId: null, title: null },
  ...{ startUtc: null, endUtc: null, date: null, location: null, change: null, offer: null },
  ...more,
});
export const suggested = (item: Link, change: Partial<Change>) =>
  effect("suggested", {
    ...item,
    change: {
      ...{ version: "", startUtc: null, endUtc: null, date: null, location: null, note: null },
      ...change,
    },
  });

export const sameItem = (a: { itemKind: string | null; itemId: string | null }, b: Link) =>
  a.itemKind === b.itemKind && a.itemId === b.itemId;
export const isAbout = (row: Conversation, item: Link) =>
  sameItem(row, item) || row.links.some((link) => sameItem(link, item));

// A message that waits for its turn. The page sees it pending before everything that waits goes out at once.
export function post(row: Conversation, sent: Message): Schema["MessageSendResultDto"] {
  row.messages.push(sent);
  row.updatedUtc = sent.createdUtc;
  return { messageId: sent.id, threadId: row.id, state: sent.state, reason: null, message: null };
}
