import type { Schema, SmsAdmin, SmsLine } from "../src/shared/types/contracts";
import { refuse, type Clock } from "./message-data";

// The service numbers and the settings of text messages for an admin, who sees no message, person or whole number.
export function demoSmsAdmin(
  today: string,
  { at, now }: Clock,
  host: { mode: string; stopped: boolean; limitMicros: number },
  users: Schema["UserDto"][],
) {
  let lines: SmsLine[] = [
    {
      ...{ id: "00000000-0000-4000-8000-0000000000c1", provider: "simulated" },
      ...{ label: "Studio number", maskedNumber: "+1 ••• ••• 0100", status: "active" },
      ...{ generation: 1, registration: "not_required", registrationReference: "Simulation" },
      ...{ registrationCheckedUtc: null, optOutReady: true, optOutCheckedUtc: null },
      ...{ quarantineUntilUtc: null, lastInboundUtc: at(0, "16:19"), lastStatusUtc: null },
      assignment: {
        ...{ userId: users[0].id, email: users[0].email },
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
  const month = today.slice(0, 7);
  const bill = { month, provider: "twilio", currency: "USD", actualMicros: 0 };
  const usage: SmsAdmin["usage"] = [
    { ...bill, category: "carrier", units: 6, estimatedMicros: 52_200 },
    { ...bill, category: "inbound", units: 2, estimatedMicros: 16_600 },
    { ...bill, category: "number", units: 1, estimatedMicros: 1_150_000 },
    { ...bill, category: "outbound", units: 6, estimatedMicros: 0, actualMicros: 49_800 },
    { ...bill, category: "outbound", provider: "simulated", units: 3, estimatedMicros: 0 },
  ];
  function overview(): SmsAdmin {
    const spentMicros = usage
      .filter((row) => row.month === month)
      .reduce((sum, row) => sum + Number(row.estimatedMicros) + Number(row.actualMicros), 0);
    const exhausted = host.limitMicros <= spentMicros;
    const ready = new Set(["hostname", "installation"]);
    if (!exhausted) ready.add("budget");
    if (host.mode === "live") ready.add("mode");
    return {
      ...{ mode: host.mode, stopped: host.stopped, held: false, lines },
      checks: checks.map(([code, summary]) => ({
        ...{ code, summary },
        ready: ready.has(code),
      })),
      endpoints: {
        inboundUrl: "https://mcp.example.invalid/api/sms/inbound",
        statusUrl: "https://mcp.example.invalid/api/sms/status/{attemptRef}",
      },
      backlog: { queued: 1, received: 0, uncertain: 1, oldestUtc: at(0, "16:21") },
      errors: [{ reason: "unreachable", code: 30003, count: 2, lastUtc: at(-1, "18:30") }],
      spending: { currency: bill.currency, limitMicros: host.limitMicros, spentMicros, exhausted },
      usage,
    };
  }

  async function assign(request: Request, line: SmsLine) {
    if (request.method === "DELETE") {
      const generation = Number(line.generation) + 1;
      Object.assign(line, {
        ...{ assignment: null, generation, quarantineUntilUtc: at(90, "16:00") },
      });
      return Response.json(true);
    }
    const { userId, suspended }: Schema["SmsAssignmentRequestDto"] = await request.json();
    const user = users.find((item) => item.id === userId && !item.disabledUtc);
    if (!user) return refuse("sms_user_missing", 404);
    if (lines.some((other) => other !== line && other.assignment?.userId === userId))
      return refuse("sms_user_has_number");
    line.assignment = {
      ...{ userId, email: user.email, createdUtc: now() },
      suspended: suspended ?? false,
    };
    return Response.json(true);
  }

  async function handle(request: Request, [area, id, part]: string[]): Promise<Response> {
    const { method } = request;
    if (!area) return Response.json(overview());
    if (["maintenance", "release"].includes(area)) return Response.json(true);
    if (area === "charges" && method === "PUT") {
      const { category, month, amountMicros }: Schema["SmsChargeRequestDto"] = await request.json();
      const row = usage.find((item) => item.category === category && item.month === month);
      const charge = { estimatedMicros: 0, actualMicros: amountMicros };
      if (row) Object.assign(row, charge);
      else usage.push({ ...bill, month, category, units: 0, ...charge });
      return Response.json(true);
    }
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

  return handle;
}
