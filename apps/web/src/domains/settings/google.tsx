import { useState, useSyncExternalStore } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { CalendarDays, ListChecks, Mail, Unplug } from "lucide-react";
import googleSignIn from "../../assets/google-sign-in.png";
import { localOrigin, onHost } from "../../shared/constants/app";
import { useSession, useWrite } from "../../providers/session";
import { googleConsentUrl, type GoogleResult } from "../../platform/google";
import { parseRoute, routeHash, useRoute } from "../../shared/lib/route";
import { ContextHint, Dialog, Mark } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";
import { stillReviewing } from "./settings-route";
import { GoogleImport } from "./google-import";
import { GoogleSync } from "./google-sync";
import { PrivacyStatement } from "./privacy";

// The host already holds the Google client. This form only starts the sign-in or the consent.
function GoogleConnectForm({
  taskOccurrences = false,
  pending,
  connect,
  error,
}: {
  taskOccurrences?: boolean;
  pending: boolean;
  connect: (taskOccurrences: boolean) => void;
  error: string;
}) {
  const { session } = useSession();
  const { navigate } = useRoute();
  const ready = taskOccurrences ? session.occurrencesConfigured : session.configured;
  return (
    <form
      className="stack"
      onSubmit={(event) => {
        event.preventDefault();
        connect(taskOccurrences);
      }}
      autoComplete="off"
    >
      {!ready && (
        <p role="status">
          {taskOccurrences
            ? "This host has no separate Google client for task schedules. Whoever runs DayByDay adds DAY_GOOGLE_SCHEDULE_CLIENT_ID and DAY_GOOGLE_SCHEDULE_CLIENT_SECRET to its environment."
            : "Google is not set up on this host. Whoever runs DayByDay adds DAY_GOOGLE_CLIENT_ID and DAY_GOOGLE_CLIENT_SECRET to its environment, then restarts it."}
        </p>
      )}
      <div className="actions">
        <button
          type="submit"
          className="google-sign-in"
          aria-label={taskOccurrences ? "Sign in with Google for task schedules" : undefined}
          disabled={pending || !ready}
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

// The owner registers these addresses on the Google Cloud client that the host holds.
function RedirectAddresses() {
  const remoteOrigin = !onHost();
  return (
    <section className="panel stack" aria-label="Google Cloud redirect addresses">
      <h2>Google Cloud redirect addresses</h2>
      <p>
        The OAuth web application behind the host's Google client needs{" "}
        {remoteOrigin ? "both redirect URIs" : "this exact redirect URI"}.
      </p>
      <CopyRow value={localOrigin + "/api/session/google/callback"} label="Google redirect URI" />
      {remoteOrigin ? (
        <CopyRow
          value={location.origin + "/api/session/google/callback"}
          label="public Google redirect URI"
        />
      ) : (
        <ContextHint>
          For browser access through a tunnel, also register this path on the public HTTPS address
          with the same client.
        </ContextHint>
      )}
    </section>
  );
}

function useGoogleConnection(dismiss: () => void) {
  const { session } = useSession();
  const { api, write, busy, error, errorCode } = useWrite();
  const [connectingSchedules, setConnectingSchedules] = useState(false);

  function connect(taskOccurrences: boolean) {
    if (busy || import.meta.env.DEV || (taskOccurrences && !session.connected)) return;
    dismiss();
    setConnectingSchedules(taskOccurrences);
    void write(
      async () => {
        if (session.authenticated)
          return googleConsentUrl(
            await api.connectGoogle(taskOccurrences ? { taskOccurrences: true } : {}),
          );
        const { page, path } = parseRoute(location.hash);
        return googleConsentUrl(await api.login({ returnTo: "/" + routeHash(page, path) }));
      },
      (url) => location.assign(url),
      false,
    );
  }
  const form = { pending: busy, connect };
  const clear = () => setConnectingSchedules(false);
  return { api, write, error, errorCode, form, clear, connectingSchedules };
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
  const { form, error, errorCode } = useGoogleConnection(() => setShown(null));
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
      : errorCode === "google_setup_invalid"
        ? "Google sign-in is unavailable. Check the Google client in the host's environment."
        : error;
  return (
    <main className="entry">
      <section className="panel stack" data-login={session.configured}>
        <h1>
          <Mark />
        </h1>
        <GoogleConnectForm {...form} error={feedback} />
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
  const { api, write, error, form, clear, connectingSchedules } = useGoogleConnection(dismiss);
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
          Google could not connect. Check the selected account, permissions and the redirect URI of
          the host's Google client.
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
          <GoogleConnectForm {...form} error={connectingSchedules ? "" : error} />
        )}
      </section>
      {!import.meta.env.DEV && <RedirectAddresses />}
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
          <GoogleConnectForm {...form} taskOccurrences error={connectingSchedules ? error : ""} />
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
