import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Ban, Trash2, UserCheck } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";

function when(value?: string | null) {
  return value ? new Date(value).toLocaleString() : "Never";
}

// The owner decides who may sign in. A removed person's questions, activity and connections are deleted.
export function UserSettings() {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const [removing, setRemoving] = useState<string | null>(null);
  const users = useQuery({ queryKey: ["users"], queryFn: api.users });
  const items = Array.isArray(users.data?.items) ? users.data.items : [];
  const target = items.find((item) => item.id === removing);
  const members = items.filter((item) => item.role !== "owner").length;
  const cap = Number(users.data?.maxMembers ?? 0);
  const hourly = Number(users.data?.signupsPerHour ?? 0);
  return (
    <section className="panel stack" aria-label="People">
      <div>
        <h2>People</h2>
        <p>
          {users.data?.signupOpen
            ? "Any Google account with a verified email can create an account."
            : "New accounts are closed. Only the people listed here can sign in."}
        </p>
        {users.data && (
          <p role="status">
            {cap > 0 ? `${members} of ${cap} places for members are used.` : `${members} members.`}{" "}
            {hourly > 0
              ? `At most ${hourly} new accounts can be created in an hour.`
              : "New accounts are not limited by the hour."}
          </p>
        )}
      </div>
      <State pending={users.isPending} error={users.isError} retry={users.refetch}>
        <ul className="stack">
          {items.map((item) => (
            <li key={item.id} className="between">
              <div>
                <h3>
                  {item.email} {item.role === "owner" && <span className="badge green">Owner</span>}
                  {item.disabledUtc && <span className="badge">Disabled</span>}
                </h3>
                <small>
                  Joined {when(item.createdUtc)} · Last seen {when(item.lastSeenUtc)}
                </small>
              </div>
              {item.role !== "owner" && (
                <div className="actions">
                  <button
                    disabled={busy}
                    onClick={() => void write(() => api.disableUser(item.id, !item.disabledUtc))}
                  >
                    {item.disabledUtc ? <UserCheck /> : <Ban />}
                    {item.disabledUtc ? "Enable" : "Disable"}
                  </button>
                  <button className="danger" disabled={busy} onClick={() => setRemoving(item.id)}>
                    <Trash2 />
                    Remove
                  </button>
                </div>
              )}
            </li>
          ))}
        </ul>
      </State>
      <ContextHint>
        Members have their own questions, planning, activity, Google connection, Gmail, OpenAI key
        and backups. The Google client, the Pub/Sub topic, ChatGPT sign-in and the MCP key stay with
        you. Sign-up limits are set on the host computer with DAY_MAX_MEMBERS and
        DAY_SIGNUPS_PER_HOUR. Members can also remove themselves.
      </ContextHint>
      {error && <p role="alert">{error}</p>}
      {target && (
        <Dialog title={`Remove ${target.email}`} close={() => setRemoving(null)}>
          <div className="stack">
            <p>
              Their questions, planning data, activity and assistant connections are deleted. This
              cannot be undone.
            </p>
            <div className="actions">
              <button data-focus onClick={() => setRemoving(null)}>
                Cancel
              </button>
              <button
                className="danger"
                onClick={() => {
                  setRemoving(null);
                  void write(() => api.removeUser(target.id));
                }}
              >
                Remove
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </section>
  );
}
