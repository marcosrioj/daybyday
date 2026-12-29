import { ListFilters, ListFilterField } from "../../shared/ui/list-controls";
import { ListPagination, lastPage, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  Activity as ActivityIcon,
  CalendarDays,
  ChevronRight,
  Diff,
  ListChecks,
  MessagesSquare,
  Plus,
  RefreshCw,
  Tags,
} from "lucide-react";
import { useRoute } from "../../shared/lib/route";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { useSearchTerm } from "../../shared/lib/search-term";
import { ListLayout } from "../../shared/layout/page-layouts";
import type { Activity, ActivityFilters } from "../../shared/types/contracts";
import {
  ContextHint,
  Dialog,
  IconButton,
  SearchField,
  State,
  Status,
  statuses,
} from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { SectionTitle } from "../../shared/ui/section-title";
import { activityRecord, recordDestination } from "../planning/record-route";
import { ActionIcon } from "../../shared/ui/action-icon";
import { knowledgeActivity } from "../questions/knowledge-route";
import { EncryptionNote } from "../settings/encryption-notice";
import { ActivityDiff } from "./activity-diff";
import { actionIcon, actions } from "./activity-labels";
import { sourceLabel, sources } from "../../shared/lib/source";
import { ActivityRows } from "./activity-rows";

function useActivity(filters: Omit<ActivityFilters, "offset" | "limit">) {
  const { api } = useSession();
  const preference = usePageSize(
    filters.interactionId ? "history" : filters.target ? "record" : "activity",
  );
  const [page, setPage] = useState(0);
  const pageSize = preference.size;
  const params = { ...filters, offset: page * pageSize, limit: pageSize };
  const query = useQuery({
    queryKey: ["activity", params],
    queryFn: ({ signal }) => api.activity(params, signal),
    refetchInterval: 15_000,
  });
  const total = Number(query.data?.total ?? 0);
  // New entries or a smaller filter result can leave this page past the end: go to the last page.
  if (query.isSuccess && page > lastPage(total, pageSize)) setPage(lastPage(total, pageSize));
  return { page, setPage, preference, query, entries: query.data?.items ?? [], total };
}

function Summary({ entry }: { entry: Activity }) {
  const { stamp } = useLocale();
  const Icon = actionIcon(entry.action);
  return (
    <span className="activity-summary">
      <span className="icon-block">
        <Icon aria-hidden />
      </span>
      <span>
        <strong>{actions.get(entry.action) ?? entry.action}</strong>
        <span className="meta">
          <span className="activity-source">
            Source · <bdi>{sourceLabel(entry)}</bdi>
          </span>
          <time dateTime={entry.startedUtc}>{stamp(entry.startedUtc)}</time>
        </span>
      </span>
      <Status status={entry.status} />
    </span>
  );
}

function AppendDetail({ interactionId, added }: { interactionId: string; added: () => void }) {
  const { api, busy, write, error } = useWrite();
  const [detail, setDetail] = useState("");
  function submit(event: FormEvent) {
    event.preventDefault();
    if (!detail.trim() || busy) return;
    void write(
      () => api.appendActivity({ interactionId, detail: detail.trim() }),
      () => {
        setDetail("");
        added();
      },
    );
  }
  return (
    <form className="stack" autoComplete="off" onSubmit={submit}>
      <label>
        Details
        <textarea
          value={detail}
          maxLength={2000}
          rows={3}
          required
          readOnly={busy}
          onChange={(event) => setDetail(event.target.value)}
        />
      </label>
      <ContextHint>
        Details stay in the activity log and may be read by MCP clients. Leave out sensitive
        information.
      </ContextHint>
      {error && <p role="alert">{error}</p>}
      <div className="between">
        <small>{detail.length} / 2,000</small>
        <button type="submit" className="primary" disabled={!detail.trim() || busy}>
          <Plus />
          Add to log
        </button>
      </div>
    </form>
  );
}

function Interaction({
  interactionId,
  root = [],
  target,
}: {
  interactionId: string;
  root?: string[];
  target?: string;
}) {
  const { path, navigate, returnTo } = useRoute();
  const action = path[root.length];
  const { page, setPage, preference, query, entries, total } = useActivity({
    interactionId,
    target,
  });
  const results = usePageTarget<HTMLDivElement>((next) => setPage(next - 1));
  const { stamp, zone } = useLocale();
  const canAppend = entries.some(
    (row) => row.action !== "activity_append" || row.interactionId === interactionId,
  );
  const composing = action === "append";
  return (
    <Dialog
      title="Interaction details"
      close={() => (root.length ? returnTo(root, true) : navigate(root, true))}
    >
      <div className="stack" ref={results.target} tabIndex={-1}>
        <details hidden={!canAppend} className="activity-compose" open={composing}>
          <summary
            data-focus
            onClick={(e) => {
              e.preventDefault();
              navigate([...root, composing ? "view" : "append", interactionId], !!root.length);
            }}
          >
            Add details
          </summary>
          <AppendDetail interactionId={interactionId} added={() => setPage(0)} />
        </details>
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          {!entries.length && <p role="status">This interaction is unavailable.</p>}
          <ContextHint>Newest first · {zone}</ContextHint>
          <ol className="activity-thread" aria-label="Interaction history">
            {entries.map((entry) => (
              <li key={entry.id}>
                <Summary entry={entry} />
                {!root.length && <RelatedRecord entry={entry} interactionId={interactionId} />}
                {entry.detail && <p className="summary">{entry.detail}</p>}
                {entry.outcome && <p>{entry.outcome}</p>}
                {entry.changes && <ActivityDiff changes={entry.changes} />}
                {entry.target && entry.target !== interactionId && (
                  <small>Target · {entry.target}</small>
                )}
                {entry.finishedUtc && (
                  <small>
                    Finished · <time dateTime={entry.finishedUtc}>{stamp(entry.finishedUtc)}</time>
                  </small>
                )}
              </li>
            ))}
          </ol>
          <ListPagination
            label="Interaction pages"
            page={page + 1}
            count={entries.length}
            preference={preference}
            total={total}
            change={results.navigate}
          />
        </State>
        <div className="activity-reference">
          <small>Interaction ID</small>
          <code>{interactionId}</code>
        </div>
      </div>
    </Dialog>
  );
}

const initialFilters = { action: "", status: "", source: "", changesOnly: false };
export function ActivityPage() {
  const [filters, setFilters] = useState(initialFilters);
  const [search, setSearch] = useState("");
  const { path, navigate } = useRoute();
  const [action, id] = path;
  // The server matches the text. It travels in a header, so log text stays out of request URLs.
  const typed = useSearchTerm(search);
  const { page, setPage, preference, query, entries, total } = useActivity({
    ...filters,
    search: typed || undefined,
  });
  const results = usePageTarget((next) => setPage(next - 1));
  const { zone } = useLocale();
  const count = Object.values(filters).filter(Boolean).length;
  function change(next: Partial<typeof initialFilters>) {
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
            change(initialFilters);
          }}
          search={
            <SearchField
              label="Search activity"
              placeholder="Search activity…"
              value={search}
              onChange={(value) => {
                setSearch(value.slice(0, 100));
                setPage(0);
              }}
            />
          }
        >
          <ListFilterField label="Action">
            <select
              aria-label="Action"
              value={filters.action}
              onChange={(e) => change({ action: e.target.value })}
            >
              <option value="">All actions</option>
              {[...actions].map(([action, label]) => (
                <option value={action} key={action}>
                  {label}
                </option>
              ))}
            </select>
          </ListFilterField>
          <ListFilterField label="Source">
            <select
              aria-label="Source"
              value={filters.source}
              onChange={(e) => change({ source: e.target.value })}
            >
              <option value="">All sources</option>
              {[...sources].map(([source, label]) => (
                <option key={source} value={source}>
                  {label}
                </option>
              ))}
            </select>
          </ListFilterField>
        </ListFilters>
      }
    >
      <section className="panel list-results activity-results" ref={results.target} tabIndex={-1}>
        <div className="overview-bar activity-overview">
          <div className="kind-groups">
            <div className="kind-filters" role="group" aria-label="Status">
              {[...statuses].map(([status, [label, Icon]]) => {
                const selected = filters.status === status;
                return (
                  <button
                    key={status}
                    type="button"
                    className="kind-chip"
                    data-kind={status}
                    data-alert={
                      (status === "failed" &&
                        !selected &&
                        entries.some((entry) => entry.status === "failed")) ||
                      undefined
                    }
                    aria-pressed={selected}
                    title={selected ? "Show every status" : "Show only " + label.toLowerCase()}
                    onClick={() => change({ status: selected ? "" : status })}
                  >
                    <Icon aria-hidden />
                    {label}
                    {selected && <span>{total}</span>}
                  </button>
                );
              })}
            </div>
            <div className="kind-filters" role="group" aria-label="Changes">
              <button
                type="button"
                className="kind-chip"
                data-kind="changes"
                aria-pressed={filters.changesOnly}
                title="Show only interactions that changed a task, event, question or tag"
                onClick={() => change({ changesOnly: !filters.changesOnly })}
              >
                <Diff aria-hidden />
                Changes only
              </button>
            </div>
          </div>
          <small className="overview-note" role="status">
            {total} {total === 1 ? "entry" : "entries"} · {zone}
          </small>
          <div className="actions overview-actions">
            <EncryptionNote />
            <IconButton
              label="Refresh activity"
              onClick={() => void query.refetch()}
              disabled={query.isFetching}
            >
              <RefreshCw />
            </IconButton>
          </div>
        </div>
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          {!entries.length ? (
            <p role="status">
              {count || typed || page
                ? "No activity matches these filters."
                : "Interactions and changes will appear here as you use DayByDay."}
            </p>
          ) : (
            <ActivityRows
              entries={entries}
              open={(entry) => navigate(["view", entry.interactionId ?? entry.id])}
            />
          )}
          <ListPagination
            label="Activity pages"
            count={entries.length}
            preference={preference}
            page={page + 1}
            total={total}
            change={results.navigate}
          />
        </State>
      </section>
      {path.length === 2 && id && ["view", "append"].includes(action) && (
        <Interaction key={id} interactionId={id} />
      )}
    </ListLayout>
  );
}

function RelatedRecord({ entry, interactionId }: { entry: Activity; interactionId: string }) {
  const linked = knowledgeActivity(entry);
  if (linked) {
    const Icon = linked.kind === "question" ? MessagesSquare : Tags;
    return (
      <RouteLink
        page="activity"
        path={["view", interactionId, linked.kind, "view", linked.id]}
        className="record-link"
      >
        <Icon aria-hidden /> View {linked.kind} <ChevronRight aria-hidden />
      </RouteLink>
    );
  }
  const ref = activityRecord(entry);
  if (!ref) return null;
  const destination = recordDestination("activity", ["view", interactionId], ref);
  return (
    <RouteLink {...destination} className="record-link">
      {ref.kind === "task" ? <ListChecks aria-hidden /> : <CalendarDays aria-hidden />}
      View {ref.kind}
      <ChevronRight aria-hidden />
    </RouteLink>
  );
}

export function RecordActivity({
  target,
  root,
  tail,
}: {
  target: string;
  root: string[];
  tail: string[];
}) {
  const { navigate } = useRoute();
  const { page, setPage, preference, query, entries, total } = useActivity({ target });
  const results = usePageTarget((next) => setPage(next - 1));
  const [action, id] = tail;
  return (
    <section
      className="panel record-history"
      aria-label="Activity"
      tabIndex={-1}
      ref={results.target}
    >
      <SectionTitle icon={ActivityIcon} title="Activity" level="h2">
        <IconButton
          label="Refresh activity"
          onClick={() => void query.refetch()}
          disabled={query.isFetching}
        >
          <RefreshCw />
        </IconButton>
      </SectionTitle>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {!entries.length ? (
          <p role="status">No activity recorded for this item yet.</p>
        ) : (
          <ol className="record-timeline">
            {entries.map((entry) => (
              <li key={entry.id}>
                <button
                  onClick={() => navigate([...root, "view", entry.interactionId ?? entry.id])}
                >
                  <Summary entry={entry} />
                  {(entry.detail || entry.outcome) && (
                    <span className="record-preview">{entry.detail || entry.outcome}</span>
                  )}
                  {entry.hasChanges && (
                    <span className="record-changes">
                      <Diff aria-hidden /> View changes
                    </span>
                  )}
                </button>
              </li>
            ))}
          </ol>
        )}
        <ListPagination
          label="Item activity pages"
          page={page + 1}
          count={entries.length}
          preference={preference}
          total={total}
          change={results.navigate}
        />
      </State>
      {id && ["view", "append"].includes(action) && (
        <Interaction key={id} target={target} root={root} interactionId={id} />
      )}
    </section>
  );
}

export function ActivityJump() {
  return (
    <ActionIcon
      label="Activity"
      hint="Jump to activity for this item"
      className="history-jump"
      onClick={() => {
        const panel = document.querySelector<HTMLElement>(".record-history");
        panel?.focus({ preventScroll: true });
        panel?.scrollIntoView({ block: "start" });
      }}
    >
      <ActivityIcon aria-hidden />
    </ActionIcon>
  );
}
