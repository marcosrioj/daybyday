import { useState, useSyncExternalStore, type FormEvent } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { CalendarDays, ListChecks, Mail, Unplug } from "lucide-react";
import googleSignIn from "../../assets/google-sign-in.png";
import { localOrigin, onHost } from "../../shared/constants/app";
import { useSession, useWrite } from "../../providers/session";
import { googleConsentUrl, readGoogleClient, type GoogleResult } from "../../platform/google";
import { parseRoute, routeHash, useRoute } from "../../shared/lib/route";
import { ContextHint, Dialog, Mark } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";
import { stillReviewing } from "./settings-route";
import { GoogleImport } from "./google-import";
import { GoogleSync } from "./google-sync";
import { PrivacyStatement } from "./privacy";

function GoogleClientForm({
  taskOccurrences = false,
  pending,
  connect,
  clearError,
  error,
}: {
  taskOccurrences?: boolean;
  pending: boolean;
  connect: (event: FormEvent<HTMLFormElement>, taskOccurrences: boolean) => void;
  clearError: () => void;
  error: string;
}) {
  const { session } = useSession();
  const { navigate } = useRoute();
  const remoteOrigin = !onHost();
  const [replace, setReplace] = useState(false);
  const configured = taskOccurrences ? session.occurrencesConfigured : session.configured;
  return (
    <form
      className="stack"
      onSubmit={(event) => connect(event, taskOccurrences)}
      onChange={clearError}
      autoComplete="off"
    >
      {session.authenticated && configured && (
        <label className="check">
          <input
            type="checkbox"
            checked={replace}
            disabled={pending}
            onChange={(event) => setReplace(event.target.checked)}
          />
          {taskOccurrences
            ? "Use a different client for task schedules"
            : "Use a different Google Cloud client"}
        </label>
      )}
      {(!configured || replace) && (
        <>
          <div>
            {taskOccurrences ? (
              <p>
                Enable the Google Tasks MCP API in Google Cloud. Create a separate OAuth web
                application, select <strong>Use this client for an AI-powered agent</strong> and add{" "}
                {remoteOrigin ? "both redirect URIs" : "this exact redirect URI"}.
              </p>
            ) : (
              <>
                {session.authenticated && <h3>Set up your Google Cloud client</h3>}
                <p>
                  Enable the Google Tasks and Calendar APIs. For optional email features, also
                  enable the Gmail API. Create an OAuth web application and add{" "}
                  {remoteOrigin ? "both redirect URIs" : "this exact redirect URI"}.
                </p>
              </>
            )}
            <CopyRow
              value={localOrigin + "/api/session/google/callback"}
              label={taskOccurrences ? "task schedules redirect URI" : "Google redirect URI"}
            />
            {remoteOrigin ? (
              <CopyRow
                value={location.origin + "/api/session/google/callback"}
                label={
                  taskOccurrences
                    ? "public task schedules redirect URI"
                    : "public Google redirect URI"
                }
              />
            ) : (
              <ContextHint>
                For browser access through a tunnel, also register this path on the public HTTPS
                address with the same client.
              </ContextHint>
            )}
          </div>
          <label>
            {taskOccurrences ? "Task schedules client JSON" : "Web application client JSON"}
            <input
              type="file"
              name="client"
              accept=".json,application/json"
              required
              disabled={pending}
            />
          </label>
          <ContextHint>
            Only the client ID and secret from the Google Cloud file go to the host computer.
          </ContextHint>
        </>
      )}
      <div className="actions">
        <button
          type="submit"
          className="google-sign-in"
          aria-label={taskOccurrences ? "Sign in with Google for task schedules" : undefined}
          disabled={pending}
        >
          <img src={googleSignIn} width="216" height="48" alt="Sign in with Google" />
        </button>
        {session.authenticated && !taskOccurrences && session.connected && (
          <button
            className="danger"
            type="button"
            disabled={pending}
            onClick={() => navigate(["google", "disconnect"])}
          >
            <Unplug />
            Disconnect Google
          </button>
        )}
      </div>
      {session.authenticated && !taskOccurrences && (
        <ContextHint>
          {session.connected ? "Sign in again if Google asks you to renew access. " : ""}
          Authorized MCP clients can use this connection while DayByDay is running.
        </ContextHint>
      )}
      {error && <p role="alert">{error}</p>}
    </form>
  );
}

function useGoogleConnection(dismiss: () => void) {
  const { session } = useSession();
  const { api, write, busy, error, errorCode } = useWrite();
  const [connectingSchedules, setConnectingSchedules] = useState(false);
  const [fileError, setFileError] = useState("");
  const [reading, setReading] = useState(false);
  const pending = busy || reading;

  async function connect(event: FormEvent<HTMLFormElement>, taskOccurrences: boolean) {
    event.preventDefault();
    if (pending || import.meta.env.DEV || (taskOccurrences && !session.connected)) return;
    dismiss();
    setConnectingSchedules(taskOccurrences);
    setFileError("");
    const file = new FormData(event.currentTarget).get("client");
    let credentials = taskOccurrences ? { taskOccurrences: true } : {};
    if (file !== null) {
      event.currentTarget.reset();
      setReading(true);
      try {
        if (!(file instanceof File)) throw new Error();
        credentials = { ...credentials, ...(await readGoogleClient(file)) };
      } catch {
        setFileError("Select the JSON file for a Google OAuth web application client.");
        return;
      } finally {
        setReading(false);
      }
    }
    void write(
      async () => {
        if (session.authenticated) return googleConsentUrl(await api.connectGoogle(credentials));
        if (!session.configured) return googleConsentUrl(await api.setupGoogle(credentials));
        const { page, path } = parseRoute(location.hash);
        return googleConsentUrl(await api.login({ returnTo: "/" + routeHash(page, path) }));
      },
      (url) => location.assign(url),
      false,
    );
  }
  const form = { pending, connect, clearError: () => setFileError("") };
  const clear = () => {
    setConnectingSchedules(false);
    setFileError("");
  };
  return { api, write, error, errorCode, fileError, form, clear, connectingSchedules };
}

const refusals = {
  full: "This installation has reached its limit of members. Ask the owner to make room, then try again.",
  limited: "Too many new accounts were created recently. Try again in an hour.",
  failed: "Google could not confirm sign-in. Try again with your Google account.",
} as const;

export function GoogleEntry({ result }: { result: GoogleResult }) {
  const { session } = useSession();
  const [shown, setShown] = useState(result);
  const hash = useSyncExternalStore(
    (change) => {
      window.addEventListener("hashchange", change);
      return () => window.removeEventListener("hashchange", change);
    },
    () => location.hash,
  );
  const { form, fileError, error, errorCode } = useGoogleConnection(() => setShown(null));
  const login = session.configured;
  if (hash === "#/privacy")
    return (
      <main className="entry">
        <PrivacyStatement />
        <p>
          <a href="#/">Back to sign in</a>
        </p>
      </main>
    );
  const feedback =
    shown === "full" || shown === "limited" || shown === "failed"
      ? refusals[shown]
      : login && errorCode === "google_setup_invalid"
        ? "Google sign-in is unavailable. Check the saved Google client on the host computer."
        : fileError || error;
  return (
    <main className="entry">
      <section className="panel stack" data-login={login}>
        <h1>
          <Mark />
        </h1>
        {!login && (
          <div>
            <h2>Connect Google</h2>
            <p>Use the account chosen during installation and allow Tasks and Calendar access.</p>
          </div>
        )}
        <GoogleClientForm {...form} error={feedback} />
        <p>
          <a href="#/privacy">Privacy statement</a>
        </p>
      </section>
    </main>
  );
}

export function GoogleSettings({
  feedback,
  dismiss,
}: {
  feedback: GoogleResult;
  dismiss: () => void;
}) {
  const { session } = useSession();
  const queries = useQueryClient();
  const { api, write, error, fileError, form, clear, connectingSchedules } =
    useGoogleConnection(dismiss);
  const { path, navigate } = useRoute();
  const confirming =
    !import.meta.env.DEV && session.connected && path.length === 2 && path[1] === "disconnect";
  const close = () => navigate(["google"], true);
  function disconnect() {
    if (!confirming || form.pending || !stillReviewing("google", "disconnect")) return;
    close();
    dismiss();
    clear();
    void write(
      () => api.disconnectGoogle(),
      () => {
        queries.setQueryData(["session"], {
          ...session,
          connected: false,
          occurrencesConnected: false,
          mailConnected: false,
          email: null,
        });
        for (const key of ["google-tasks", "google-task-occurrences", "google-calendar", "mail"])
          void queries.resetQueries({ queryKey: [key] });
      },
    );
  }
  return (
    <>
      {feedback === "connected" && (
        <p className="notice" role="status">
          {session.occurrencesConnected
            ? "Google connected."
            : "Google Tasks and Calendar connected."}
        </p>
      )}
      {feedback === "failed" && (
        <p role="alert">
          Google could not connect. Check the selected account, permissions and redirect URI.
        </p>
      )}
      <section className="panel stack">
        <div className="between">
          <div>
            <h2>Google Tasks and Calendar</h2>
            <p>
              {session.email ||
                "Connect one Google account to import your lists and primary calendar."}
            </p>
          </div>
          <span className={session.connected ? "badge green" : "badge"}>
            {session.connected ? "Connected" : "Disconnected"}
          </span>
        </div>
        <div className="pair services">
          <div>
            <h3>
              <ListChecks />
              Tasks
            </h3>
            <p>Import your Google Tasks lists, tasks, due dates and completion.</p>
          </div>
          <div>
            <h3>
              <CalendarDays />
              Calendar
            </h3>
            <p>Import events from your primary Google Calendar.</p>
          </div>
          <div>
            <h3>
              <Mail />
              Gmail
            </h3>
            <p>
              {session.mailConnected
                ? "Read, send and organize email through MCP and review new inbox messages."
                : "Optional. Allow Gmail when you sign in to read, send and organize email and review new inbox messages."}
            </p>
          </div>
        </div>
        {import.meta.env.DEV ? (
          <ContextHint>The demo uses sample data. Connect Google on the installed app.</ContextHint>
        ) : (
          <GoogleClientForm {...form} error={connectingSchedules ? "" : fileError || error} />
        )}
      </section>
      {!import.meta.env.DEV && session.connected && <GoogleImport />}
      {!import.meta.env.DEV && session.connected && <GoogleSync />}
      {!import.meta.env.DEV && session.connected && (
        <section className="panel stack" aria-label="Task schedules and repeats">
          <div className="between">
            <h2>Task schedules and repeats</h2>
            <span className={session.occurrencesConnected ? "badge green" : "badge"}>
              {session.occurrencesConnected ? "Connected" : "Optional"}
            </span>
          </div>
          <p>
            {session.occurrencesConnected
              ? "DayByDay can read scheduled occurrences and repeat rules for this account."
              : "Sign in with the same Google account to read scheduled occurrences and repeat rules."}{" "}
            This optional connection has read-only access to Google Tasks.
          </p>
          <GoogleClientForm
            {...form}
            taskOccurrences
            error={connectingSchedules ? fileError || error : ""}
          />
        </section>
      )}
      {confirming && (
        <Dialog title="Disconnect Google" close={close}>
          <p>
            DayByDay and MCP clients will lose access to your Google Tasks, Calendar and Gmail.
            {session.occurrencesConnected &&
              " This also disconnects task schedules and repeats."}{" "}
            Your Google records will remain unchanged. You will stay signed in to DayByDay.
          </p>
          {error && <p role="alert">{error}</p>}
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button className="danger" disabled={form.pending} onClick={disconnect}>
              Confirm disconnection
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}
