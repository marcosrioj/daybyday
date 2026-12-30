import type { Schema, SmsAdmin, SmsLine } from "../src/shared/types/contracts";
import { refuse, type Clock } from "./message-data";

// The service numbers and the settings of text messages for an admin, who sees no message, person or whole number.
export function demoSmsAdmin(today: string, { at, now }: Clock, on: boolean) {
  const host = { mode: on ? "simulation" : "disabled", stopped: false };
  let lines: SmsLine[] = [
    {
      ...{ id: "00000000-0000-4000-8000-0000000000c1", provider: "simulated" },
      ...{ label: "Studio number", maskedNumber: "+1 ••• ••• 0100", status: "active" },
      ...{ generation: 1, registration: "not_required", registrationReference: "Simulation" },
      ...{ registrationCheckedUtc: null, optOutReady: true, optOutCheckedUtc: null },
      ...{ quarantineUntilUtc: null, lastInboundUtc: at(0, "16:19"), lastStatusUtc: null },
      assignment: {
        ...{ userId: "00000000-0000-4000-8000-0000000000d1", email: "demo@example.invalid" },
        ...{ createdUtc: at(-3, "16:00"), suspended: false },
      },
      version: 1,
    },
  ];
  const checks = [
    ["credentials", "The host has the account ID and an API key of the provider."],
    ["signing", "The host has the secret that checks what the provider sends."],
    ["hostname", "The installation has a public address for the provider."],
    ["installation", "The installation has a name, and nothing is held after a restore."],
    ["verify_service", "The service for one-time codes is set."],
    ["line", "An active service number of the provider is saved."],
    ["registration", "Every active number has a recorded registration."],
    ["opt_out", "The opt-out answers of every active number were checked."],
    ["budget", "The budget of this month pays for another message."],
    ["mode", "Text messages are in live mode."],
  ];
  const usage: [string, number, number][] = [
    ["carrier", 6, 52_200],
    ["inbound", 2, 16_600],
    ["number", 1, 1_150_000],
    ["outbound", 6, 49_800],
  ];
  const overview = (): SmsAdmin => ({
    ...{ mode: host.mode, stopped: host.stopped, held: false, lines },
    checks: checks.map(([code, summary]) => ({
      ...{ code, summary },
      ready: ["hostname", "installation", "budget"].includes(code),
    })),
    endpoints: {
      inboundUrl: "https://mcp.example.invalid/api/sms/inbound",
      statusUrl: "https://mcp.example.invalid/api/sms/status/{attemptRef}",
    },
    backlog: { queued: 1, received: 0, uncertain: 1, oldestUtc: at(0, "16:21") },
    errors: [{ reason: "unreachable", code: 30003, count: 2, lastUtc: at(-1, "18:30") }],
    spending: {
      ...{ currency: "USD", limitMicros: 10_000_000, spentMicros: 1_286_300, exhausted: false },
    },
    usage: usage.map(([category, units, estimatedMicros]) => ({
      ...{ month: today.slice(0, 7), provider: "simulated", category, currency: "USD" },
      ...{ units, estimatedMicros, actualMicros: 0 },
    })),
  });

  async function assign(request: Request, line: SmsLine) {
    if (request.method === "DELETE") {
      const generation = Number(line.generation) + 1;
      Object.assign(line, {
        ...{ assignment: null, generation, quarantineUntilUtc: at(90, "16:00") },
      });
      return Response.json(true);
    }
    const { userId, suspended }: Schema["SmsAssignmentRequestDto"] = await request.json();
    line.assignment = {
      ...{ userId, email: "demo@example.invalid", createdUtc: now() },
      suspended: suspended ?? false,
    };
    return Response.json(true);
  }

  async function handle(request: Request, [area, id, part]: string[]): Promise<Response> {
    const { method } = request;
    if (!area) return Response.json(overview());
    if (["maintenance", "release", "charges"].includes(area)) return Response.json(true);
    if (area !== "lines") return Response.json({}, { status: 404 });
    if (method === "POST") {
      const draft: Schema["SmsLineRequestDto"] = await request.json();
      const real = draft.provider !== "simulated";
      const added = crypto.randomUUID();
      lines.push({
        ...lines[0],
        ...{ id: added, provider: draft.provider, label: draft.label },
        maskedNumber: real ? "+1 ••• ••• " + draft.number!.slice(-4) : "+1 ••• ••• 0101",
        registration: real ? "unverified" : "not_required",
        registrationReference: real ? "" : "Simulation",
        ...{ optOutReady: !real, lastInboundUtc: null, assignment: null, version: 1 },
      });
      return Response.json(added, { status: 201 });
    }
    const line = lines.find((row) => row.id === id);
    if (!line) return refuse("sms_line_missing", 404);
    if (part === "assignment") return assign(request, line);
    const draft: Schema["SmsLineUpdateRequestDto"] = await request.json();
    if (draft.version !== line.version) return refuse("revision_conflict");
    lines = lines.map((row) =>
      row === line ? { ...line, ...draft, version: Number(line.version) + 1 } : row,
    );
    return Response.json(true);
  }

  // The settings of an admin that change what the pages show.
  const variable = (
    patch: Partial<Schema["VariableDto"]> & Pick<Schema["VariableDto"], "name" | "kind">,
  ) => ({
    ...{ group: "Text messages", value: "", default: "", source: "default", summary: "" },
    ...{ min: 0, max: 100, choices: [], updatedUtc: null },
    ...patch,
  });
  const variables = (): Schema["VariableDto"][] => [
    variable({
      ...{ name: "ENV_SMS_MODE", kind: "choice", value: host.mode },
      ...{ summary: "Off, simulated on this host, or live." },
      choices: ["disabled", "simulation", "live"],
    }),
    variable({
      ...{ name: "ENV_SMS_STOP", kind: "flag", value: host.stopped ? "1" : "0" },
      summary: "Stop every text message at once.",
    }),
    variable({
      ...{ name: "ENV_SMS_BUDGET", kind: "count", value: "1000", max: 100_000 },
      summary: "What messages may cost in a month, in cents.",
    }),
  ];
  async function configure(request: Request, name?: string) {
    if (request.method === "GET") return Response.json({ items: variables() });
    const { value }: { value: string } = await request.json();
    if (name === "ENV_SMS_STOP") host.stopped = value === "1";
    if (name === "ENV_SMS_MODE") host.mode = value;
    return Response.json(true);
  }
  return { host, handle, configure };
}
