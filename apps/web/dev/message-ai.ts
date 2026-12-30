import type {
  MessageAi,
  MessageAiRequest,
  MessageAiScope,
  Schema,
} from "../src/shared/types/contracts";
import { refuse } from "./message-data";

const switches = [
  ...["replies", "matching", "confirmations", "actions", "relay"],
  ...["sorting", "linking", "suggestions"],
] as const;
export const operations = [...switches.slice(0, 6), "creation", ...switches.slice(6)];
const noticeVersion = "2026-12-30";

// What an account says about itself besides its choices.
export type Facts = {
  channel: string;
  accountId: string;
  provider: string;
  account: string;
  connected: boolean;
  kept: boolean;
  commands: boolean;
};
type Row = Partial<MessageAiRequest> & {
  version: number;
  paused: boolean;
  allowedUtc: string | null;
  former: boolean;
};
type Step = { origin: string; row: Row };
export type DemoAi = ReturnType<typeof demoAi>;

// The choices for OpenAI with the rules of the server: the closest one counts, and a pause, a missing permission or
// something else that is missing comes before each of them.
export function demoAi(now: () => string, accounts: () => Facts[]) {
  const rows = new Map<string, Row>();
  const used = { replies: 4, sorting: 9, sms: 2 };
  const empty = (): Row => ({ version: 0, paused: false, allowedUtc: null, former: false });

  function chain(channel: string, accountId?: string | null): Step[] {
    const keys = [
      ["account", accountId],
      ["channel", channel],
    ].filter(([, key]) => key);
    return [...keys, ["personal", ""]].flatMap(([origin, key]) => {
      const row = rows.get(key!);
      return row ? [{ origin: origin!, row }] : [];
    });
  }
  const own = (row: Row | undefined, operation: string) => {
    const value = row?.[operation as keyof Row];
    return typeof value === "boolean" ? (value ? "on" : "off") : ((value as string) ?? null);
  };
  function choose(steps: Step[], operation: string) {
    for (const { origin, row } of steps) {
      const value = own(row, operation);
      if (value !== null) return { value, origin };
    }
    return { value: "off", origin: "default" };
  }
  function lacking(steps: Step[], operation: string, channel: string, facts?: Facts) {
    const off = (name: string) => choose(steps, name).value === "off";
    const kept = facts?.kept ?? true;
    const sms = channel === "sms";
    if (operation === "sorting") return sms && off("replies") ? "needs_replies" : null;
    if (["creation", "linking", "suggestions"].includes(operation)) {
      if (off("sorting")) return "needs_sorting";
      if (sms && off("replies")) return "needs_replies";
      const shows = operation !== "creation" || choose(steps, operation).value === "review";
      return !kept && shows ? "not_kept" : null;
    }
    if (operation !== "replies" && off("replies")) return "needs_replies";
    if (!kept) return "not_kept";
    return ["actions", "relay"].includes(operation) && facts?.commands === false
      ? "commands_off"
      : null;
  }
  function state(operation: string, channel: string, facts?: Facts): [string, string | null] {
    const steps = chain(channel, facts?.accountId);
    if (choose(steps, operation).value === "off") return ["disabled", null];
    if (steps.some(({ row }) => row.paused)) return ["paused", "paused"];
    if (facts) {
      const row = rows.get(facts.accountId);
      if (!row?.allowedUtc) return ["permission", "not_allowed"];
      if (row.former && own(row, operation) === null) return ["permission", "new_notice"];
      if (!facts.connected) return ["unavailable", "disconnected"];
    }
    const reason = lacking(steps, operation, channel, facts);
    return reason ? ["blocked", reason] : ["enabled", null];
  }

  function scope(channel: string, facts?: Facts): MessageAiScope {
    const row = rows.get(facts?.accountId ?? channel);
    const steps = chain(channel, facts?.accountId);
    const value = (name: "taskListId" | "zone" | "notices", fallback: string | null) => {
      const found = choose(steps, name);
      return {
        choice: own(row, name),
        value: found.origin === "default" ? fallback : found.value,
        origin: found.origin,
      };
    };
    return {
      channel,
      accountId: facts?.accountId ?? null,
      provider: facts?.provider ?? null,
      account: facts?.account ?? null,
      paused: row?.paused ?? false,
      allowedUtc: row?.allowedUtc ?? null,
      former: row?.former ?? false,
      ...{ model: "sample-model", effort: "low", problem: null },
      operations: operations.map((operation) => {
        const [current, reason] = state(operation, channel, facts);
        const choice = own(row, operation);
        return { operation, choice, ...choose(steps, operation), state: current, reason };
      }),
      taskList: value("taskListId", null),
      zone: channel === "sms" ? null : value("zone", "America/Vancouver"),
      notices: value("notices", "on"),
      version: row?.version ?? 0,
    };
  }

  function read(): MessageAi {
    const known = accounts();
    const channels = ["email", "sms"].filter((name) =>
      known.some(({ channel }) => channel === name),
    );
    return {
      noticeVersion,
      scopes: [
        scope(""),
        ...channels.flatMap((channel) => [
          scope(channel),
          ...known.filter((row) => row.channel === channel).map((row) => scope(channel, row)),
        ]),
      ],
      limits: [
        { operation: "replies", channel: "", used: used.replies, limit: 200 },
        { operation: "sorting", channel: "", used: used.sorting, limit: 1000 },
        { operation: "sorting", channel: "sms", used: used.sms, limit: 200 },
      ],
    };
  }

  function save({ allowed, noticeVersion: notice, ...draft }: MessageAiRequest) {
    const { channel, accountId } = draft;
    if (accountId && !accounts().some((row) => row.accountId === accountId))
      return refuse("message_account_missing", 404);
    const row = rows.get(accountId ?? channel) ?? empty();
    if (draft.version !== row.version) return refuse("revision_conflict");
    if (notice && notice !== noticeVersion) return refuse("message_notice_changed");
    const agreed = allowed && !!accountId;
    if (agreed && !row.allowedUtc && !notice) return refuse("message_notice_changed");
    rows.set(accountId ?? channel, {
      ...draft,
      version: row.version + 1,
      allowedUtc: agreed ? (notice ? now() : row.allowedUtc) : null,
      former: agreed && !notice && row.former,
    });
    return Response.json(true);
  }

  const factsOf = (accountId: string) => accounts().find((row) => row.accountId === accountId);
  return {
    // The choices that an account of the demo starts with.
    start: (accountId: string, row: Partial<Row>) =>
      rows.set(accountId, { ...empty(), version: 1, ...row }),
    is(accountId: string, operation: string) {
      const facts = factsOf(accountId);
      return !!facts && state(operation, facts.channel, facts)[0] === "enabled";
    },
    // Why something does not happen for an account. Null when it happens and when nobody chose it.
    why(accountId: string, operation: string) {
      const facts = factsOf(accountId);
      return facts ? state(operation, facts.channel, facts)[1] : "disconnected";
    },
    value(accountId: string, operation: string) {
      const facts = factsOf(accountId);
      return choose(chain(facts?.channel ?? "", accountId), operation).value;
    },
    // OpenAI is asked once, and the day counts it.
    ask(operation: "replies" | "sorting", channel: string) {
      used[operation]++;
      if (operation === "sorting" && channel === "sms") used.sms++;
    },
    async handle(request: Request) {
      return request.method === "PUT"
        ? save((await request.json()) as Schema["MessageAiRequestDto"])
        : Response.json(read());
    },
  };
}
