export const sources = new Map([
  ["mcp", "MCP"],
  ["web", "Web"],
  ["mail", "Mail"],
  ["sms", "SMS"],
]);

// The channel of a change, followed by the assistant's name when one made it: "MCP - Claude".
export function sourceLabel({ source, agent }: { source: string; agent?: string | null }) {
  const channel = source?.trim();
  if (!channel) return "Unknown";
  const label = sources.get(channel.toLowerCase()) ?? channel;
  return agent ? `${label} - ${agent}` : label;
}
