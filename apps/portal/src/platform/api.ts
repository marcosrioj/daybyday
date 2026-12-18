import {
  assertKey,
  registerKey,
  AuthenticatorError,
  type AssertionRequest,
} from "./webauthn";
import type {
  Session,
  Schema,
  Item,
  Routine,
  Run,
  Muse,
  BackupReport,
} from "../shared/types/contracts";
import type { Translator } from "../providers/preferences";
export class ApiFailure extends Error {
  constructor(
    readonly status: number,
    readonly code?: string,
  ) {
    super("HTTP " + status);
  }
}
export function message(error: unknown, t: Translator) {
  if (error instanceof AuthenticatorError)
    return t(
      "Verificação do autenticador cancelada ou indisponível. Confira o dispositivo e o suporte a WebAuthn no navegador.",
      "Authenticator verification cancelled or unavailable. Check the device and browser WebAuthn support.",
    );
  const status = error instanceof ApiFailure ? error.status : 0;
  if (status === 404)
    return t(
      "O registro não foi encontrado. Atualize a lista.",
      "The record was not found. Refresh the list.",
    );
  if (status === 422 && error instanceof ApiFailure) {
    if (error.code === "bad_schedule")
      return t(
        "Confira a expressão de agendamento e o fuso horário.",
        "Check the schedule expression and time zone.",
      );
    if (error.code === "weak_settings")
      return t(
        "Confira os requisitos da frase secreta e o tempo de bloqueio.",
        "Check the passphrase requirements and idle timeout.",
      );
  }
  if (status === 409)
    return t(
      "Alteração simultânea. Atualize os dados e revise antes de salvar.",
      "Concurrent change. Refresh and review before saving.",
    );
  if (status === 429)
    return t(
      "Muitas tentativas. Aguarde um pouco.",
      "Too many attempts. Wait a moment.",
    );
  if (status === 401 || status === 403)
    return t(
      "Acesso negado. Confira as credenciais.",
      "Access denied. Check your credentials.",
    );
  if (status === 400 || status === 422)
    return t(
      "Confira os campos e tente novamente.",
      "Check the fields and try again.",
    );
  return t(
    "Não foi possível confirmar a operação. Confira o serviço e atualize os dados.",
    "Could not confirm the operation. Check the service and refresh.",
  );
}
async function request<T>(path: string, options: RequestInit = {}): Promise<T> {
  const response = await fetch("/api/" + path, {
    cache: "no-store",
    credentials: "same-origin",
    redirect: "error",
    ...options,
  });
  if (!response.ok) {
    // Only known codes select a translation. Never display server messages or diagnostics.
    const body: unknown = await response.json().catch(() => null);
    const code =
      body &&
      typeof body === "object" &&
      "errorCode" in body &&
      typeof body.errorCode === "string"
        ? body.errorCode
        : undefined;
    throw new ApiFailure(response.status, code);
  }
  return response.status === 204 ? (undefined as T) : response.json();
}
export const getSession = () =>
  request<Session>("session", { signal: AbortSignal.timeout(8000) });
export const authenticate = async (
  csrf: string,
  credentials:
    Schema["SessionSetupRequestDto"] | Schema["SessionUnlockRequestDto"],
  signal: AbortSignal,
) => {
  const options =
    "bootstrap" in credentials
      ? null
      : await request<AssertionRequest>("webauthn/options", {
          method: "POST",
          headers: { "Content-Type": "application/json", "X-CSRF": csrf },
          body: "{}",
          signal,
        });
  if (options && typeof options.required !== "boolean")
    throw new AuthenticatorError();
  const assertion = options?.required
    ? await assertKey(options.options, signal)
    : undefined;
  return request<boolean>(
    "session/" + ("bootstrap" in credentials ? "setup" : "unlock"),
    {
      method: "POST",
      headers: { "Content-Type": "application/json", "X-CSRF": csrf },
      body: JSON.stringify({ ...credentials, assertion }),
      signal,
    },
  );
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
  ) {
    const joined = AbortSignal.any([
      lifetime.signal,
      signal ?? AbortSignal.timeout(30000),
    ]);
    try {
      const result = await request<T>(path, {
        signal: joined,
        ...(body === undefined
          ? {}
          : { headers, method, body: JSON.stringify(body) }),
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
    configureFactor: async (
      passphrase: string,
      enabled: boolean,
      clientSignal: AbortSignal,
    ) => {
      const signal = AbortSignal.any([
        lifetime.signal,
        clientSignal,
        AbortSignal.timeout(120000),
      ]);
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
    change: (data: Schema["SessionChangeRequestDto"]) =>
      send("session/change", data),
    items: (offset: number, signal: AbortSignal) =>
      send<Item[]>(
        "planning/tasks?offset=" + offset + "&limit=200",
        undefined,
        undefined,
        signal,
      ),
    saveItem: (item: Item) => {
      const { version, ...draft } = item;
      return version > 0
        ? send<string>(
            "planning/tasks/" + item.id,
            item satisfies Schema["TaskItemUpdateRequestDto"],
            "PUT",
          )
        : send<string>(
            "planning/tasks",
            draft satisfies Omit<Schema["TaskItemCreateRequestDto"], "version">,
          );
    },
    history: (id: string) => send<Item[]>("planning/tasks/" + id + "/history"),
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
        : send<string>(
            "automation/routines",
            data satisfies Schema["RoutineCreateRequestDto"],
          ),
    run: (routine: Routine, simulate: boolean) =>
      send<string>("automation/routines/" + routine.id + "/run", {
        id: crypto.randomUUID(),
        simulate,
      } satisfies Schema["RunRequestDto"]),
    runs: () => send<Run[]>("automation/runs"),
    decide: (run: Run, decision: "approve" | "reject" | "cancel") =>
      send("automation/runs/" + run.id + "/" + decision, {}),
    muse: () => send<Muse>("muse"),
    grant: (passphrase: string, enabled: boolean) =>
      send<string>("muse", {
        passphrase,
        enabled,
      } satisfies Schema["MuseGrantConfigureRequestDto"]),
  };
}
export type Api = ReturnType<typeof client>;
