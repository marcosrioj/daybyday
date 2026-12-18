import type { FormEvent } from "react";
import { Temporal } from "@js-temporal/polyfill";
import { useQueryClient } from "@tanstack/react-query";
import { useWrite } from "../../providers/vault";
import { useLocale } from "../../providers/preferences";
import { useTasks } from "../planning/google-tasks";
import { useCalendar } from "../planning/google-calendar";
import { googleConsentUrl, isGoogleHost, googleRedirect } from "../../platform/google";
import { localInterface } from "../../shared/constants/app";
import { ConfirmAction, ContextHint } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";

const options = [
  {
    name: "OneDrive",
    slug: "onedrive",
    doc: "onedrive",
    preparation:
      "Register a public client for personal accounts in Microsoft Entra. Set http://127.0.0.1:1462/onedrive/callback as its redirect URI. Check that Documents/Apps/daybyday already exists.",
    scope: "Files.Read allows reading all files. Files.ReadWrite also allows changing all files.",
    login:
      "Confirm read access and enter your application ID. Verify the masked identifier and path in the terminal.",
    follow:
      "To upload, finish a local backup first, use upload and enter the UUID. Verify the folder and account before authorizing. Use download for recovery. Remove access under Microsoft account app permissions.",
    actions: ["upload", "download"],
  },
  {
    name: "ChatGPT",
    slug: "chatgpt",
    doc: "chatgpt",
    preparation:
      "Use a separate passphrase for the local ChatGPT profile. Verify that the plan supports local apps.",
    scope: "Listing models starts no generation. A test suggestion may use credits or quota.",
    login:
      "Authorize in the system browser. Review each model and its supported effort. Stop if permission is unavailable.",
    follow:
      "Review activity with status. In suggest, choose a model, check the sample preview and only confirm if you authorize usage. Review connections in ChatGPT. Local routines use no AI models.",
    actions: ["status", "suggest"],
  },
];

function Command({ provider, action }: { provider: string; action: string }) {
  return (
    <CopyRow
      label={`${provider} ${action} command`}
      value={`dotnet run --project dotnet/DayByDay.Tools.Integrations -- ${provider} ${action}`}
    />
  );
}

function GoogleConnection() {
  const { zone } = useLocale();
  const calendar = useCalendar(Temporal.Now.plainDateISO(zone).toString(), 1);
  const tasks = useTasks();
  const { api, busy, write, error } = useWrite();
  const qc = useQueryClient();
  const connected = !!(calendar.data?.connected && tasks.data?.connected);
  const failed = calendar.isError || tasks.isError;
  const status =
    calendar.isPending || tasks.isPending
      ? "Checking…"
      : failed
        ? "Check connection"
        : connected
          ? "Connected"
          : "Disconnected";
  function authorize(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!isGoogleHost() || busy) return;
    const fields = new FormData(event.currentTarget);
    event.currentTarget.reset();
    void write(
      async () => {
        const url = await api.authorizeGoogle(
          String(fields.get("clientId")).trim(),
          String(fields.get("clientSecret")).trim(),
        );
        return googleConsentUrl(url);
      },
      (url) => window.location.assign(url),
      false,
    );
  }
  function disconnect() {
    if (!isGoogleHost()) return;
    void write(
      () => api.disconnectGoogle(),
      () => {
        for (const name of ["google-calendar", "google-tasks"])
          qc.resetQueries({ queryKey: [name] });
      },
    );
  }
  return (
    <section className="panel stack">
      <div className="between">
        <h2>Google Tasks and Calendar</h2>
        <span className={connected && !failed ? "badge green" : "badge"}>{status}</span>
      </div>
      <p>
        DayByDay reads and updates your lists in Google Tasks and events in your primary Google
        Calendar.
      </p>
      {isGoogleHost() ? (
        <>
          {!connected || failed ? (
            <form onSubmit={authorize} className="stack" autoComplete="off">
              <div>
                <h3>Connect your Google account</h3>
                <p>
                  Enable the Google Tasks API and Google Calendar API in Google Cloud. Create a Web
                  application OAuth client and register this exact redirect URI.
                </p>
                <CopyRow label="Google redirect URI" value={googleRedirect} />
              </div>
              <div className="pair">
                <label>
                  Client ID
                  <input name="clientId" required autoComplete="off" spellCheck={false} />
                </label>
                <label>
                  Client secret
                  <input name="clientSecret" type="password" required autoComplete="new-password" />
                </label>
              </div>
              <ContextHint>
                Use the client secret from Google Cloud. Enter your Google password only on Google's
                site.
              </ContextHint>
              <div className="actions">
                <button type="submit" className="primary" disabled={busy}>
                  Connect Google
                </button>
              </div>
            </form>
          ) : null}
          {(connected || failed) && (
            <div className="actions">
              <ConfirmAction
                title="Disconnect Google"
                busy={busy}
                description="DayByDay will lose access to your tasks and events. They will remain in Google."
                commit={disconnect}
              />
            </div>
          )}
          {error && <p role="alert">{error}</p>}
        </>
      ) : (
        <p>
          Manage this connection on the host computer at <code>{googleRedirect}</code> under
          Settings → Integrations.
        </p>
      )}
      <div className="actions">
        <button
          disabled={busy || calendar.isFetching || tasks.isFetching}
          onClick={() => {
            void calendar.refetch();
            void tasks.refetch();
          }}
        >
          Refresh connection
        </button>
      </div>
    </section>
  );
}

export function Connections() {
  return (
    <>
      <GoogleConnection />
      {localInterface && (
        <section className="panel">
          <div>
            <h2>Other integrations</h2>
            <p>
              To test another integration, open a terminal at the project root and use the .NET 11
              SDK. The command-line tools manage credentials separately.
            </p>
          </div>
          {options.map(({ name, slug, doc, preparation, scope, login, follow, actions }) => (
            <details key={name}>
              <summary>
                {name} <span className="badge ml-2">Disconnected</span>
              </summary>
              <div className="stack">
                <p className="notice">{scope}</p>
                <ol className="steps">
                  <li>{preparation}</li>
                  <li>
                    Run the connection check.
                    <Command provider={slug} action="check" />
                  </li>
                  <li>{login}</li>
                </ol>
                <div>
                  <h3>Optional operations</h3>
                  <p>{follow}</p>
                </div>
                {actions.map((action) => (
                  <Command key={action} provider={slug} action={action} />
                ))}
                <ContextHint>Full guide · docs/integrations/{doc}.md</ContextHint>
              </div>
            </details>
          ))}
        </section>
      )}
    </>
  );
}
