// What each MCP permission lets an assistant do, in the words the owner reads.
export const permissions = new Map([
  ["planning:read", "Read Google tasks and events"],
  ["planning:write", "Create, edit and delete Google tasks and events"],
  ["knowledge:read", "Read questions, answers and tags for decisions"],
  ["knowledge:write", "Create, edit and delete questions, answers and shared tags"],
  ["activity:read", "Read the activity log"],
  ["activity:write", "Add details to logged interactions"],
  ["mail:read", "Search and read Gmail messages, conversations, drafts, labels and files"],
  ["mail:send", "Send email, replies, forwards and drafts from the connected Gmail account"],
  ["mail:write", "Manage Gmail drafts, labels, stars, archive, Trash and read status"],
]);
