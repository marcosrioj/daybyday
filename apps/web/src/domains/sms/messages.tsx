import { Activity as PreservedView, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { CheckCheck, MailQuestion, RefreshCw, Settings2 } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { ListLayout } from "../../shared/layout/page-layouts";
import { useRoute } from "../../shared/lib/route";
import { useSearchTerm } from "../../shared/lib/search-term";
import type { SmsStatus } from "../../shared/types/contracts";
import { ContextHint, IconButton, SearchField, State } from "../../shared/ui/controls";
import { ListFilterField, ListFilters } from "../../shared/ui/list-controls";
import { ListPagination, lastPage, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { RouteLink } from "../../shared/ui/route-link";
import { EncryptionNote } from "../settings/encryption-notice";
import { Conversation } from "./conversation";
import { reasonText } from "./sms-text";
import { ThreadRow } from "./thread-row";
import { shownNumber, smsOn, smsSettingsPath, useSms } from "./use-sms";

// Messages that belong to no conversation for certain. DayByDay did nothing with them and never guesses.
function Reviews() {
  const { api, write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const [page, setPage] = useState(0);
  const preference = usePageSize("reviews");
  const query = useQuery({
    queryKey: ["sms", "reviews", page, preference.size],
    queryFn: ({ signal }) => api.smsReviews(page * preference.size, preference.size, signal),
    refetchInterval: 30_000,
  });
  const results = usePageTarget((next) => setPage(next - 1));
  const items = query.data?.items ?? [];
  const total = Number(query.data?.total ?? 0);
  if (query.isSuccess && page > lastPage(total, preference.size))
    setPage(lastPage(total, preference.size));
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
              <strong>
                From{" "}
                {message.leg === "participant"
                  ? message.participant || "a person you removed"
                  : "your phone"}
              </strong>
              <p className="sms-text">{message.text || "No words"}</p>
              {message.reason && <small>{reasonText(message.reason)}</small>}
              <time dateTime={message.createdUtc}>{stamp(message.createdUtc)}</time>
            </div>
            <button
              disabled={busy}
              onClick={() => void write(() => api.reviewSmsMessage(message.id))}
            >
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

const noFilters = { participantId: "", unread: false, needsReview: false };

function Inbox({ status }: { status: SmsStatus }) {
  const { api } = useSession();
  const [filters, setFilters] = useState(noFilters);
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
    queryKey: ["sms", "threads", params],
    queryFn: ({ signal }) => api.smsThreads(params, signal),
    refetchInterval: smsOn(status) ? 15_000 : false,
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
          <ListFilterField label="Person">
            <select
              aria-label="Person"
              value={filters.participantId}
              onChange={(event) => change({ participantId: event.target.value })}
            >
              <option value="">Everyone</option>
              {status.participants.map((person) => (
                <option key={person.id} value={person.id}>
                  {person.label}
                </option>
              ))}
            </select>
          </ListFilterField>
        </ListFilters>
      }
    >
      {!smsOn(status) && (
        <p className="notice" role="status">
          Text messages are turned off on this installation. You can still read what is saved.
        </p>
      )}
      <Reviews />
      <section className="panel list-results" ref={results.target} tabIndex={-1}>
        <div className="overview-bar">
          <div className="kind-filters" role="group" aria-label="Show">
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
            <EncryptionNote />
            <RouteLink page="settings" path={smsSettingsPath} className="record-link">
              <Settings2 aria-hidden />
              SMS settings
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
            <ul className="sms-list" aria-label="Conversations">
              {threads.map((thread) => (
                <ThreadRow key={thread.id} thread={thread} />
              ))}
            </ul>
          ) : (
            <p role="status">
              {count || typed
                ? "No conversation matches these filters."
                : "Every text to your service number appears here, whoever sends it. To write first, open a task or an event."}
            </p>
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
          Every text to{" "}
          {status.serviceNumber ? shownNumber(status.serviceNumber.number) : "your service number"}{" "}
          appears here, whoever sends it. A conversation is with one person, and it can be about
          several tasks and events or about none. No text changes a date or a time without your yes.
        </ContextHint>
      </section>
    </ListLayout>
  );
}

// Text messages, the last changed conversation first. The list keeps its filters while a conversation is open.
export function MessagesPage() {
  const { path } = useRoute();
  const sms = useSms();
  const id = path[0] === "view" ? path[1] : undefined;
  return (
    <State pending={sms.isPending} error={sms.isError} retry={sms.refetch}>
      {sms.data && (
        <>
          <PreservedView mode={id ? "hidden" : "visible"}>
            <Inbox status={sms.data} />
          </PreservedView>
          {id && <Conversation key={id} id={id} />}
        </>
      )}
    </State>
  );
}
