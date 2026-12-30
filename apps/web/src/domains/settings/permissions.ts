// What each MCP permission lets an assistant do, in the words a person reads.
export const permissions = new Map([
  ["planning:read", "Read tasks and events"],
  ["planning:write", "Create, edit and delete tasks and events"],
  ["memory:read", "Read questions, answers and tags in your memory"],
  ["memory:write", "Create, edit and delete questions, answers and shared tags in your memory"],
  ["activity:read", "Read the activity log"],
  ["activity:write", "Add details to logged interactions"],
  ["mail:read", "Search and read messages, conversations, drafts, labels and files"],
  ["mail:send", "Send email from your connected mailbox, move email to Trash and delete drafts"],
  ["mail:write", "Write drafts and manage labels, stars, archive and read status"],
  ["sms:read", "Read your text messages and the names of the people you text"],
  ["sms:write", "Write drafts of text messages, also to new numbers. A draft is not sent"],
  ["sms:send", "Send text messages to other people, in your name and at your cost"],
]);

// Assistants ask for every permission there is. These act in the user's name or show what other people wrote on a phone,
// so only the user selects them. Each has the words that say what the assistant asked for.
export const manual = new Map([
  ["mail:send", "send and delete email"],
  ["sms:read", "read your text messages"],
  ["sms:write", "write drafts of text messages"],
  ["sms:send", "send text messages"],
]);

// "a", "a and b" or "a, b and c".
export const listed = (words: string[]) =>
  words.length < 2 ? (words[0] ?? "") : words.slice(0, -1).join(", ") + " and " + words.at(-1);
