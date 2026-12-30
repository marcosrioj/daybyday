import type { OpenAiStatus, Schema, Session } from "../src/shared/types/contracts";
import { demoSmsAdmin } from "./message-admin";
import { demoClock, refuse } from "./message-data";

type Variable = Schema["VariableDto"];

// A sample of each group in the catalogue, including values supplied by the host.
function sampleVariables(messages: boolean) {
  const group =
    (group: string) =>
    (
      name: string,
      kind: string,
      value: string,
      summary: string,
      options?: Partial<Variable>,
    ): Variable => ({
      ...{ name, group, kind, summary, value, default: value, source: "default" },
      ...{ min: 0, max: 100_000, choices: [], updatedUtc: null },
      ...options,
    });
  const signup = group("Sign-up");
  const sync = group("Task and calendar sync");
  const ai = group("OpenAI");
  const sms = group("Text messages");
  const efforts = ["none", "minimal", "low", "medium", "high", "xhigh", "max"];
  return [
    signup("ENV_SIGNUP", "flag", "1", "Allow anyone with a verified email to sign up."),
    signup(
      "ENV_MAX_USERS",
      "count",
      "0",
      "Account limit including disabled accounts. 0 removes it.",
    ),
    signup("ENV_SIGNUPS_PER_HOUR", "count", "0", "New accounts per hour. Set 0 for no limit."),
    group("User limits")("ENV_USER_TASKS", "count", "20000", "Tasks per person.", {
      max: 10_000_000,
    }),
    group("Email attachments")("ENV_MAIL_FILES", "count", "10", "Files per email or draft.", {
      min: 1,
      max: 50,
    }),
    group("Assistant access")("ENV_OAUTH", "flag", "1", "Allow assistants to connect with OAuth."),
    sync("ENV_SYNC", "flag", "1", "Sync connected accounts in both directions."),
    sync("ENV_SYNC_WEBHOOK", "address", "", "Public address for calendar notifications."),
    group("Gmail notifications")("ENV_GMAIL_TOPIC", "name", "", "Pub/Sub topic for new mail."),
    ai("ENV_OPENAI_MODEL", "name", "", "Model for reading and sorting messages.", {
      source: "environment",
      value: "sample-model",
    }),
    ai("ENV_OPENAI_REASONING", "choice", "", "Reasoning level for each message.", {
      choices: ["", ...efforts],
      source: "environment",
      value: "low",
    }),
    ai("ENV_OPENAI_SMS_MODEL", "name", "", "Leave blank to use the email model."),
    ai("ENV_OPENAI_SMS_REASONING", "choice", "", "Leave blank to use the email reasoning level.", {
      choices: ["", "default", ...efforts],
    }),
    ai("ENV_OPENAI_REPLIES_DAILY", "count", "200", "Replies read per person each day.", {
      max: 10_000,
    }),
    ai("ENV_OPENAI_SORTING_DAILY", "count", "1000", "Messages sorted per person each day.", {
      max: 10_000,
    }),
    ai("ENV_OPENAI_SMS_SORTING_DAILY", "count", "200", "Text messages within the sorting limit.", {
      max: 10_000,
    }),
    ai("ENV_OPENAI_SENDER_DAILY", "count", "20", "Messages sorted from one sender each day.", {
      max: 1_000,
    }),
    sms("ENV_SMS_MODE", "choice", "disabled", "All messages stay in this demo.", {
      choices: ["disabled", "simulation", "live"],
      ...(messages && { source: "environment", value: "simulation" }),
    }),
    sms("ENV_SMS_STOP", "flag", "0", "Stop every text message at once."),
    sms("ENV_SMS_BUDGET", "count", "1000", "Monthly budget in cents.", { min: 1, max: 10_000_000 }),
    sms("ENV_SMS_USER_DAILY", "count", "30", "Text messages sent per person each day.", {
      min: 1,
      max: 1_000,
    }),
  ];
}

export function demoAdmin(today: string, session: Session, messages: boolean) {
  const clock = demoClock(today);
  const { at, now } = clock;
  const users: Schema["UserDto"][] = ["demo", "alex", "sam", "taylor", "robin"].map(
    (name, index) => ({
      id: "00000000-0000-4000-8000-0000000000d" + (index + 1),
      email: name + "@example.invalid",
      role: index ? "user" : "admin",
      createdUtc: at(-40 + index * 6, "13:00"),
      lastSeenUtc: index === 3 ? null : at(-index, "10:00"),
      disabledUtc: index === 4 ? at(-1, "16:00") : null,
    }),
  );
  const storage = {
    provider: "s3",
    location: "storage.example.invalid",
    bucket: "daybyday",
    configured: true,
    reachable: true,
    problem: null,
    areas: [
      { name: "attachments", objects: 86, bytes: 157_286_400, unreferenced: 2 },
      { name: "backups", objects: 12, bytes: 92_274_688, unreferenced: 0 },
      { name: "messages", objects: 5, bytes: 3_604_480, unreferenced: 0 },
    ],
  } satisfies Schema["StorageDto"];
  const defaults = sampleVariables(messages);
  const saved = new Map<string, { value: string; updatedUtc: string }>([
    ["ENV_MAX_USERS", { value: "25", updatedUtc: at(-4, "10:00") }],
    ["ENV_SIGNUPS_PER_HOUR", { value: "5", updatedUtc: at(-2, "12:10") }],
  ]);
  const value = (name: string) =>
    saved.get(name)?.value ?? defaults.find((item) => item.name === name)!.value;
  const host = {
    get mode() {
      return value("ENV_SMS_MODE");
    },
    get stopped() {
      return value("ENV_SMS_STOP") === "1";
    },
    get limitMicros() {
      return Number(value("ENV_SMS_BUDGET")) * 10_000;
    },
  };
  const sms = demoSmsAdmin(today, clock, host, users);

  async function handle(request: Request): Promise<Response> {
    const { pathname: path, searchParams } = new URL(request.url);
    const { method } = request;
    if (path === "/api/openai" && method === "GET") {
      const email = {
        ready: true,
        problem: null,
        model: value("ENV_OPENAI_MODEL"),
        effort: value("ENV_OPENAI_REASONING"),
      };
      const effort = value("ENV_OPENAI_SMS_REASONING") || email.effort;
      return Response.json({
        email,
        sms: {
          ...email,
          model: value("ENV_OPENAI_SMS_MODEL") || email.model,
          effort: effort === "default" ? null : effort,
        },
      } satisfies OpenAiStatus);
    }
    if (session.role !== "admin") return refuse("admin_only", 403);
    const signupOpen = value("ENV_SIGNUP") === "1";
    if (path === "/api/admin/overview" && method === "GET")
      return Response.json({
        users: users.length,
        disabledUsers: users.filter((user) => user.disabledUtc).length,
        assistantConnections: 7,
        signupOpen,
        oAuthEnabled: value("ENV_OAUTH") === "1",
        syncEnabled: value("ENV_SYNC") === "1",
        savedVariables: saved.size,
        storage,
        deployment: {
          webOrigin: "https://day.example.invalid",
          mcpOrigin: "https://mcp.example.invalid",
          mcpPort: 8081,
        },
      } satisfies Schema["AdminOverviewDto"]);
    if (path === "/api/users" && method === "GET")
      return Response.json({
        items: users,
        signupOpen,
        maxUsers: Number(value("ENV_MAX_USERS")),
        signupsPerHour: Number(value("ENV_SIGNUPS_PER_HOUR")),
      } satisfies Schema["UserPageDto"]);
    const person = path.match(/^\/api\/users\/([^/]+)(?:\/(disabled|role))?$/);
    if (person) {
      const user = users.find((row) => row.id === person[1]);
      if (!user) return refuse("user_missing", 404);
      const next = { ...user };
      if (person[2] === "role" && method === "PUT") next.role = (await request.json()).role;
      else if (person[2] === "disabled" && method === "POST")
        next.disabledUtc = searchParams.get("value") === "true" ? now() : null;
      else if (person[2] || method !== "DELETE") return refuse("not_supported", 501);
      const active = (row: Schema["UserDto"]) => row.role === "admin" && !row.disabledUtc;
      if (
        (method === "DELETE" || !active(next)) &&
        !users.some((row) => row !== user && active(row))
      )
        return refuse("last_admin");
      if (method === "DELETE") users.splice(users.indexOf(user), 1);
      else Object.assign(user, next);
      if (session.email === user.email) {
        session.authenticated = method !== "DELETE" && !user.disabledUtc;
        session.role = session.authenticated ? user.role : null;
      }
      return Response.json(true);
    }
    if (path === "/api/admin/storage" && method === "GET") return Response.json(storage);
    const sweep = path.match(/^\/api\/admin\/storage\/([^/]+)\/sweep$/);
    if (sweep && method === "POST") {
      const area = storage.areas.find((row) => row.name === sweep[1]);
      if (!area) return refuse("storage_area_missing", 404);
      area.objects -= area.unreferenced;
      area.bytes -= area.unreferenced * 524_288;
      area.unreferenced = 0;
      return Response.json(true);
    }
    if (path === "/api/admin/variables" && method === "GET")
      return Response.json({
        items: defaults.map((item) =>
          saved.has(item.name) ? { ...item, ...saved.get(item.name), source: "database" } : item,
        ),
      } satisfies Schema["VariablePageDto"]);
    const setting = path.match(/^\/api\/admin\/variables\/([^/]+)$/);
    if (setting && (method === "PUT" || method === "DELETE")) {
      const item = defaults.find((row) => row.name === setting[1]);
      if (!item) return refuse("variable_missing", 404);
      if (method === "DELETE") saved.delete(item.name);
      else {
        const { value }: Schema["VariableValueDto"] = await request.json();
        if (item.name === "ENV_OPENAI_MODEL" && !value.trim())
          return refuse("variable_invalid", 422);
        saved.set(item.name, { value, updatedUtc: now() });
      }
      return Response.json(true);
    }
    if (/^\/api\/admin\/messages\/sms(\/|$)/.test(path))
      return sms(request, path.split("/").slice(5));
    return refuse("not_supported", 501);
  }
  return { handle, host };
}
