import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Ban, ShieldCheck, ShieldOff, Trash2, UserCheck } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";

function when(value?: string | null) {
  return value ? new Date(value).toLocaleString() : "Never";
}

// An admin decides who may sign in and who else is an admin. A removed person's data is deleted.
export function People() {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const [removing, setRemoving] = useState<string | null>(null);
  const users = useQuery({ queryKey: ["users"], queryFn: api.users });
  const items = Array.isArray(users.data?.items) ? users.data.items : [];
  const target = items.find((item) => item.id === removing);
  const cap = Number(users.data?.maxUsers ?? 0);
  const hourly = Number(users.data?.signupsPerHour ?? 0);
  return (
    <section className="panel stack" aria-label="People">
      <div>
        <h2>People</h2>
        <p>
          {users.data?.signupOpen
            ? "Anyone with a verified account at a sign-in provider can create an account."
            : "New accounts are closed. Only the people listed here can sign in."}
        </p>
        {users.data && (
          <p role="status">
            {cap > 0
              ? `${items.length} of ${cap} accounts are used.`
              : `${items.length} ${items.length === 1 ? "account" : "accounts"}.`}{" "}
            {hourly > 0
              ? `At most ${hourly} new accounts can be created in an hour.`
              : "New accounts are not limited by the hour."}
          </p>
        )}
      </div>
      <State pending={users.isPending} error={users.isError} retry={users.refetch}>
        <ul className="stack">
          {items.map((item) => {
            const admin = item.role === "admin";
            return (
              <li key={item.id} className="between">
                <div>
                  <h3>
                    {item.email} {admin && <span className="badge green">Admin</span>}
                    {item.disabledUtc && <span className="badge">Disabled</span>}
                  </h3>
                  <small>
                    Joined {when(item.createdUtc)} · Last seen {when(item.lastSeenUtc)}
                  </small>
                </div>
                <div className="actions">
                  <button
                    disabled={busy}
                    onClick={() =>
                      void write(() => api.setUserRole(item.id, admin ? "user" : "admin"))
                    }
                  >
                    {admin ? <ShieldOff /> : <ShieldCheck />}
                    {admin ? "Remove admin" : "Make admin"}
                  </button>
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
              </li>
            );
          })}
        </ul>
      </State>
      <ContextHint>
        Everyone has their own questions, planning, activity, integrations, assistants and backups,
        and admins cannot see them. An admin can also open this Admin area. One admin always
        remains. Open or close sign-up and set the limits under Variables.
      </ContextHint>
      {error && <p role="alert">{error}</p>}
      {target && (
        <Dialog title={`Remove ${target.email}`} close={() => setRemoving(null)}>
          <div className="stack">
            <p>
              Their questions, planning data, activity, text messages, integrations, assistant
              connections and backups are deleted. This cannot be undone.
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
