import { useState, type FormEvent } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { CalendarDays, ListChecks, Unplug } from "lucide-react";
import googleSignIn from "../../assets/google-sign-in.png";
import { useSession, useWrite } from "../../providers/session";
import { googleConsentUrl, readGoogleClient, type GoogleResult } from "../../platform/google";
import { useRoute } from "../../shared/lib/route";
import { ContextHint, Dialog } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";
import { stillReviewing } from "./settings-route";

export function GoogleSettings({
  feedback,
  dismiss,
}: {
  feedback: GoogleResult;
  dismiss: () => void;
}) {
  const { session } = useSession();
  const { api, write, busy, error } = useWrite();
  const queries = useQueryClient();
  const [replace, setReplace] = useState(false);
  const { path, navigate } = useRoute();
  const confirming =
    !import.meta.env.DEV && session.connected && path.length === 2 && path[1] === "disconnect";
  const close = () => navigate(["google"], true);
  const [fileError, setFileError] = useState("");
  const [reading, setReading] = useState(false);
  const upload = !session.configured || replace;
  const pending = busy || reading;

  async function connect(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (pending || import.meta.env.DEV) return;
    dismiss();
    setFileError("");
    let credentials = {};
    if (upload) {
      const file = new FormData(event.currentTarget).get("client");
      event.currentTarget.reset();
      setReading(true);
      try {
        if (!(file instanceof File)) throw new Error();
        credentials = await readGoogleClient(file);
      } catch {
        setFileError("Select the JSON file for a Google OAuth web application client.");
        return;
      } finally {
        setReading(false);
      }
    }
    void write(
      async () => googleConsentUrl(await api.connectGoogle(credentials)),
      (url) => location.assign(url),
      false,
    );
  }
  function disconnect() {
    if (!confirming || pending || !stillReviewing("google", "disconnect")) return;
    close();
    dismiss();
    void write(
      () => api.disconnectGoogle(),
      () => {
        queries.setQueryData(["session"], { ...session, connected: false, email: null });
        for (const key of ["google-tasks", "google-calendar"])
          void queries.resetQueries({ queryKey: [key] });
      },
    );
  }
  return (
    <>
      {feedback === "connected" && (
        <p className="notice" role="status">
          Google Tasks and Calendar connected.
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
                "Connect one Google account to use your lists and primary calendar."}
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
            <p>Read your Google Tasks lists and manage tasks, due dates and completion.</p>
          </div>
          <div>
            <h3>
              <CalendarDays />
              Calendar
            </h3>
            <p>View and manage events in your primary Google Calendar.</p>
          </div>
        </div>
        {import.meta.env.DEV ? (
          <ContextHint>The demo uses sample data. Connect Google on the installed app.</ContextHint>
        ) : (
          <form className="stack" onSubmit={connect} autoComplete="off">
            {session.configured && (
              <label className="check">
                <input
                  type="checkbox"
                  checked={replace}
                  disabled={pending}
                  onChange={(event) => {
                    setReplace(event.target.checked);
                    setFileError("");
                  }}
                />
                Use a different Google Cloud client
              </label>
            )}
            {upload && (
              <>
                <div>
                  <h3>Set up your Google Cloud client</h3>
                  <p>
                    Enable the Google Tasks and Calendar APIs. Create an OAuth web application and
                    add this exact redirect URI.
                  </p>
                  <CopyRow
                    value="https://localhost:7443/api/session/google/callback"
                    label="Google redirect URI"
                  />
                </div>
                <label>
                  Web application client JSON
                  <input
                    type="file"
                    name="client"
                    accept=".json,application/json"
                    required
                    disabled={pending}
                    onChange={() => setFileError("")}
                  />
                </label>
                <ContextHint>
                  Choose the file downloaded from Google Cloud. Only the client ID and secret go to
                  the local host.
                </ContextHint>
              </>
            )}
            <div className="actions">
              <button type="submit" className="google-sign-in" disabled={pending}>
                <img src={googleSignIn} width="216" height="48" alt="Sign in with Google" />
              </button>
              {session.connected && (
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
            <ContextHint>
              {session.connected ? "Sign in again if Google asks you to renew access. " : ""}
              Routines and authorized MCP clients can use this connection while the app runs.
            </ContextHint>
            {(fileError || error) && <p role="alert">{fileError || error}</p>}
          </form>
        )}
      </section>
      {confirming && (
        <Dialog title="Disconnect Google" close={close}>
          <p>
            DayByDay, routines and MCP clients will lose access to your Google Tasks and Calendar.
            Your Google records will remain unchanged.
          </p>
          {error && <p role="alert">{error}</p>}
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button className="danger" disabled={pending} onClick={disconnect}>
              Confirm disconnection
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}
