import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, Mail, Smartphone } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { ContextHint, State } from "../../shared/ui/controls";
import { ListPagination, lastPage, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { RouteLink } from "../../shared/ui/route-link";
import { useAccountName } from "./accounts";
import { threadPath } from "./use-messages";

// Everything that was written and not sent, by the user or by an assistant, on every channel.
export function Drafts() {
  const { api } = useSession();
  const { stamp } = useLocale();
  const nameOf = useAccountName();
  const [page, setPage] = useState(0);
  const preference = usePageSize("drafts");
  const results = usePageTarget((next) => setPage(next - 1));
  const params = { offset: page * preference.size, limit: preference.size };
  const query = useQuery({
    queryKey: ["messages", "drafts", params],
    queryFn: ({ signal }) => api.messageDrafts(params, signal),
    refetchInterval: 30_000,
  });
  const drafts = query.data?.items ?? [];
  const total = Number(query.data?.total ?? 0);
  if (query.isSuccess && page > lastPage(total, preference.size))
    setPage(lastPage(total, preference.size));
  return (
    <div className="stack">
      <RouteLink page="messages" path={[]} back className="record-link">
        <ArrowLeft aria-hidden />
        Back to Messages
      </RouteLink>
      <section
        className="panel stack list-results"
        aria-label="Drafts"
        ref={results.target}
        tabIndex={-1}
      >
        <h2>Drafts</h2>
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          {drafts.length ? (
            <ul className="message-list" aria-label="Saved drafts">
              {drafts.map((draft) => {
                const Icon = draft.channel === "email" ? Mail : Smartphone;
                return (
                  <li key={draft.id} className="message-row">
                    <RouteLink
                      page="messages"
                      path={[...threadPath(draft.threadId), "draft", draft.id]}
                      className="message-row-link"
                    >
                      <span className="icon-block">
                        <Icon aria-hidden />
                      </span>
                      <span className="message-row-text">
                        <strong>{draft.subject || `To ${draft.recipient || "nobody yet"}`}</strong>
                        {draft.subject && (
                          <span className="message-people">
                            To {draft.recipient || "nobody yet"}
                          </span>
                        )}
                        <span className="message-last">{draft.text || "No words yet"}</span>
                        <span className="meta">
                          <time dateTime={draft.updatedUtc}>{stamp(draft.updatedUtc)}</time>
                          <span>
                            {draft.account ? nameOf(draft.account) : "SMS · disconnected"}
                          </span>
                        </span>
                      </span>
                      <span className="message-row-state">
                        {draft.needsReview && <span className="badge amber">Needs review</span>}
                      </span>
                    </RouteLink>
                  </li>
                );
              })}
            </ul>
          ) : (
            <p role="status">There are no drafts.</p>
          )}
          <ListPagination
            label="Draft pages"
            page={page + 1}
            count={drafts.length}
            total={total}
            preference={preference}
            change={results.navigate}
          />
          <ContextHint>
            A draft goes to nobody until you approve its final text. An email draft is also in your
            mailbox when DayByDay may change mail there.
          </ContextHint>
        </State>
      </section>
    </div>
  );
}
