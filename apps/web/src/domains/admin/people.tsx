import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  ArrowRight,
  Ban,
  ShieldCheck,
  ShieldOff,
  Trash2,
  UserCheck,
  UserPlus,
  Users,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import type { Schema } from "../../shared/types/contracts";
import { Dialog, EmptyState, SearchField, State } from "../../shared/ui/controls";
import { ListFilterField, ListFilters } from "../../shared/ui/list-controls";
import { ListPagination, useListPage, usePageSize } from "../../shared/ui/pagination";
import { RouteLink } from "../../shared/ui/route-link";
import { SectionTitle } from "../../shared/ui/section-title";

function SignUp({ data }: { data: Schema["UserPageDto"] }) {
  const cap = Number(data.maxUsers);
  const hourly = Number(data.signupsPerHour);
  const count = data.items.length;
  return (
    <section className="panel stack">
      <SectionTitle title="Sign-up" icon={UserPlus} tone="green">
        <span className={data.signupOpen ? "badge green" : "badge"}>
          {data.signupOpen ? "Open" : "Closed"}
        </span>
      </SectionTitle>
      <div className="between">
        <div>
          <p>
            {data.signupOpen
              ? "Anyone with a verified account at a sign-in provider can create an account."
              : "New accounts are closed. Existing accounts can still sign in unless disabled."}
          </p>
          <small role="status">
            {count === 500
              ? cap
                ? `Account limit: ${cap}.`
                : "No account limit."
              : cap > 0
                ? `${count} of ${cap} accounts are used.`
                : `${count} ${count === 1 ? "account" : "accounts"}.`}{" "}
            {hourly > 0
              ? `At most ${hourly} new accounts can be created in an hour.`
              : "New accounts are not limited by the hour."}
          </small>
        </div>
        <RouteLink className="admin-link" page="admin" path={["variables"]}>
          Edit in Variables <ArrowRight aria-hidden />
        </RouteLink>
      </div>
    </section>
  );
}

export function People() {
  const { api } = useSession();
  const { stamp } = useLocale();
  const { write, busy, error } = useWrite();
  const [removing, setRemoving] = useState<string>();
  const [search, setSearch] = useState("");
  const [role, setRole] = useState("");
  const [status, setStatus] = useState("");
  const users = useQuery({ queryKey: ["users"], queryFn: api.users });
  const items = users.data?.items ?? [];
  const target = items.find((item) => item.id === removing);
  const filtered = items.filter(
    (item) =>
      item.email.toLowerCase().includes(search.toLowerCase().trim()) &&
      (!role || item.role === role) &&
      (!status || (status === "disabled") === !!item.disabledUtc),
  );
  const preference = usePageSize("people");
  const list = useListPage(filtered, JSON.stringify([search, role, status]), preference.size);
  const close = () => setRemoving(undefined);
  return (
    <State
      pending={users.isPending}
      error={users.isError}
      retry={users.refetch}
      keep={!!users.data}
    >
      {users.data && <SignUp data={users.data} />}
      <section className="panel stack" ref={list.target} tabIndex={-1}>
        <SectionTitle title="Accounts" icon={Users} count={String(filtered.length)} />
        {items.length === 500 && (
          <p className="notice">
            Only the first 500 accounts are listed. Search and filters apply to these accounts.
          </p>
        )}
        <ListFilters
          search={
            <SearchField
              label="Search accounts"
              placeholder="Search by email"
              value={search}
              onChange={setSearch}
            />
          }
          query={search}
          count={Number(!!role) + Number(!!status)}
          fetching={users.isFetching}
          clear={() => {
            setSearch("");
            setRole("");
            setStatus("");
          }}
        >
          <ListFilterField label="Role">
            <select value={role} onChange={(event) => setRole(event.target.value)}>
              <option value="">All roles</option>
              <option value="admin">Admins</option>
              <option value="user">Users</option>
            </select>
          </ListFilterField>
          <ListFilterField label="Sign-in">
            <select value={status} onChange={(event) => setStatus(event.target.value)}>
              <option value="">All accounts</option>
              <option value="enabled">Enabled</option>
              <option value="disabled">Disabled</option>
            </select>
          </ListFilterField>
        </ListFilters>
        {error && <p role="alert">{error}</p>}
        {filtered.length ? (
          <ul className="admin-rows">
            {list.rows.map((item) => {
              const admin = item.role === "admin";
              return (
                <li key={item.id} className="account-row">
                  <div className="account-info">
                    <div className="actions">
                      <strong>{item.email}</strong>
                      {admin && <span className="badge blue">Admin</span>}
                      {item.disabledUtc && <span className="badge amber">Disabled</span>}
                    </div>
                    <small>
                      Joined {stamp(item.createdUtc)} · Last seen{" "}
                      {item.lastSeenUtc ? stamp(item.lastSeenUtc) : "Never"}
                    </small>
                  </div>
                  <div className="actions" role="group" aria-label={"Manage " + item.email}>
                    <button
                      disabled={busy}
                      onClick={() =>
                        void write(() => api.setUserRole(item.id, admin ? "user" : "admin"))
                      }
                    >
                      {admin ? <ShieldOff aria-hidden /> : <ShieldCheck aria-hidden />}
                      {admin ? "Remove admin" : "Make admin"}
                    </button>
                    <button
                      disabled={busy}
                      onClick={() => void write(() => api.disableUser(item.id, !item.disabledUtc))}
                    >
                      {item.disabledUtc ? <UserCheck aria-hidden /> : <Ban aria-hidden />}
                      {item.disabledUtc ? "Enable" : "Disable"}
                    </button>
                    <button className="danger" disabled={busy} onClick={() => setRemoving(item.id)}>
                      <Trash2 aria-hidden /> Remove
                    </button>
                  </div>
                </li>
              );
            })}
          </ul>
        ) : (
          <EmptyState title={items.length ? "No matching accounts" : "No accounts to display"} />
        )}
        <ListPagination
          page={list.page}
          count={list.rows.length}
          change={list.change}
          total={filtered.length}
          preference={preference}
          disabled={busy}
        />
        <p className="hint">
          At least one admin must stay enabled. Disabling an account ends its sessions and stops its
          assistants, sync and messages.
        </p>
      </section>
      {target && (
        <Dialog title={`Remove ${target.email}`} close={close}>
          <div className="stack">
            <p>
              Their questions, planning data, activity, messages, integrations, assistant
              connections and backups are deleted. This cannot be undone.
            </p>
            <div className="actions">
              <button data-focus onClick={close}>
                Cancel
              </button>
              <button
                className="danger"
                disabled={busy}
                onClick={() => {
                  close();
                  void write(() => api.removeUser(target.id));
                }}
              >
                Remove
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </State>
  );
}
