import type {
  Message,
  MessageAccountStatus,
  MessagePerson,
  Schema,
} from "../src/shared/types/contracts";
import {
  message,
  outcome,
  refuse,
  type Channel,
  type Conversation,
  type Link,
  type Room,
} from "./message-data";
import { desk, googleId, kim, letterOf, postboxId, robin, type Letter } from "./message-samples";

const keepingNotice = "2026-12-31";
const everything = [
  ...["send", "reply", "forward", "drafts", "attachments", "search"],
  ...["labels", "organize", "trash", "capture", "import", "reminders"],
];
type File = Schema["EmailPreviewFileDto"];
type Mailbox = Omit<MessageAccountStatus, "account" | "messages" | "import"> & {
  id: string;
  provider: string;
  address: string;
  import: Schema["MailboxImportDto"] | null;
};
// Everything of an email that is not out yet.
type Content = {
  accountId: string;
  kind: string;
  to: string[];
  cc: string[];
  bcc: string[];
  subject: string;
  text: string;
  quoted: string;
  files: File[];
  parentId: string | null;
  item?: Link;
};

// The address between the brackets, or the whole text when it has none.
const addressOf = (writer: string) => writer.match(/<(.+)>/)?.[1] ?? writer;
const nameOf = (writer: string) => writer.replace(/\s*<.+>/, "") || addressOf(writer);
const again = (prefix: string, subject: string) =>
  new RegExp("^" + prefix, "i").test(subject) ? subject : `${prefix} ${subject}`;
// Stands for the approval of exactly this email, which another one does not have.
function approvalOf(email: unknown) {
  let hash = 7;
  for (const char of JSON.stringify(email)) hash = (hash * 31 + char.charCodeAt(0)) % 1_000_000_007;
  return String(hash).padStart(32, "0");
}
const filesOf = (attachments?: Schema["EmailAttachmentDto"][] | null): File[] =>
  (attachments ?? []).map(({ fileName, contentType, base64, text }) => ({
    fileName: fileName ?? "file",
    contentType: contentType ?? "application/octet-stream",
    size: base64 ? Math.floor((base64.length * 3) / 4) : (text?.length ?? 0),
  }));

// Two mailboxes in memory. The second one stands for a mail service that can do less.
export function demoEmail(
  room: Room,
  on: boolean,
  { own, second, waiting }: { own: string; second: string; waiting: Record<string, Letter[]> },
) {
  const { at, now, conversations } = room;
  const counts = { checked: 0, skipped: 0, ignored: 0, created: 0, failed: 0 };
  const mailboxes: Mailbox[] = on
    ? [
        {
          ...{ id: googleId, provider: "google", address: own, connected: true, problem: null },
          ...{ can: everything, blocked: [], keptUtc: at(-20, "18:00"), keptNoticeOld: false },
          ...{ watchedUntilUtc: at(5, "18:00"), checkedUtc: at(0, "17:31"), error: null },
          ...{ ...counts, checked: 4, skipped: 1, import: null },
        },
        {
          ...{ id: postboxId, provider: "postbox", address: second, connected: true },
          ...{ problem: null, keptUtc: null, keptNoticeOld: false, watchedUntilUtc: null },
          ...{ checkedUtc: null, error: null, ...counts, import: null },
          can: everything.filter((name) => !["labels", "organize", "trash"].includes(name)),
          blocked: ["labels", "organize", "trash"].map((name) => ({ name, reason: "unsupported" })),
        },
      ]
    : [];
  const people = new Map<string, MessagePerson>(
    (on
      ? [
          [robin, "Robin Guest", "robin@example.invalid"],
          [kim, "Kim Sample", "kim@example.invalid"],
          [desk, "Museum Desk", "desk@example.invalid"],
        ]
      : []
    ).map(([id, name, address]) => [id, { id, channel: "email", name, address, blocked: false }]),
  );
  const drafts = new Map<string, Content>();
  const mailbox = (id?: string | null) => mailboxes.find((row) => row.id === id);
  const accountOf = ({ id, provider, address }: Pick<Mailbox, "id" | "provider" | "address">) => ({
    ...{ id, channel: "email", provider, label: address, sender: address },
  });

  function person(writer: string) {
    const address = addressOf(writer);
    const known = [...people.values()].find((row) => row.address === address);
    if (known) return known;
    const id = crypto.randomUUID();
    const added = { id, channel: "email", name: nameOf(writer), address, blocked: false };
    people.set(id, added);
    return added;
  }

  function preview(content: Content): Schema["EmailPreviewDto"] {
    const from = mailbox(content.accountId)!;
    const { to, cc, bcc, subject, text, files, quoted } = content;
    const blocked = to.concat(cc, bcc).some((address) => person(address).blocked);
    const email = {
      ...{ account: accountOf(from), from: from.address, to, cc, bcc, subject, text },
      ...{ quotes: !!quoted, files },
      problem: blocked ? "blocked" : to.length + cc.length + bcc.length ? null : "no_recipient",
    };
    return { ...email, approval: approvalOf(email) };
  }
  const shown = (content: Content): Schema["MessagePreviewResultDto"] => ({
    ...{ channel: "email", sms: null, email: preview(content) },
  });

  function open(content: Content): Conversation {
    const first = content.item;
    const row: Conversation = {
      ...{ id: crypto.randomUUID(), channel: "email", accountId: content.accountId },
      ...{ kind: "guest", title: content.subject || null, startUtc: null, links: [] },
      ...{ itemKind: first?.itemKind ?? null, itemId: first?.itemId ?? null },
      people: content.to.map((address) => person(address).id),
      ...{ state: "open", confirmedUtc: null, needsReview: false, unread: 0 },
      ...{ updatedUtc: now(), messages: [] },
    };
    conversations.unshift(row);
    return row;
  }
  // One message of the user, as a draft or on its way.
  function write(row: Conversation, content: Content, state: string) {
    const { to, cc, bcc, subject, text, quoted, files, kind, parentId } = content;
    const written = message({
      ...{ channel: "email", threadId: row.id, parentId, kind, text, state, createdUtc: now() },
      acceptedUtc: state === "draft" ? null : now(),
      email: letterOf({
        ...{ subject, from: mailbox(content.accountId)!.address, to, cc, bcc, quoted },
        files: files.map((file) => ({ id: crypto.randomUUID(), ...file })),
        link: null,
      }),
    });
    row.messages.push(written);
    row.updatedUtc = written.createdUtc;
    return written;
  }

  // The mailbox that writes: the chosen one, or the only one. The user chooses between several.
  function sender(accountId?: string | null) {
    const able = mailboxes.filter((row) => row.connected);
    const found = accountId ? mailbox(accountId) : able.length === 1 ? able[0] : undefined;
    return found?.connected ? found : refuse("message_account_required");
  }
  // The answer to a message goes to its writer, or to everybody that it names apart from the mailbox itself.
  function answer(
    row: Conversation,
    parent: Message,
    text: string,
    options: Partial<Schema["EmailReplyOptionsDto"]> = {},
  ): Content {
    const { from, replyTo, to, cc, subject } = parent.email!;
    const me = mailbox(row.accountId)!.address;
    const back = parent.direction === "in" ? (replyTo.length ? replyTo : [addressOf(from)]) : to;
    const others = to.concat(cc).map(addressOf);
    const more = options.replyAll ? others.filter((one) => one !== me && !back.includes(one)) : [];
    return {
      ...{ accountId: row.accountId, kind: "reply", to: back, cc: more.concat(options.cc ?? []) },
      ...{ bcc: options.bcc ?? [], subject: again("Re:", subject), text, parentId: parent.id },
      ...{
        quoted: options.quote === false ? "" : parent.text,
        files: filesOf(options.attachments),
      },
    };
  }

  // Shows the email first, and sends only what the approval is for.
  function send(content: Content, approval?: string | null, only = false, row?: Conversation) {
    const final = shown(content);
    if (only)
      return Response.json({
        ...{ messageId: null, threadId: row?.id ?? null, state: "draft", reason: null },
        message: final,
      } satisfies Schema["MessageSendResultDto"]);
    if (final.email!.problem) return refuse("message_blocked");
    if (approval && approval !== final.email!.approval) return refuse("message_approval_changed");
    const place = row ?? open(content);
    const sent = write(place, content, "accepted");
    return Response.json({
      ...{ messageId: sent.id, threadId: place.id, state: sent.state, reason: null, message: null },
    } satisfies Schema["MessageSendResultDto"]);
  }

  async function arrive(box: Mailbox, { from, subject, text, found, nature = "person" }: Letter) {
    const writer = person(from);
    if (writer.blocked) return void (box.skipped = Number(box.skipped) + 1);
    const known = conversations.find(
      (row) => row.accountId === box.id && again("Re:", row.title ?? "") === subject,
    );
    const row = known ?? open({ ...none(box.id), subject, to: [from] });
    const time = now();
    const arrived = message({
      ...{ channel: "email", threadId: row.id, direction: "in", participant: writer.name, text },
      ...{ createdUtc: time, outcomes: [outcome("intake", "saved", "rule", time)] },
      email: letterOf({
        ...{ subject, from, to: [box.address], nature, seen: false, inbox: true },
        ...(!box.can.includes("organize") && { link: null }),
      }),
    });
    row.messages.push(arrived);
    row.updatedUtc = time;
    row.unread++;
    await room.sort(row, arrived, found);
    const last = arrived.outcomes.at(-1)!.status;
    if (last === "created") box.created = Number(box.created) + 1;
    if (last === "ignored") box.ignored = Number(box.ignored) + 1;
  }
  const none = (accountId: string): Content => ({
    ...{ accountId, kind: "text", to: [], cc: [], bcc: [], subject: "", text: "" },
    ...{ quoted: "", files: [], parentId: null },
  });

  // A copy of earlier mail goes on by one part whenever the page looks.
  function advance({ import: copy }: Mailbox) {
    if (!copy || copy.finishedUtc) return;
    if (copy.phase === "messages") Object.assign(copy, { phase: "drafts", found: 12, saved: 9 });
    else if (copy.phase === "drafts") Object.assign(copy, { phase: "records", skipped: 2 });
    else Object.assign(copy, { state: "done", missing: 1, linked: 3, finishedUtc: now() });
  }

  async function handle(request: Request, [id, action]: string[]) {
    const box = mailbox(id);
    if (!box) return refuse("message_account_missing", 404);
    if (action === "keep") {
      const { keep, noticeVersion }: Schema["MailboxKeepRequestDto"] = await request.json();
      if (keep && noticeVersion !== keepingNotice) return refuse("message_notice_changed");
      box.keptUtc = keep ? (box.keptUtc ?? now()) : null;
      box.keptNoticeOld = false;
      if (!keep && box.import && !box.import.finishedUtc)
        Object.assign(box.import, { state: "cancelled", finishedUtc: now() });
    } else if (action === "check") {
      const letter = box.keptUtc ? waiting[id]?.shift() : undefined;
      Object.assign(box, { ...counts, checked: letter ? 1 : 0, checkedUtc: now() });
      if (letter) await arrive(box, letter);
    } else if (action === "import" && request.method === "POST") {
      const { sinceUtc, noticeVersion }: Schema["MailboxImportRequestDto"] = await request.json();
      if (noticeVersion !== keepingNotice) return refuse("message_notice_changed");
      if (!box.keptUtc) return refuse("email_not_kept");
      if (box.import && !box.import.finishedUtc) return refuse("email_import_running");
      box.import = {
        ...{ id: crypto.randomUUID(), state: "running", phase: "messages", sinceUtc },
        ...{ found: 0, saved: 0, known: 0, skipped: 0, missing: 0, linked: 0, failures: 0 },
        ...{ error: null, createdUtc: now(), finishedUtc: null },
      };
      return Response.json(box.import.id, { status: 201 });
    } else if (action === "import") {
      if (!box.import || box.import.finishedUtc) return refuse("email_import_missing", 404);
      Object.assign(box.import, { state: "cancelled", finishedUtc: now() });
    } else if (action === "messages") {
      box.keptUtc = null;
      for (const row of conversations.filter(({ accountId }) => accountId === id))
        conversations.splice(conversations.indexOf(row), 1);
    }
    return Response.json(true);
  }

  return {
    handle,
    accounts: () =>
      mailboxes.map((box) => {
        const { id, provider, address, import: copy, ...status } = box;
        const result = {
          account: accountOf({ id, provider, address }),
          ...status,
          import: copy && { ...copy },
          messages: conversations
            .filter(({ accountId }) => accountId === id)
            .reduce((sum, row) => sum + row.messages.length, 0),
        };
        advance(box);
        return result;
      }),
    // A new email without a conversation.
    compose({ email, approval, preview: only }: Schema["MessageComposeRequestDto"]) {
      const box = sender(email?.accountId);
      if (box instanceof Response || !email) return box as Response;
      const { to, cc, bcc, subject, body, attachments, itemKind, itemId } = email;
      const content: Content = {
        ...none(box.id),
        ...{ to, cc: cc ?? [], bcc: bcc ?? [], subject, text: body, files: filesOf(attachments) },
        ...(itemKind && itemId && { item: { itemKind, itemId } }),
      };
      return send(content, approval, only);
    },
    forward(row: Conversation, parent: Message, body: Schema["MessageForwardRequestDto"]) {
      const { files, subject } = parent.email!;
      const content: Content = {
        ...none(row.accountId),
        ...{ kind: "forward", to: body.to, cc: body.cc ?? [], bcc: body.bcc ?? [] },
        ...{ subject: again("Fwd:", subject), text: body.body ?? "", quoted: parent.text },
        ...{ parentId: parent.id },
        files: (body.includeAttachments === false ? [] : files).concat(
          filesOf(body.attachments).map((file) => ({ id: "", ...file })),
        ),
      };
      return send(content, body.approval, body.preview);
    },
    // Changes the flags of the email in the mailbox, as far as this mail service has them.
    change(row: Conversation, { email }: Message, change: Schema["MailboxChangeRequestDto"]) {
      if (!mailbox(row.accountId)?.can.includes("organize")) return refuse("message_unsupported");
      const { read, starred, archived, spam, trashed } = change;
      if (read != null) email!.seen = read;
      if (starred != null) email!.starred = starred;
      if (archived != null) email!.inbox = !archived;
      if (spam != null) Object.assign(email!, { spam, inbox: !spam });
      if (trashed != null) Object.assign(email!, { trashed, inbox: !trashed });
      return Response.json(true);
    },
    people: () => [...people.values()],
    block(id, blocked) {
      const known = people.get(id);
      if (known) known.blocked = blocked;
      return !!known;
    },
    number: () => null,
    problem: ({ accountId, kind, messages }) =>
      kind === "personal"
        ? "own_conversation"
        : !mailbox(accountId)?.connected
          ? "disconnected"
          : messages.some(({ state }) => state !== "draft")
            ? null
            : "nothing_to_answer",
    draft(_, saved) {
      const content = drafts.get(saved.id)!;
      return { text: content.text, includeTitle: false, preview: shown(content) };
    },
    create({ email }) {
      if (!email) return Promise.resolve(refuse("invalid_message", 422));
      const parent = conversations
        .flatMap(({ messages }) => messages)
        .find(({ id }) => id === email.replyToId);
      const thread = conversations.find(({ id }) => id === parent?.threadId);
      const box = sender(thread?.accountId ?? email.accountId);
      if (box instanceof Response) return Promise.resolve(box);
      const { cc, bcc, attachments, replyAll, itemKind, itemId } = email;
      const content: Content =
        thread && parent
          ? answer(thread, parent, email.body, { cc, bcc, attachments, replyAll })
          : {
              ...none(box.id),
              ...{ to: email.to ?? [], cc: cc ?? [], bcc: bcc ?? [], subject: email.subject ?? "" },
              ...{ text: email.body, files: filesOf(attachments) },
              ...(itemKind && itemId && { item: { itemKind, itemId } }),
            };
      const row = thread ?? open(content);
      const saved = write(row, content, "draft");
      drafts.set(saved.id, content);
      return Promise.resolve(
        Response.json(
          {
            ...{ id: saved.id, threadId: row.id, participantId: null, version: 1 },
            preview: shown(content),
          } satisfies Schema["MessageDraftResultDto"],
          { status: 201 },
        ),
      );
    },
    update(row, saved, { email }) {
      const content = drafts.get(saved.id);
      if (!email || !content) return refuse("message_draft_missing", 404);
      if (email.version !== saved.version) return refuse("revision_conflict");
      const { to, cc, bcc, subject, body, attachments } = email;
      Object.assign(content, {
        ...{ to: to ?? [], cc: cc ?? [], bcc: bcc ?? [], text: body },
        ...(subject != null && { subject }),
        ...(attachments && { files: filesOf(attachments) }),
      });
      Object.assign(saved.email!, { to: content.to, cc: content.cc, bcc: content.bcc });
      Object.assign(saved.email!, { subject: content.subject });
      Object.assign(saved, { text: body, version: Number(saved.version) + 1 });
      if (row.messages.length === 1) row.title = content.subject || null;
      row.updatedUtc = now();
      return Response.json({
        ...{ id: saved.id, threadId: row.id, participantId: null, version: saved.version },
        preview: shown(content),
      } satisfies Schema["MessageDraftResultDto"]);
    },
    release(row, saved, approval) {
      const content = drafts.get(saved.id);
      if (!content) return refuse("message_draft_missing", 404);
      if (preview(content).problem) return refuse("message_blocked");
      if (approval !== preview(content).approval) return refuse("message_approval_changed");
      row.messages = row.messages.filter((item) => item !== saved);
      drafts.delete(saved.id);
      return send(content, approval, false, row);
    },
    reply(row, { text, email, approval, preview: only }, parent) {
      const to = parent ?? row.messages.findLast(({ state }) => state !== "draft");
      return to
        ? send(answer(row, to, text, email ?? {}), approval, only, row)
        : refuse("message_missing", 404);
    },
  } satisfies Channel & Record<string, unknown>;
}
