import type { McpSettings, Schema } from "../src/shared/types/contracts";
import type { demoActivity } from "./activity";

type Record = ReturnType<typeof demoActivity>["recordChange"];

// Two sample assistants: one that uses DayByDay as its central memory and one that was asked and has no answer yet.
export function demoAssistants(today: string, record: Record) {
  let connections: Schema["OAuthConnectionDto"][] = [
    {
      id: "00000000-0000-4000-8000-00000000000a",
      clientName: "Claude",
      scopes: ["planning:read", "planning:write", "knowledge:read", "knowledge:write"],
      createdUtc: today + "T15:00:00Z",
      lastUsedUtc: today + "T16:00:00Z",
      centralMemory: true,
      centralMemoryAskedUtc: today + "T15:00:00Z",
    },
    {
      id: "00000000-0000-4000-8000-00000000000b",
      clientName: "ChatGPT",
      scopes: ["planning:read", "knowledge:read", "knowledge:write"],
      createdUtc: today + "T14:00:00Z",
      lastUsedUtc: null,
      centralMemory: null,
      centralMemoryAskedUtc: null,
    },
  ];
  const audit: Schema["OAuthAuditDto"][] = [
    {
      timeUtc: today + "T15:00:00Z",
      event: "memory_confirmed",
      clientName: "Claude",
      detail: "approval",
    },
    { timeUtc: today + "T15:00:00Z", event: "approved", clientName: "Claude", detail: "" },
  ];
  let settings: McpSettings = { rules: "", askDays: 30 };
  const interval = (days: number | string) => (Number(days) ? `${days} days` : "Never");

  return async function assistants(request: Request): Promise<Response> {
    const { pathname: path } = new URL(request.url);
    const now = new Date().toISOString();
    if (path === "/api/mcp-access/settings") {
      if (request.method === "PUT") {
        const next: McpSettings = await request.json();
        const saved = { rules: next.rules.trim(), askDays: next.askDays };
        record(
          "mcp_settings_update",
          "assistants",
          { Rules: settings.rules, "Ask again after a No": interval(settings.askDays) },
          { Rules: saved.rules, "Ask again after a No": interval(saved.askDays) },
        );
        settings = saved;
        return Response.json(true);
      }
      return Response.json(settings);
    }
    if (path === "/api/oauth/audit") return Response.json({ items: audit });
    if (path === "/api/oauth/connections") return Response.json({ items: connections });
    const [, id, answer] =
      path.match(/^\/api\/oauth\/connections\/([^/]+)(\/central-memory)?$/) ?? [];
    const item = connections.find((connection) => connection.id === id);
    if (!item) return Response.json({ errorCode: "oauth_connection_missing" }, { status: 404 });
    if (answer && request.method === "PUT") {
      const { confirmed }: Schema["CentralMemoryRequestDto"] = await request.json();
      Object.assign(item, { centralMemory: confirmed, centralMemoryAskedUtc: now });
      audit.unshift({
        timeUtc: now,
        event: confirmed ? "memory_confirmed" : "memory_declined",
        clientName: item.clientName,
        detail: "settings",
      });
      return Response.json(true);
    }
    if (!answer && request.method === "DELETE") {
      connections = connections.filter((connection) => connection !== item);
      audit.unshift({ timeUtc: now, event: "revoked", clientName: item.clientName, detail: "" });
      return Response.json(true);
    }
    return Response.json({}, { status: 501 });
  };
}
