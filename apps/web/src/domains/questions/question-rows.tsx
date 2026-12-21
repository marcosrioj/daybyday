import { CircleCheck, CircleHelp, Hash } from "lucide-react";
import type { Question } from "../../shared/types/contracts";
import { RouteLink } from "../../shared/ui/route-link";
import { RowCheck } from "../../shared/ui/selection";
import { UpdatedTag } from "../../shared/ui/updated-tag";
import { questionUpdated } from "../../shared/lib/recent";
import { KnowledgeActions } from "./knowledge-actions";
import { Revision } from "./revision";

type Selection = { selected: string; select: (tag: string) => void };

// Answered and unanswered each carry an icon and a word, so colour is never the only cue.
export function AnswerState({ answered, id }: { answered: boolean; id?: string }) {
  const Icon = answered ? CircleCheck : CircleHelp;
  return (
    <span className="kind-tag" data-kind={answered ? "answered" : "unanswered"} id={id}>
      <Icon aria-hidden />
      {answered ? "Answered" : "Unanswered"}
    </span>
  );
}

export function QuestionTags({ tags, selected, select }: Selection & { tags: string[] }) {
  if (!tags.length) return null;
  return (
    <div className="question-tags">
      {tags.map((tag) => (
        <button
          key={tag}
          type="button"
          onClick={() => select(tag)}
          aria-label={"Filter by " + tag}
          aria-pressed={tag === selected}
        >
          <span>
            <Hash aria-hidden />
            {tag}
          </span>
        </button>
      ))}
    </div>
  );
}

type Selecting = {
  has: (row: Question) => boolean;
  toggle: (row: Question) => void;
  full: boolean;
};

type Props = Selection & {
  items: Question[];
  selection: Selecting;
  typing: boolean;
  fetching: boolean;
};

// Each row stays one block of title, answer preview, state, tags and actions. A narrow screen
// stacks the same content instead of dropping any of it.
export function QuestionRows({ items, selection, selected, select, typing, fetching }: Props) {
  return (
    <ul className="question-list" aria-label="Questions and answers">
      {items.map((item) => {
        const answered = !!item.answer;
        const described = (answered ? "preview-" : "state-") + item.id;
        return (
          <li
            key={item.id}
            className="q-row"
            data-kind={answered ? "answered" : "unanswered"}
            data-selected={selection.has(item) || undefined}
          >
            <RowCheck
              label={"Select " + item.question}
              checked={selection.has(item)}
              disabled={typing || (selection.full && !selection.has(item))}
              onChange={() => selection.toggle(item)}
            />
            <RouteLink
              className="record-title q-title"
              page="questions"
              path={["view", item.id]}
              aria-label={item.question}
              aria-describedby={described}
            >
              <strong>{item.question}</strong>
              {answered && (
                <span className="q-preview" id={"preview-" + item.id}>
                  {item.answer}
                </span>
              )}
            </RouteLink>
            <div className="q-meta">
              <AnswerState answered={answered} id={"state-" + item.id} />
              {questionUpdated(item) && <UpdatedTag />}
              <QuestionTags tags={item.tags} selected={selected} select={select} />
            </div>
            <Revision item={item} />
            <KnowledgeActions item={item} fetching={fetching || typing} />
          </li>
        );
      })}
    </ul>
  );
}
