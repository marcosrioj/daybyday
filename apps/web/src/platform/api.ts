import { assertKey, registerKey, AuthenticatorError, type AssertionRequest } from "./webauthn";
import type {
  Session,
  Schema,
  Item,
  Routine,
  Run,
  McpGrant,
  McpGrantRequest,
  BackupReport,
  CalendarPage,
  CalendarWrite,
  TaskPage,
} from "../shared/types/contracts";
export class ApiFailure extends Error {
  constructor(
    readonly status: number,
    readonly code?: string,
  ) {
    super("HTTP " + status);
  }
}
export function message(error: unknown) {
  if (error instanceof AuthenticatorError)
    return "Authenticator verification cancelled or unavailable. Check the device and browser WebAuthn support.";
  const status = error instanceof ApiFailure ? error.status : 0;
  if (error instanceof ApiFailure) {
    switch (error.code) {
      case "google_reconnect":
      case "google_tasks_disconnected":
        return "Reconnect Google in Settings → Integrations.";
      case "google_setup_invalid":
        return "Check the OAuth client ID, client secret and redirect URI.";
      case "google_consent_invalid":
        return "Authorization expired or was declined. Connect to Google again.";
      case "google_tasks_busy":
      case "google_tasks_unavailable":
        return "Google Tasks is unavailable. Refresh your tasks before trying again.";
      case "google_task_read_only":
      case "google_tasks_denied":
        return "Google Tasks does not allow this change.";
      case "invalid_google_task":
        return "Check the task fields and list.";
      case "google_tasks_limit":
        return "This account has more tasks than DayByDay can display.";
      case "google_task_missing":
        return "This task no longer exists in Google Tasks.";
      case "google_calendar_busy":
      case "google_calendar_unavailable":
        return "Google Calendar is unavailable. Refresh the calendar before trying again.";
      case "google_calendar_forbidden":
        return "Google Calendar does not allow this change.";
      case "google_calendar_limit":
        return "Too many events. Choose a shorter calendar view.";
      case "invalid_calendar_event":
      case "invalid_calendar_range":
        return "Check the event dates, times and time zone.";
      case "calendar_event_missing":
        return "This event no longer exists in Google Calendar.";
    }
  }
  if (status === 404) return "The record was not found. Refresh the list.";
  if (status === 422 && error instanceof ApiFailure) {
    if (error.code === "bad_schedule") return "Check the schedule expression and time zone.";
    if (error.code === "weak_settings")
      return "Check the passphrase requirements and idle timeout.";
    if (error.code === "invalid_mcp_grant") return "Check the MCP permissions and key expiry.";
  }
  if (status === 409) return "Concurrent change. Refresh and review before saving.";
  if (status === 429) return "Too many attempts. Wait a moment.";
  if (status === 401 || status === 403) return "Access denied. Check your credentials.";
  if (status === 400 || status === 422) return "Check the fields and try again.";
  return "Could not confirm the operation. Check the service and refresh.";
}
async function request<T>(path: string, options: RequestInit = {}): Promise<T> {
  const response = await fetch("/api/" + path, {
    cache: "no-store",
    credentials: "same-origin",
    redirect: "error",
    ...options,
  });
  if (!response.ok) {
    // Only known codes select a message. Never display server messages or diagnostics.
    const body: unknown = await response.json().catch(() => null);
    const code =
      body && typeof body === "object" && "errorCode" in body && typeof body.errorCode === "string"
        ? body.errorCode
        : undefined;
    throw new ApiFailure(response.status, code);
  }
  return response.status === 204 ? (undefined as T) : response.json();
}
export const getSession = () => request<Session>("session", { signal: AbortSignal.timeout(8000) });
export const authenticate = async (
  csrf: string,
  credentials: Schema["SessionSetupRequestDto"] | Schema["SessionUnlockRequestDto"],
  signal: AbortSignal,
) => {
  const post = {
    method: "POST",
    headers: { "Content-Type": "application/json", "X-CSRF": csrf },
    signal,
  };
  if ("bootstrap" in credentials) {
    const key = await request<string>("session/setup", {
      ...post,
      body: JSON.stringify(credentials),
    });
    if (typeof key !== "string" || !/^[0-9a-f]{64}$/.test(key))
      throw new Error("Invalid setup response");
    return key;
  }
  const options = await request<AssertionRequest>("webauthn/options", {
    ...post,
    body: "{}",
  });
  if (typeof options?.required !== "boolean") throw new AuthenticatorError();
  const assertion = options.required ? await assertKey(options.options, signal) : undefined;
  await request<boolean>("session/unlock", {
    ...post,
    body: JSON.stringify({ ...credentials, assertion }),
  });
};
export function client(session: Session, onDenied: () => void) {
  const lifetime = new AbortController();
  const headers = {
    "Content-Type": "application/json",
    "X-CSRF": session.csrf,
  };
  async function send<T>(
    path: string,
    body?: unknown,
    method = "POST",
    signal?: AbortSignal,
    etag?: string,
  ) {
    const joined = AbortSignal.any([lifetime.signal, signal ?? AbortSignal.timeout(30000)]);
    try {
      const result = await request<T>(path, {
        signal: joined,
        ...(body === undefined ? {} : { headers, method, body: JSON.stringify(body) }),
        ...(method === "DELETE"
          ? { method, headers: etag ? { ...headers, "If-Match": etag } : headers }
          : {}),
      });
      joined.throwIfAborted();
      return result;
    } catch (error) {
      if (
        error instanceof ApiFailure &&
        [401, 403].includes(error.status) &&
        !lifetime.signal.aborted
      )
        onDenied();
      throw error;
    }
  }
  return {
    factorStatus: () => send<Schema["WebAuthnStatusDto"]>("webauthn/status"),
    configureFactor: async (passphrase: string, enabled: boolean, clientSignal: AbortSignal) => {
      const signal = AbortSignal.any([lifetime.signal, clientSignal, AbortSignal.timeout(120000)]);
      const credential = enabled
        ? await registerKey(
            await send<PublicKeyCredentialCreationOptionsJSON>(
              "webauthn/register-options",
              {},
              "POST",
              signal,
            ),
            signal,
          )
        : await assertKey(
            (
              await send<AssertionRequest>(
                "webauthn/options",
                { disable: true } satisfies Schema["WebAuthnOptionsRequestDto"],
                "POST",
                signal,
              )
            ).options,
            signal,
          );
      return send<boolean>(
        "webauthn/configure",
        {
          passphrase,
          enabled,
          credential,
        } satisfies Schema["WebAuthnConfigureRequestDto"],
        "POST",
        signal,
      );
    },
    dispose: () => lifetime.abort(),
    locked: () => lifetime.signal.aborted,
    lock: () =>
      request("session/lock", {
        method: "POST",
        headers,
        body: "{}",
        keepalive: true,
        signal: AbortSignal.timeout(8000),
      }),
    activity: () => send("session/activity", {}),
    change: (data: Schema["SessionChangeRequestDto"]) => send("session/change", data),
    authorizeGoogle: (clientId: string, clientSecret: string) =>
      send<string>("planning/google/authorize", {
        clientId,
        clientSecret,
      } satisfies Schema["GoogleAuthorizeRequestDto"]),
    connectGoogle: (code: string, state: string) =>
      send<boolean>("planning/google/connect", {
        code,
        state,
      } satisfies Schema["GoogleConnectRequestDto"]),
    disconnectGoogle: () => send<boolean>("planning/google/connection", undefined, "DELETE"),
    tasks: (signal: AbortSignal) =>
      send<TaskPage>(
        "planning/google-tasks",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      ),
    saveItem: ({ id, listId, title, description, dueDate, completed, etag }: Item) => {
      const draft = {
        listId,
        title,
        description,
        dueDate,
        completed,
      } satisfies Schema["GoogleTaskCreateRequestDto"];
      return id
        ? send<string>("planning/google-tasks/" + encodeURIComponent(id), { ...draft, etag }, "PUT")
        : send<string>("planning/google-tasks", draft);
    },
    deleteTask: ({ id, listId, etag }: Item) =>
      send<boolean>(
        "planning/google-tasks/" + encodeURIComponent(id) + "?" + new URLSearchParams({ listId }),
        undefined,
        "DELETE",
        undefined,
        etag,
      ),
    calendar: (from: string, to: string, zone: string, signal: AbortSignal) => {
      const range = new URLSearchParams({ from, to, zone });
      return send<CalendarPage>(
        "planning/calendar?" + range,
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      );
    },
    saveEvent: (draft: CalendarWrite) =>
      draft.etag
        ? send<string>("planning/calendar/" + encodeURIComponent(draft.id), draft, "PUT")
        : send<string>("planning/calendar", draft),
    deleteEvent: (id: string, etag: string) =>
      send<boolean>(
        "planning/calendar/" + encodeURIComponent(id),
        undefined,
        "DELETE",
        undefined,
        etag,
      ),
    backups: () => send<BackupReport>("operations/backups"),
    backup: () => send<string>("operations/backups", {}),
    routines: () => send<Routine[]>("automation/routines"),
    preview: (cron: string, zone: string) =>
      send<string[]>("automation/preview", {
        cron,
        zone,
      } satisfies Schema["RoutinePreviewRequestDto"]),
    saveRoutine: (data: Routine) =>
      data.version
        ? send<string>(
            "automation/routines/" + data.id,
            data satisfies Schema["RoutineUpdateRequestDto"],
            "PUT",
          )
        : send<string>("automation/routines", data satisfies Schema["RoutineCreateRequestDto"]),
    run: (routine: Routine, simulate: boolean) =>
      send<string>("automation/routines/" + routine.id + "/run", {
        id: crypto.randomUUID(),
        simulate,
      } satisfies Schema["RunRequestDto"]),
    runs: () => send<Run[]>("automation/runs"),
    decide: (run: Run, decision: "reject" | "cancel") =>
      send("automation/runs/" + run.id + "/" + decision, {}),
    mcpAccess: () => send<McpGrant>("mcp-access"),
    configureMcpAccess: (request: McpGrantRequest) => send<string>("mcp-access", request),
  };
}
export type Api = ReturnType<typeof client>;
