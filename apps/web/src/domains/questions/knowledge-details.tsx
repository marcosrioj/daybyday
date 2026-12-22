import { Activity as PreservedView, useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ChevronRight, Hash, MessagesSquare, RefreshCw, Tags } from "lucide-react";
import { useSession } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { ApiFailure, message } from "../../platform/api";
import { useReadingWrite } from "../../shared/lib/reading-write";
import { useCloseEditor, useRoute } from "../../shared/lib/route";
import type { Question, TagDetails } from "../../shared/types/contracts";
import { Skeleton, State } from "../../shared/ui/controls";
import { FormattedText } from "../../shared/ui/formatted-text";
import { ListPagination, lastPage, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { RouteLink } from "../../shared/ui/route-link";
import { RecordActivity } from "../activity/activity";
import { QuestionEditor, TagEditor } from "./editor";
import { KnowledgeActions, questionCount } from "./knowledge-actions";
import { relatedDestination, type KnowledgeRoute } from "./knowledge-route";
import { AnswerState } from "./question-rows";
import { sourceLabel } from "../../shared/lib/source";

function QuestionFacts({ item, route }: { item: Question; route: KnowledgeRoute }) {
  const { page } = useRoute();
  const { stamp } = useLocale();
  return (
    <>
      {!!item.tags.length && (
        <div>
          <h3>Tags</h3>
          <div className="question-tags">
            {item.tags.map((tag, index) => {
              const id = item.tagIds?.[index];
              return id ? (
                <RouteLink
                  key={id}
                  className="record-link"
                  {...relatedDestination(page, route, "tag", id)}
                >
                  <span>
                    <Hash aria-hidden />
                    {tag}
                  </span>
                </RouteLink>
              ) : (
                <span key={tag}>#{tag}</span>
              );
            })}
          </div>
        </div>
      )}
      <dl className="data record-fields question-facts">
        <div>
          <dt>Created</dt>
          <dd>
            <time dateTime={item.createdUtc}>{stamp(item.createdUtc)}</time>
          </dd>
        </div>
        <div>
          <dt>Last updated</dt>
          <dd>
            <time dateTime={item.updatedUtc}>{stamp(item.updatedUtc)}</time>
          </dd>
        </div>
        <div>
          <dt>Updated via</dt>
          <dd>{sourceLabel(item)}</dd>
        </div>
        <div>
          <dt>Revision</dt>
          <dd>{item.version}</dd>
        </div>
      </dl>
    </>
  );
}

function LinkedQuestions({ tag, route }: { tag: TagDetails; route: KnowledgeRoute }) {
  const { api } = useSession();
  const { page } = useRoute();
  const [index, setIndex] = useState(0);
  const preference = usePageSize("linkedQuestions");
  const results = usePageTarget<HTMLDivElement>((next) => setIndex(next - 1));
  const params = { tagId: tag.id, limit: preference.size, offset: preference.size * index };
  const query = useQuery({
    queryKey: ["questions", params],
    queryFn: ({ signal }) => api.questions(params, signal),
    refetchInterval: 15_000,
    staleTime: 0,
  });
  const items = query.data?.items ?? [];
  const total = Number(query.data?.total ?? 0);
  if (query.isSuccess && index > lastPage(total, preference.size))
    setIndex(lastPage(total, preference.size));
  return (
    <div ref={results.target} tabIndex={-1} className="stack">
      <h3>Linked questions</h3>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {items.length ? (
          <ul className="record-children">
            {items.map((item) => (
              <li key={item.id}>
                <RouteLink
                  className="record-link"
                  {...relatedDestination(page, route, "question", item.id)}
                >
                  {item.question} <ChevronRight aria-hidden />
                </RouteLink>
                <AnswerState answered={!!item.answer} />
              </li>
            ))}
          </ul>
        ) : (
          <p role="status">No linked questions.</p>
        )}
        <ListPagination
          label="Linked question pages"
          page={index + 1}
          count={items.length}
          total={total}
          preference={preference}
          change={results.navigate}
        />
      </State>
    </div>
  );
}

function Overview({
  item,
  route,
  fetching,
  refresh,
}: {
  item: Question | TagDetails;
  route: KnowledgeRoute;
  fetching: boolean;
  refresh: () => Promise<Question | undefined>;
}) {
  const { busy, error, save } = useReadingWrite(refresh);
  const question = "question" in item;
  const Icon = question ? MessagesSquare : Tags;
  async function saveAnswer(answer: string) {
    if (!question || fetching || busy || !item.answer || answer === item.answer) return false;
    const result = await save(true, (api) =>
      api.updateQuestion(item, { question: item.question, tags: item.tags, answer }),
    );
    if (typeof result === "boolean") return result;
    return result.id === item.id &&
      result.answer === answer &&
      Number(result.version) === Number(item.version) + 1
      ? result.version
      : true;
  }
  return (
    <>
      <div className="record-heading">
        <span className="icon-block">
          <Icon aria-hidden />
        </span>
        <div>
          {question ? (
            <AnswerState answered={!!item.answer} />
          ) : (
            <span className="kind-tag" data-kind="tag">
              <Tags aria-hidden />
              {questionCount(item.count)}
            </span>
          )}
          <h2>{question ? item.question : "#" + item.tag}</h2>
        </div>
      </div>
      <KnowledgeActions item={item} route={route} fetching={fetching || busy} />
      {question && item.answer && (
        <FormattedText
          key={item.id}
          title="Answer"
          text={item.answer}
          revision={item.version}
          onSave={saveAnswer}
          busy={busy || fetching}
          maxLength={8000}
        />
      )}
      {error && <p role="alert">{error}</p>}
      {question ? (
        <QuestionFacts item={item} route={route} />
      ) : (
        <LinkedQuestions tag={item} route={route} />
      )}
    </>
  );
}

export default function KnowledgeDetails({ route }: { route: KnowledgeRoute }) {
  const { api } = useSession();
  const { navigate } = useRoute();
  const close = useCloseEditor(route);
  const { kind, id } = route.ref;
  const editing = route.tail[0] === "edit";
  const query = useQuery({
    queryKey: [kind, id],
    queryFn: async ({ signal }) => {
      const result =
        kind === "question" ? await api.question(id, signal) : await api.tag(id, signal);
      if (result.id !== id) throw new ApiFailure(404);
      return result;
    },
    gcTime: 0,
    retry: false,
    refetchInterval: 15_000,
    staleTime: 0,
  });
  const item = query.data;
  useEffect(() => {
    if (editing && !item && query.isError) navigate(route.root, true);
  }, [editing, item, query.isError, navigate, route.root]);
  return (
    <>
      <PreservedView mode={editing ? "hidden" : "visible"}>
        <div className="record-layout">
          <article className="panel stack record-overview">
            {query.isPending ? (
              <Skeleton label={"Loading " + kind + "…"} />
            ) : query.isSuccess ? (
              <Overview
                item={query.data}
                route={route}
                fetching={query.isFetching}
                refresh={async () => {
                  const latest = await query.refetch({ cancelRefetch: false });
                  if (latest.isSuccess && "question" in latest.data) return latest.data;
                }}
              />
            ) : (
              <>
                <h2>{kind === "question" ? "Question" : "Tag"} unavailable</h2>
                <p role="status">{message(query.error)} You can still review local activity.</p>
                <div className="actions">
                  <button onClick={() => void query.refetch()} disabled={query.isFetching}>
                    <RefreshCw aria-hidden /> Retry
                  </button>
                </div>
              </>
            )}
          </article>
          <RecordActivity target={route.target} root={route.root} tail={route.tail} />
        </div>
      </PreservedView>
      {editing &&
        (!item ? (
          <Skeleton label="Loading editor…" />
        ) : "question" in item ? (
          <QuestionEditor latest={item} unavailable={query.isError} close={close} saved={close} />
        ) : (
          <TagEditor latest={item} unavailable={query.isError} close={close} />
        ))}
    </>
  );
}
