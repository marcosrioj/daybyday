import { Plug } from "lucide-react";
import { ContextHint } from "../../shared/ui/controls";

export function Connections() {
  const options = [
    {
      name: "OneDrive",
      slug: "onedrive",
      doc: "onedrive",
      preparation:
        "Register a public client for personal accounts in Microsoft Entra. Set http://127.0.0.1:1462/onedrive/callback as its redirect URI. Check that Documents/Apps/daybyday already exists.",
      scope:
        "Files.Read allows reading all files. Files.ReadWrite also allows changing all files.",
      login:
        "Confirm read access and enter your application ID. Verify the masked identifier and path in the terminal.",
      follow:
        "To upload, finish a local backup first, use upload and enter the UUID. Verify the folder and account before authorizing. Use download for recovery. Remove access under Microsoft account app permissions.",
      actions: ["upload", "download"],
    },
    {
      name: "Google Calendar",
      slug: "google",
      doc: "google-calendar",
      preparation:
        "Enable Calendar API in Google Cloud, register your test user and create a desktop client. Callback at http://127.0.0.1:1461/.",
      scope: "calendar.calendarlist.readonly · calendar.events.readonly",
      login:
        "Enter the ID and, if required, the client secret in the terminal. Authorize read access in the browser. Check the calendar count.",
      follow:
        "Choose a calendar by number to read its events. The result is a count. Revoke access in Google Account connections.",
      actions: ["read"],
    },
    {
      name: "iCloud Calendar",
      slug: "icloud",
      doc: "icloud-calendar",
      preparation:
        "With two-factor authentication enabled, create an app-specific password for DayByDay at account.apple.com.",
      scope:
        "The tool only reads CalDAV. The app-specific password may grant broader access.",
      login:
        "Enter your email and app-specific password in the terminal. Never use your account password. Check the calendar count.",
      follow:
        "Select a calendar to count its events. Revoke the DayByDay password under App-Specific Passwords.",
      actions: ["read"],
    },
    {
      name: "ChatGPT",
      slug: "chatgpt",
      doc: "chatgpt",
      preparation:
        "Use a separate passphrase for the local ChatGPT profile. Verify that the plan supports local apps.",
      scope:
        "Listing models starts no generation. A test suggestion may use credits or quota.",
      login:
        "Authorize in the system browser. Review each model and its supported effort. Stop if permission is unavailable.",
      follow:
        "Review activity with status. In suggest, choose a model, check the sample preview and only confirm if you authorize usage. Review connections in ChatGPT. Local routines use no AI models.",
      actions: ["status", "suggest"],
    },
  ];
  return (
    <section className="stack">
      <h2>
        <Plug />
        Integrations
      </h2>
      <p>
        No accounts are linked to this app. To test an integration, open a
        terminal at the project root and use the .NET 11 SDK. The command-line
        tools manage credentials separately.
      </p>
      {options.map(
        ({ name, slug, doc, preparation, scope, login, follow, actions }) => (
          <details key={name}>
            <summary>{name} · Disconnected</summary>
            <div className="stack">
              <p className="notice">{scope}</p>
              <ol className="steps">
                <li>{preparation}</li>
                <li>
                  <code>
                    dotnet run --project dotnet/DayByDay.Tools.Integrations --{" "}
                    {slug} check
                  </code>
                </li>
                <li>{login}</li>
              </ol>
              <strong>Optional operations</strong>
              <p>{follow}</p>
              {actions.map((action) => (
                <code key={action}>
                  dotnet run --project dotnet/DayByDay.Tools.Integrations --{" "}
                  {slug} {action}
                </code>
              ))}
              <ContextHint>Full guide · docs/integrations/{doc}.md</ContextHint>
            </div>
          </details>
        ),
      )}
    </section>
  );
}
