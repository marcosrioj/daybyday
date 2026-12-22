// What each MCP permission lets an assistant do, in the words a person reads.
export const permissions = new Map([
  ["planning:read", "Read tasks and events"],
  ["planning:write", "Create, edit and delete tasks and events"],
  ["knowledge:read", "Read questions, answers and tags for decisions"],
  ["knowledge:write", "Create, edit and delete questions, answers and shared tags"],
  ["activity:read", "Read the activity log"],
  ["activity:write", "Add details to logged interactions"],
  ["mail:read", "Search and read messages, conversations, drafts, labels and files"],
  ["mail:send", "Send email, replies, forwards and drafts from your connected mailbox"],
  ["mail:write", "Manage drafts, labels, stars, archive, Trash and read status"],
]);
