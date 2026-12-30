import { defaultZone } from "../src/shared/constants/app";
import { asInstant, shift } from "../src/shared/lib/time";
import type { Message, Schema } from "../src/shared/types/contracts";
import {
  effect,
  message,
  outcome,
  suggested,
  type Clock,
  type Conversation,
  type Finding,
} from "./message-data";
import { company, phoneId, sam, stranger } from "./message-sms";

const id = (end: string) => "00000000-0000-4000-8000-0000000000" + end;
export const googleId = id("e1");
export const postboxId = id("e2");
export const robin = id("a5");
export const kim = id("a6");
export const desk = id("a7");

type Email = Schema["MessageEmailDto"];
export type Letter = {
  from: string;
  subject: string;
  text: string;
  nature?: string;
  found: Finding | null;
};

const blank = {
  ...{ title: null, itemKind: null, itemId: null, startUtc: null, links: [], people: [] },
  ...{ state: "open", confirmedUtc: null, needsReview: false, unread: 0, messages: [] },
} satisfies Partial<Conversation>;

// Text messages with a person about an event, the reminders to the user's own phone, somebody unknown, and a company whose
// text would change an event.
export function sampleTexts(today: string, { at }: Clock) {
  const text = (threadId: string, patch: Partial<Message> & Pick<Message, "text" | "createdUtc">) =>
    message({ channel: "sms", threadId, ...patch });
  const arrived = (threadId: string, time: string, words: string, patch: Partial<Message> = {}) =>
    text(threadId, {
      ...{ direction: "in", source: "sms", text: words, createdUtc: at(0, time) },
      outcomes: [
        outcome("intake", "saved", "rule", at(0, time)),
        outcome("reply", "filed", "rule", at(0, time)),
      ],
      ...patch,
    });
  const base = { ...blank, channel: "sms", accountId: phoneId } as const;
  const [first, second, third, fourth] = ["b1", "b2", "b3", "b4"].map(id);
  const delivery = { itemKind: "event", itemId: "delivery" };
  const conversations: Conversation[] = [
    {
      ...{ ...base, id: first, kind: "guest", people: [sam], needsReview: true, unread: 1 },
      ...{ title: "Life drawing class", itemKind: "event", itemId: "sketch" },
      ...{ startUtc: at(4, "21:00"), links: [{ itemKind: "task", itemId: "supplies" }] },
      updatedUtc: at(0, "16:20"),
      messages: [
        text(first, {
          kind: "invitation",
          text: "Dana Rivers: your appointment: Mon, 1:00 pm (Vancouver). Reply CONFIRM, or write your question. Reply STOP to opt out.",
          createdUtc: at(0, "16:00"),
        }),
        arrived(first, "16:19", "Could we do 3 pm?"),
        text(first, {
          ...{ leg: "owner", kind: "notification", state: "sent", deliveredUtc: null },
          text: "DayByDay: a participant wrote about Mon, 1:00 pm. Reply with your answer, or open DayByDay.",
          createdUtc: at(0, "16:20"),
        }),
      ],
    },
    {
      ...{ ...base, id: second, kind: "personal", updatedUtc: at(0, "15:00") },
      ...{ title: "Plan the weekend", itemKind: "task", itemId: "weekend" },
      messages: [
        text(second, {
          ...{ leg: "owner", kind: "reminder", createdUtc: at(0, "15:00") },
          text: "DayByDay reminder: a task for today. Reply DONE, or SNOOZE 30.",
        }),
      ],
    },
    {
      ...{ ...base, id: third, kind: "guest", people: [stranger], unread: 1 },
      updatedUtc: at(0, "14:40"),
      messages: [arrived(third, "14:40", "Hi, is this still the number of the drawing studio?")],
    },
    {
      ...{ ...base, id: fourth, kind: "guest", people: [company], links: [delivery] },
      ...{ needsReview: true, unread: 1, updatedUtc: at(0, "14:20") },
      messages: [
        arrived(
          fourth,
          "14:20",
          "Your art supplies arrive tomorrow between 2 and 4 pm. Leave them at the back door? Tell the driver.",
          {
            needsReview: true,
            effect: suggested(delivery, {
              startUtc: asInstant(shift(today, 1), "14:00", defaultZone),
              endUtc: asInstant(shift(today, 1), "16:00", defaultZone),
              note: "The driver asks whether to leave it at the back door.",
            }),
            outcomes: [
              outcome("intake", "saved", "rule", at(0, "14:20")),
              outcome("sorting", "suggested", "ai", at(0, "14:20"), delivery),
            ],
          },
        ),
      ],
    },
  ];
  const reviews: Message[] = [
    message({
      ...{ channel: "sms", direction: "in", leg: "owner", kind: "unmatched", source: "sms" },
      ...{ reason: "nothing_waits", needsReview: true, text: "Snooze 30" },
      createdUtc: at(0, "14:10"),
      outcomes: [outcome("reply", "unclear", "rule", at(0, "14:10"), { reason: "nothing_waits" })],
    }),
  ];
  return { conversations, reviews };
}

// The parts of an email around its text. An email that arrived has its place in the mailbox.
export const letterOf = (patch: Partial<Email>): Email => ({
  ...{ subject: "", from: "", replyTo: [], to: [], cc: [], bcc: [], nature: "person" },
  ...{ verified: true, kept: true, shortened: false, seen: true, starred: false, inbox: false },
  ...{ spam: false, trashed: false, missing: false, quoted: "", files: [] },
  ...{ remoteId: crypto.randomUUID(), remoteThreadId: null, remoteDraftId: null },
  link: "https://mail.example.invalid/sample",
  ...patch,
});

// Email about an event that somebody wants to move, an appointment that is not in the planner yet, a newsletter that is
// never sorted, and one that the user wrote from a second mailbox.
export function sampleEmails(today: string, { at }: Clock, own: string, second: string) {
  const [visit, museum, news, frames] = ["f1", "f2", "f3", "f4"].map(id);
  const email = { ...blank, channel: "email", accountId: googleId } as const;
  const walk = { itemKind: "event", itemId: "walk" };
  const time = (day: number, hour: string) => asInstant(shift(today, day), hour, defaultZone);
  const saved = (utc: string) => outcome("intake", "saved", "rule", utc);
  const conversations: Conversation[] = [
    {
      ...{
        ...email,
        id: visit,
        kind: "guest",
        people: [robin],
        ...walk,
        startUtc: time(0, "17:00"),
      },
      ...{ title: "Waterfront walk", needsReview: true, unread: 1, updatedUtc: at(0, "17:30") },
      messages: [
        message({
          ...{ channel: "email", threadId: visit, createdUtc: at(-1, "20:00") },
          text: "Hi Robin, we meet at the public market at five. Bring a warm coat.",
          email: letterOf({
            ...{ subject: "Waterfront walk", from: own, to: ["robin@example.invalid"] },
            cc: ["lee@example.invalid"],
          }),
        }),
        message({
          ...{ channel: "email", threadId: visit, direction: "in", participant: "Robin Guest" },
          ...{ createdUtc: at(0, "17:30"), needsReview: true },
          text: "Could we start at 6 pm instead? I finish work at half past five.",
          effect: suggested(walk, { startUtc: time(0, "18:00"), endUtc: time(0, "19:00") }),
          outcomes: [
            saved(at(0, "17:30")),
            outcome("reply", "filed", "rule", at(0, "17:30"), walk),
            outcome("sorting", "suggested", "ai", at(0, "17:31"), walk),
          ],
          email: letterOf({
            ...{ subject: "Re: Waterfront walk", from: "Robin Guest <robin@example.invalid>" },
            ...{ to: [own], cc: ["lee@example.invalid"], seen: false, inbox: true },
            quoted: "Hi Robin, we meet at the public market at five. Bring a warm coat.",
          }),
        }),
      ],
    },
    {
      ...{ ...email, id: museum, kind: "guest", people: [desk], title: "Your reservation" },
      ...{ needsReview: true, unread: 1, updatedUtc: at(0, "15:10") },
      messages: [
        message({
          ...{ channel: "email", threadId: museum, direction: "in", participant: "Museum Desk" },
          ...{ createdUtc: at(0, "15:10"), needsReview: true },
          text: "Your visit is booked for two people. Please show the attached ticket at the door.",
          effect: effect("offered", {
            ...{ itemKind: "event", title: "Museum visit" },
            startUtc: time(3, "14:00"),
            endUtc: time(3, "16:00"),
            location: "City museum",
            offer: {
              ...{ title: "Museum visit", notes: "Show the ticket at the door.", date: null },
              ...{ startUtc: time(3, "14:00"), endUtc: time(3, "16:00") },
              ...{ location: "City museum", zone: defaultZone },
            },
          }),
          outcomes: [
            saved(at(0, "15:10")),
            outcome("sorting", "offered", "ai", at(0, "15:10"), { itemKind: "event" }),
          ],
          email: letterOf({
            ...{ subject: "Your reservation", from: "Museum Desk <desk@example.invalid>" },
            ...{ to: [own], seen: false, inbox: true },
            files: [{ id: id("ff"), fileName: "ticket.txt", contentType: "text/plain", size: 14 }],
          }),
        }),
      ],
    },
    {
      ...{ ...email, id: news, kind: "guest", title: "New charcoal in the shop" },
      updatedUtc: at(0, "13:00"),
      messages: [
        message({
          ...{ channel: "email", threadId: news, direction: "in", createdUtc: at(0, "13:00") },
          text: "Our new charcoal is here. Visit us this week.",
          outcomes: [outcome("intake", "skipped", "rule", at(0, "13:00"), { reason: "list" })],
          email: letterOf({
            ...{ subject: "New charcoal in the shop", from: "Paint Shop <news@example.invalid>" },
            ...{ to: ["readers@example.invalid"], nature: "list", inbox: true },
          }),
        }),
      ],
    },
    {
      ...{ ...email, id: frames, accountId: postboxId, kind: "guest", people: [kim] },
      ...{ title: "Frames for the show", updatedUtc: at(-2, "18:00") },
      messages: [
        message({
          ...{ channel: "email", threadId: frames, createdUtc: at(-2, "18:00") },
          text: "Hello Kim, are the frames ready?",
          email: letterOf({
            ...{ subject: "Frames for the show", from: second, to: ["kim@example.invalid"] },
            link: null,
          }),
        }),
      ],
    },
  ];
  // What the next look at each mailbox finds.
  const waiting: Record<string, Letter[]> = {
    [googleId]: [
      {
        from: "Community Centre <centre@example.invalid>",
        subject: "Drawing workshop",
        text: "The drawing workshop is next Friday at 10 am in room 2.",
        found: {
          itemKind: "event",
          offer: {
            ...{ title: "Drawing workshop", location: "Room 2" },
            ...{ startUtc: time(8, "10:00"), endUtc: time(8, "11:00") },
          },
        },
      },
      {
        from: "Lee Sample <lee@example.invalid>",
        subject: "Easel",
        text: "Please return the easel by Friday.",
        found: { itemKind: "task", offer: { title: "Return the easel", date: shift(today, 1) } },
      },
    ],
    [postboxId]: [
      {
        from: "Kim Sample <kim@example.invalid>",
        subject: "Invoice for the frames",
        text: "Please pay the framing invoice by Friday.",
        found: {
          itemKind: "task",
          offer: { title: "Pay the framing invoice", date: shift(today, 1) },
        },
      },
      {
        from: "Kim Sample <kim@example.invalid>",
        subject: "Second frame",
        text: "Please choose the colour of the second frame.",
        found: { itemKind: "task", offer: { title: "Choose the colour of the second frame" } },
      },
    ],
  };
  return { conversations, waiting };
}
