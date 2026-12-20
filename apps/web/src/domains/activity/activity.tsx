import {
  ListFilters,
  ListFilterField,
  ListTable,
  ListResultSummary,
  ListRow,
} from "../../shared/ui/list-controls";
import { ListPagination, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  CalendarDays,
  ChevronRight,
  Diff,
  History,
  Tags,
  ListChecks,
  MessageSquareText,
  MessagesSquare,
  Plus,
  RefreshCw,
} from "lucide-react";
import { useRoute } from "../../shared/lib/route";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { ListLayout } from "../../shared/layout/page-layouts";
import type { Activity, ActivityFilters } from "../../shared/types/contracts";
import {
  ContextHint,
  Dialog,
  IconButton,
  SearchField,
  State,
  Status,
} from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { activityRecord, recordDestination } from "../planning/record-route";
import { ActionIcon } from "../../shared/ui/action-icon";
import { knowledgeActivity } from "../questions/knowledge-route";
import { ActivityDiff } from "./activity-diff";

const actions = new Map([
  ["tasks_list", "List tasks"],
  ["task_occurrences", "List task occurrences"],
  ["task_create", "Create task"],
  ["task_update", "Update task"],
  ["task_completion", "Complete or reopen task"],
  ["task_complete_day", "Complete task for one day"],
  ["task_delete", "Delete task"],
  ["events_list", "List events"],
  ["event_create", "Create event"],
  ["event_update", "Update event"],
  ["event_completion", "Complete or reopen event"],
  ["event_delete", "Delete event"],
  ["questions_list", "List questions"],
  ["question_get", "Read question"],
  ["question_tags", "List question tags"],
  ["question_create", "Create question"],
  ["question_update", "Update question"],
  ["question_delete", "Delete question"],
  ["tag_update", "Update tag"],
  ["tag_delete", "Delete tag"],
  ["activity_list", "Read activity"],
  ["activity_append", "Add details"],
  ["mail_send", "Send email"],
  ["mail_search", "Search email"],
  ["mail_get", "Read email"],
  ["mail_thread_get", "Read conversation"],
  ["mail_attachment_get", "Read email attachment"],
  ["mail_labels_list", "List Gmail labels"],
  ["mail_drafts_list", "List drafts"],
  ["mail_draft_get", "Read draft"],
  ["mail_reply", "Reply to email"],
  ["mail_forward", "Forward email"],
  ["mail_draft_create", "Create draft"],
  ["mail_draft_update", "Update draft"],
  ["mail_draft_delete", "Delete draft"],
  ["mail_draft_send", "Send draft"],
  ["mail_label_create", "Create Gmail label"],
  ["mail_label_update", "Update Gmail label"],
  ["mail_label_delete", "Delete Gmail label"],
  ["mail_modify", "Organize email"],
  ["mail_trash", "Move email to or from Trash"],
]);
const sources = new Map([
  ["mcp", "MCP"],
  ["web", "Web"],
  ["api", "API"],
  ["gmail", "Gmail"],
]);

function sourceLabel(value: string) {
  const source = value?.trim();
  return source ? (sources.get(source.toLowerCase()) ?? source) : "Unknown";
}

function useActivity(filters: Omit<ActivityFilters, "offset" | "limit">) {
  const { api } = useSession();
  const preference = usePageSize(
    filters.interactionId ? "history" : filters.target ? "record" : "activity",
  );
  const [page, setPage] = useState(0);
  const pageSize = preference.size;
  const params = { ...filters, offset: page * pageSize, limit: pageSize + 1 };
  const query = useQuery({
    queryKey: ["activity", params],
    queryFn: ({ signal }) => api.activity(params, signal),
    refetchInterval: 15_000,
  });
  const rows = query.data ?? [];
  if (page && query.isSuccess && !rows.length) setPage(0);
  return {
    page,
    setPage,
    preference,
    query,
    entries: rows.slice(0, pageSize),
    more: rows.length > pageSize,
  };
}

function Summary({ entry }: { entry: Activity }) {
  const { stamp } = useLocale();
  const Icon = entry.action.startsWith("task")
    ? ListChecks
    : entry.action.startsWith("event")
      ? CalendarDays
      : entry.action.startsWith("question")
        ? MessagesSquare
        : entry.action.startsWith("tag_")
          ? Tags
          : MessageSquareText;
  return (
    <span className="activity-summary">
      <span className="icon-block">
        <Icon aria-hidden />
      </span>
      <span>
        <strong>{actions.get(entry.action) ?? entry.action}</strong>
        <span className="meta">
          <span className="activity-source">
            Source · <bdi>{sourceLabel(entry.source)}</bdi>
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
  const { page, setPage, preference, query, entries, more } = useActivity({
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
            more={more}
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
  const { page, setPage, preference, query, entries, more } = useActivity(filters);
  const results = usePageTarget((next) => setPage(next - 1));
  const { zone, stamp } = useLocale();
  // Log details and target identifiers must stay out of request URLs.
  const term = search.trim().toLowerCase();
  const visible = term
    ? entries.filter((entry) =>
        [
          entry.detail,
          entry.outcome,
          entry.target,
          entry.id,
          entry.interactionId,
          entry.action,
          actions.get(entry.action),
        ].some((value) => value?.toLowerCase().includes(term)),
      )
    : entries;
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
          fetching={query.isFetching}
          clear={() => {
            setSearch("");
            change(initialFilters);
          }}
          search={
            <SearchField
              label="Search this activity page"
              placeholder="Search this page…"
              value={search}
              onChange={setSearch}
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
          <ListFilterField label="Status">
            <select
              aria-label="Status"
              value={filters.status}
              onChange={(e) => change({ status: e.target.value })}
            >
              <option value="">All statuses</option>
              {["Started", "Succeeded", "Failed", "Cancelled"].map((label) => (
                <option value={label.toLowerCase()} key={label}>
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
          <label className="activity-changes-filter">
            <input
              type="checkbox"
              checked={filters.changesOnly}
              onChange={(event) => change({ changesOnly: event.target.checked })}
            />
            Changes only
          </label>
        </ListFilters>
      }
    >
      <section className="panel list-results" ref={results.target} tabIndex={-1}>
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          <ListResultSummary
            items={[
              {
                label: "On this page",
                value: visible.length + " of " + entries.length,
                description:
                  "Text search applies to the current page. Filters apply to the full log.",
              },
              { label: "Time zone", value: zone },
            ]}
          >
            <IconButton
              label="Refresh activity"
              onClick={() => void query.refetch()}
              disabled={query.isFetching}
            >
              <RefreshCw />
            </IconButton>
          </ListResultSummary>
          {!entries.length ? (
            <p role="status">
              {count || term || page
                ? "No activity matches these filters."
                : "Interactions and changes will appear here as you use DayByDay."}
            </p>
          ) : !visible.length ? (
            <p role="status">
              No matches on this page.{" "}
              {more || page > 0
                ? "Try another page or change your search."
                : "Try a different search."}
            </p>
          ) : (
            <ListTable
              label="Interaction log"
              className="activity-table"
              columns={["Action", "Source", "Started", "Status", "Details"]}
            >
              {visible.map((entry) => (
                <ListRow
                  key={entry.id}
                  open={() => navigate(["view", entry.interactionId ?? entry.id])}
                  cells={[
                    <span className="activity-action">
                      <strong>{actions.get(entry.action) ?? entry.action}</strong>
                      {entry.hasChanges && (
                        <span className="badge blue">
                          <Diff aria-hidden /> Changes
                        </span>
                      )}
                    </span>,
                    <span>{sourceLabel(entry.source)}</span>,
                    <time dateTime={entry.startedUtc}>{stamp(entry.startedUtc)}</time>,
                    <Status status={entry.status} />,
                    <span className="list-preview">
                      <span>{entry.detail || entry.outcome || entry.target || "—"}</span>
                      <ChevronRight aria-hidden />
                    </span>,
                  ]}
                />
              ))}
            </ListTable>
          )}
          <ListPagination
            label="Activity pages"
            count={entries.length}
            preference={preference}
            page={page + 1}
            more={more}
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
  const { page, setPage, preference, query, entries, more } = useActivity({ target });
  const results = usePageTarget((next) => setPage(next - 1));
  const [action, id] = tail;
  return (
    <section
      className="panel record-history"
      aria-label="Activity"
      tabIndex={-1}
      ref={results.target}
    >
      <div className="between">
        <h2>Activity</h2>
        <IconButton
          label="Refresh activity"
          onClick={() => void query.refetch()}
          disabled={query.isFetching}
        >
          <RefreshCw />
        </IconButton>
      </div>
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
          more={more}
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
      <History aria-hidden />
    </ActionIcon>
  );
}
