import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  CheckCheck,
  FilePenLine,
  MailPlus,
  MailQuestion,
  RefreshCw,
  RotateCcw,
  Settings2,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { ListLayout } from "../../shared/layout/page-layouts";
import { useSearchTerm } from "../../shared/lib/search-term";
import type { Message, MessageStatus } from "../../shared/types/contracts";
import { ContextHint, EmptyState, IconButton, SearchField, State } from "../../shared/ui/controls";
import { ListFilterField, ListFilters } from "../../shared/ui/list-controls";
import { ListPagination, lastPage, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { RouteLink } from "../../shared/ui/route-link";
import { EncryptionNote } from "../settings/encryption-notice";
import { shownNumber } from "../sms/use-sms";
import { can, canReprocess, mailboxesOf, useAccountName } from "./accounts";
import { reasonText } from "./message-text";
import { ThreadRow } from "./thread-row";
import { smsOn } from "./use-messages";

const writer = ({ channel, leg, email, participant }: Message) =>
  channel === "email"
    ? email?.from || "an unknown sender"
    : leg === "participant"
      ? participant || "a person you removed"
      : "your phone";

// Messages that belong to no conversation for certain. DayByDay did nothing with them and never guesses.
function Reviews({ accounts }: Pick<MessageStatus, "accounts">) {
  const { api, write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const [page, setPage] = useState(0);
  const preference = usePageSize("reviews");
  const query = useQuery({
    queryKey: ["messages", "reviews", page, preference.size],
    queryFn: ({ signal }) => api.messageReviews(page * preference.size, preference.size, signal),
    refetchInterval: 30_000,
  });
  const results = usePageTarget((next) => setPage(next - 1));
  const items = query.data?.items ?? [];
  const total = Number(query.data?.total ?? 0);
  if (query.isSuccess && page > lastPage(total, preference.size))
    setPage(lastPage(total, preference.size));
  if (query.isError) return <State error pending={false} retry={query.refetch} />;
  if (!items.length && !error) return null;
  return (
    <section
      className="panel stack"
      aria-label="Messages to review"
      ref={results.target}
      tabIndex={-1}
    >
      <div>
        <h2>
          <MailQuestion aria-hidden /> Messages to review
        </h2>
        <p>
          DayByDay did nothing with these and passed them on to nobody. Read them and decide
          yourself.
        </p>
      </div>
      <ul className="failure-list">
        {items.map((message) => (
          <li key={message.id}>
            <div>
              <strong>From {writer(message)}</strong>
              <p className="message-text">{message.text || "No words"}</p>
              {message.reason && <small>{reasonText(message.reason, message.channel, true)}</small>}
              <time dateTime={message.createdUtc}>{stamp(message.createdUtc)}</time>
            </div>
            {message.direction === "in" &&
              accounts.some(
                (row) => row.account.channel === message.channel && canReprocess(row),
              ) && (
                <RouteLink
                  page="messages"
                  path={["reprocess", message.channel, message.id]}
                  className="record-link"
                >
                  <RotateCcw aria-hidden />
                  Reprocess
                </RouteLink>
              )}
            <button disabled={busy} onClick={() => void write(() => api.reviewMessage(message.id))}>
              <CheckCheck aria-hidden />
              Mark as reviewed
            </button>
          </li>
        ))}
      </ul>
      {error && <p role="alert">{error}</p>}
      <ListPagination
        label="Review pages"
        page={page + 1}
        count={items.length}
        total={total}
        preference={preference}
        change={results.navigate}
      />
    </section>
  );
}

// Why nothing is here yet, and the one step that changes it.
function Nothing({ status }: { status: MessageStatus }) {
  const mailboxes = mailboxesOf(status.accounts);
  const saves = mailboxes.some(({ keptUtc }) => keptUtc);
  return (
    <EmptyState title="No conversations yet">
      <p>
        {mailboxes.length && !saves
          ? "Your mailbox is connected, and none of its email is saved here. Choose to save new email, and it appears with everything that DayByDay does with it."
          : saves
            ? "New email appears here when it arrives. You can also copy earlier email from your mailbox."
            : "The messages that you send and receive appear here."}
      </p>
      <RouteLink page="settings" path={["messages"]} className="record-link">
        <Settings2 aria-hidden />
        Message settings
      </RouteLink>
    </EmptyState>
  );
}

const noFilters = {
  linkedOnly: false,
  channel: "",
  accountId: "",
  state: "",
  participantId: "",
  unread: false,
  needsReview: false,
};

export function Inbox({ status }: { status: MessageStatus }) {
  const { api } = useSession();
  const nameOf = useAccountName();
  const { sms, accounts } = status;
  const mailboxes = mailboxesOf(accounts);
  const [filters, setFilters] = useState({ ...noFilters, linkedOnly: true });
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(0);
  const preference = usePageSize("messages");
  // The server looks in names, titles and texts, which only it can open. The words travel in a header.
  const typed = useSearchTerm(search);
  const params = {
    ...filters,
    search: typed || undefined,
    offset: page * preference.size,
    limit: preference.size,
  };
  const query = useQuery({
    queryKey: ["messages", "threads", params],
    queryFn: ({ signal }) => api.messageThreads(params, signal),
    refetchInterval: 15_000,
  });
  const results = usePageTarget((next) => setPage(next - 1));
  const threads = query.data?.items ?? [];
  const total = Number(query.data?.total ?? 0);
  if (query.isSuccess && page > lastPage(total, preference.size))
    setPage(lastPage(total, preference.size));
  const count = Object.values(filters).filter(Boolean).length;
  function change(next: Partial<typeof noFilters>) {
    setPage(0);
    setFilters({ ...filters, ...next });
  }
  // The list of people is the one of the phone, so it has no meaning for a mailbox.
  const texting = !!sms?.participants.length && filters.channel !== "email";
  return (
    <ListLayout
      filters={
        <ListFilters
          query={search}
          count={count}
          fetching={query.isFetching || typed !== search.trim()}
          clear={() => {
            setSearch("");
            change(noFilters);
          }}
          search={
            <SearchField
              label="Search messages"
              placeholder="Search names, titles and messages…"
              value={search}
              onChange={(value) => {
                setSearch(value.slice(0, 100));
                setPage(0);
              }}
            />
          }
        >
          <ListFilterField label="Channel">
            <select
              value={filters.channel}
              onChange={(event) =>
                change({ channel: event.target.value, accountId: "", participantId: "" })
              }
            >
              <option value="">Email and SMS</option>
              <option value="email">Email</option>
              <option value="sms">SMS</option>
            </select>
          </ListFilterField>
          {accounts.length > 1 && (
            <ListFilterField label="Account">
              <select
                value={filters.accountId}
                onChange={(event) => change({ accountId: event.target.value })}
              >
                <option value="">All accounts</option>
                {accounts
                  .filter(({ account }) => !filters.channel || account.channel === filters.channel)
                  .map(({ account }) => (
                    <option key={account.id} value={account.id}>
                      {nameOf(account)}
                    </option>
                  ))}
              </select>
            </ListFilterField>
          )}
          <ListFilterField label="Status">
            <select
              value={filters.state}
              onChange={(event) => change({ state: event.target.value })}
            >
              <option value="">Open and closed</option>
              <option value="open">Open</option>
              <option value="closed">Closed</option>
            </select>
          </ListFilterField>
          {texting && (
            <ListFilterField label="Person">
              <select
                value={filters.participantId}
                onChange={(event) => change({ participantId: event.target.value })}
              >
                <option value="">Everyone</option>
                {sms.participants.map((person) => (
                  <option key={person.id} value={person.id}>
                    {person.label}
                  </option>
                ))}
              </select>
            </ListFilterField>
          )}
        </ListFilters>
      }
    >
      {!smsOn(sms) && !mailboxes.some(({ connected }) => connected) && (
        <p className="notice" role="status">
          Nothing is connected now, so no message can come or go. You can still read what is saved.
        </p>
      )}
      {!filters.linkedOnly && <Reviews accounts={accounts} />}
      <section className="panel list-results" ref={results.target} tabIndex={-1}>
        <div className="overview-bar">
          <div className="kind-filters" role="group" aria-label="Show">
            <button
              type="button"
              className="kind-chip"
              aria-pressed={filters.linkedOnly}
              onClick={() => change({ linkedOnly: !filters.linkedOnly })}
            >
              Linked only
            </button>
            <button
              type="button"
              className="kind-chip"
              aria-pressed={filters.unread}
              onClick={() => change({ unread: !filters.unread })}
            >
              Unread
            </button>
            <button
              type="button"
              className="kind-chip"
              aria-pressed={filters.needsReview}
              onClick={() => change({ needsReview: !filters.needsReview })}
            >
              Needs review
            </button>
          </div>
          <small className="overview-note" role="status">
            {total} {total === 1 ? "conversation" : "conversations"}
          </small>
          <div className="actions overview-actions">
            {mailboxes.some((item) => can(item, "send") || can(item, "drafts")) && (
              <RouteLink page="messages" path={["new"]} className="record-link">
                <MailPlus aria-hidden />
                Write an email
              </RouteLink>
            )}
            <RouteLink page="messages" path={["drafts"]} className="record-link">
              <FilePenLine aria-hidden />
              Drafts{Number(status.drafts) > 0 && ` · ${Number(status.drafts)}`}
            </RouteLink>
            {status.accounts.some(canReprocess) && (
              <RouteLink page="messages" path={["reprocess"]} className="record-link">
                <RotateCcw aria-hidden />
                Reprocess messages
              </RouteLink>
            )}
            <EncryptionNote />
            <RouteLink page="settings" path={["messages"]} className="record-link">
              <Settings2 aria-hidden />
              Message settings
            </RouteLink>
            <IconButton
              label="Refresh messages"
              disabled={query.isFetching}
              onClick={() => void query.refetch()}
            >
              <RefreshCw />
            </IconButton>
          </div>
        </div>
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          {threads.length ? (
            <ul className="message-list" aria-label="Conversations">
              {threads.map((thread) => (
                <ThreadRow key={thread.id} thread={thread} />
              ))}
            </ul>
          ) : filters.linkedOnly && count === 1 && !typed && status.hasHistory ? (
            <p role="status">
              No conversations are linked to a task or event. Turn off <strong>Linked only</strong>{" "}
              to see all messages.
            </p>
          ) : count > Number(filters.linkedOnly) || typed ? (
            <p role="status">No conversation matches these filters.</p>
          ) : (
            <Nothing status={status} />
          )}
          <ListPagination
            label="Conversation pages"
            page={page + 1}
            count={threads.length}
            total={total}
            preference={preference}
            change={results.navigate}
          />
        </State>
        <ContextHint>
          {mailboxes.length > 0 &&
            "Reading an email here changes nothing in your mailbox, and only saved email is here. "}
          {smsOn(sms) &&
            `Texts come to ${sms?.serviceNumber ? shownNumber(sms.serviceNumber.number) : "your service number"}. `}
          Linked only shows conversations about a task or event. Turn it off to see other messages,
          including suggestions waiting for your review.
        </ContextHint>
      </section>
    </ListLayout>
  );
}
