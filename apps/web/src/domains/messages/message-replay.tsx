import { useState } from "react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import type { Message, MessageAccountStatus, Schema } from "../../shared/types/contracts";
import { Dialog } from "../../shared/ui/controls";
import { canReprocess, useAccountName } from "./accounts";
import { ReplayResults } from "./replay-results";

const maximum = 20;
type Report = Schema["MessageReplayReport"];

// Each request can spend credit and change the planner. Even another page needs a new confirmation.
export function MessageReplay({
  accounts,
  messages,
  initialId,
  close,
}: {
  accounts: MessageAccountStatus[];
  messages?: Message[];
  initialId?: string;
  close: () => void;
}) {
  const { api, busy, write, error } = useWrite();
  const { stamp } = useLocale();
  const nameOf = useAccountName();
  const eligible = accounts.filter(canReprocess);
  const [id, setId] = useState(eligible.length === 1 ? eligible[0].account.id : "");
  const account = eligible.find((row) => row.account.id === id)?.account;
  const [selected, setSelected] = useState(initialId ? [initialId] : []);
  const [limit, setLimit] = useState("10");
  const saved = !messages && initialId;
  const [mode, setMode] = useState(saved ? "saved" : "latest");
  const [input, setInput] = useState(saved || "");
  const [report, setReport] = useState<Report>();
  const [pageToken, setPageToken] = useState<string>();
  const ids = input
    .split("\n")
    .map((line) => line.trim())
    .filter(Boolean);
  const count = Number(limit);
  const valid = messages
    ? selected.length > 0 &&
      selected.length <= maximum &&
      selected.every((value) => messages.some((m) => m.id === value))
    : mode === "latest"
      ? Number.isInteger(count) && count > 0 && count <= maximum
      : ids.length > 0 &&
        ids.length <= maximum &&
        new Set(ids).size === ids.length &&
        (mode === "mailbox"
          ? account?.channel === "email" && ids.every((value) => value.length <= 200)
          : ids.every((value) => /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i.test(value)));

  function run() {
    if (!account || !valid || report || error) return;
    const selection = messages
      ? { messageIds: selected }
      : mode === "latest"
        ? { limit: count, pageToken }
        : mode === "mailbox"
          ? { remoteIds: ids }
          : { messageIds: ids };
    void write(
      () =>
        api.reprocessMessages({ accountId: account.id, channel: account.channel, ...selection }),
      setReport,
      false,
    );
  }

  return (
    <Dialog
      title="Reprocess messages"
      close={() => {
        if (!busy) close();
      }}
    >
      <div className="stack message-replay">
        {report ? (
          <>
            <ReplayResults report={report} />
            <div className="actions">
              <button onClick={close}>Done</button>
              {report.nextPageToken && account && (
                <button
                  onClick={() => {
                    setPageToken(report.nextPageToken ?? undefined);
                    setReport(undefined);
                  }}
                >
                  Review next page
                </button>
              )}
            </div>
          </>
        ) : error ? (
          <>
            <p role="alert">
              {error} Some actions may have finished. Check Activity before trying again.
            </p>
            <button onClick={close}>Done</button>
          </>
        ) : !eligible.length ? (
          <>
            <p role="alert">No connected account can reprocess messages right now.</p>
            <button onClick={close}>Done</button>
          </>
        ) : (
          <>
            {messages || pageToken ? (
              <strong>{account && nameOf(account)}</strong>
            ) : (
              <label>
                Account
                <select
                  value={account?.id ?? ""}
                  disabled={busy}
                  onChange={(e) => {
                    setId(e.target.value);
                    setMode(saved ? "saved" : "latest");
                    setInput(saved || "");
                  }}
                >
                  <option value="">Choose an account</option>
                  {eligible.map(({ account: item }) => (
                    <option key={item.id} value={item.id}>
                      {nameOf(item)}
                    </option>
                  ))}
                </select>
              </label>
            )}
            {messages ? (
              <>
                <p>
                  Received messages shown in this conversation · {selected.length} of {maximum}{" "}
                  selected
                </p>
                <ul className="message-choices">
                  {messages.map((message) => {
                    const checked = selected.includes(message.id);
                    return (
                      <li key={message.id}>
                        <label className="check message-choice">
                          <input
                            type="checkbox"
                            checked={checked}
                            disabled={busy || (!checked && selected.length >= maximum)}
                            onChange={() =>
                              setSelected(
                                checked
                                  ? selected.filter((value) => value !== message.id)
                                  : [...selected, message.id],
                              )
                            }
                          />
                          <span>
                            <small>{stamp(message.createdUtc)}</small>
                            <br />
                            {(message.email?.subject || message.text || "No text").slice(0, 100)}
                          </span>
                        </label>
                      </li>
                    );
                  })}
                </ul>
              </>
            ) : pageToken ? (
              <p>Next {count} received messages from this account.</p>
            ) : (
              account && (
                <>
                  <label>
                    Choose messages
                    <select
                      disabled={busy}
                      value={mode}
                      onChange={(e) => {
                        setMode(e.target.value);
                        setInput("");
                      }}
                    >
                      <option value="latest">Latest received</option>
                      <option value="saved">Saved message IDs</option>
                      {account.channel === "email" && (
                        <option value="mailbox">Mailbox message IDs</option>
                      )}
                    </select>
                  </label>
                  {mode === "latest" ? (
                    <>
                      <label>
                        Number of messages (1–20)
                        <input
                          disabled={busy}
                          type="number"
                          min={1}
                          max={maximum}
                          value={limit}
                          onChange={(e) => setLimit(e.target.value)}
                        />
                      </label>
                      <small>
                        This uses the whole account, regardless of the filters in Messages.
                      </small>
                    </>
                  ) : (
                    <label>
                      {mode === "mailbox" ? "Mailbox" : "Saved"} message IDs, one per line
                      <textarea
                        disabled={busy}
                        rows={4}
                        value={input}
                        onChange={(e) => setInput(e.target.value)}
                      />
                      <small>
                        Enter 1–20 distinct{" "}
                        {mode === "mailbox"
                          ? "IDs of up to 200 characters each"
                          : "DayByDay message UUIDs"}
                        .
                      </small>
                    </label>
                  )}
                </>
              )
            )}
            <p className="message-reason">
              This runs the arrival checks again with your current settings. It can spend OpenAI
              credit, change tasks, events or reminders, and queue your words for delivery.
            </p>
            {busy && (
              <p role="status">Reprocessing messages… Keep this window open for the results.</p>
            )}
            <div className="actions">
              <button data-focus disabled={busy} onClick={close}>
                Cancel
              </button>
              <button className="primary" disabled={!account || busy || !valid} onClick={run}>
                Reprocess now
              </button>
            </div>
          </>
        )}
      </div>
    </Dialog>
  );
}
