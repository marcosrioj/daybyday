// What each MCP permission lets an assistant do, in the words a person reads.
export const permissions = new Map([
  ["planning:read", "Read tasks and events"],
  ["planning:write", "Create, edit and delete tasks and events"],
  ["memory:read", "Read questions, answers and tags in your memory"],
  ["memory:write", "Create, edit and delete questions, answers and shared tags in your memory"],
  ["activity:read", "Read the activity log"],
  ["activity:write", "Add details to logged interactions"],
  [
    "messages:email:read",
    "Search and read messages, conversations, drafts, labels and files in email",
  ],
  [
    "messages:email:send",
    "Send email from your connected mailbox, move email to Trash and delete drafts",
  ],
  [
    "messages:email:write",
    "Write email drafts, link records and manage labels, stars, archive and read status",
  ],
  [
    "messages:reprocess",
    "Run message decisions again, including paid AI calls, planner changes and replies",
  ],
  ["messages:sms:read", "Read your text messages and the names of the people you text"],
  ["messages:sms:write", "Write drafts of text messages, also to new numbers. A draft is not sent"],
  ["messages:sms:send", "Send text messages to other people, in your name and at your cost"],
]);

// Assistants ask for every permission there is. These act in the user's name or show what other people wrote on a phone,
// so only the user selects them. Each has the words that say what the assistant asked for.
export const manual = new Map([
  ["messages:email:send", "send and delete email"],
  ["messages:reprocess", "run message decisions again"],
  ["messages:sms:read", "read your text messages"],
  ["messages:sms:write", "write drafts of text messages"],
  ["messages:sms:send", "send text messages"],
]);

// "a", "a and b" or "a, b and c".
export const listed = (words: string[]) =>
  words.length < 2 ? (words[0] ?? "") : words.slice(0, -1).join(", ") + " and " + words.at(-1);
