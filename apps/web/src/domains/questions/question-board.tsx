import { ArrowRight, MessagesSquare, Plus } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { RouteLink } from "../../shared/ui/route-link";
import { AnswerState } from "./question-rows";
import type { QuestionPulse } from "./question-pulse";

export type QuestionTarget = "all" | "unanswered" | "new";
type Props = { pulse: QuestionPulse; today: string; open: (target: QuestionTarget) => void };

const plural = (count: number, word: string) => count + " " + word + (count === 1 ? "" : "s");

// Questions on Today: what was added each day, and what still needs an answer.
export function QuestionBoard({ pulse, today, open }: Props) {
  const { date, intl } = useLocale();
  const peak = Math.max(1, ...pulse.days.map(({ added }) => added));
  const empty = !pulse.pending && !pulse.error && !pulse.addedWeek && !pulse.unanswered.length;
  return (
    <section className="panel question-board" aria-label="Questions this week">
      <div className="between">
        <h2>
          <span className="kind-tag" data-kind="question">
            <MessagesSquare aria-hidden />
            Questions
          </span>
          <span className="board-title">Saved guidance</span>
        </h2>
        <div className="actions">
          <button className="inline-link" onClick={() => open("all")}>
            All questions <ArrowRight aria-hidden />
          </button>
          <button className="primary" onClick={() => open("new")}>
            <Plus aria-hidden /> New question
          </button>
        </div>
      </div>
      {pulse.error ? (
        <p role="alert">
          Questions are unavailable.{" "}
          <button className="inline-link" onClick={pulse.retry}>
            Retry
          </button>
        </p>
      ) : empty ? (
        <p role="status">
          Nothing saved yet. Add a question so assistants can use your preferences.
        </p>
      ) : (
        <div className="question-board-body">
          <div className="added-days">
            <h3>Added per day</h3>
            <ol aria-label="Questions added in the last 7 days">
              {pulse.days.map(({ day, added }) => {
                const name =
                  day === today
                    ? "Today"
                    : intl.formatDate(day + "T12:00:00Z", { timeZone: "UTC", weekday: "short" });
                return (
                  <li
                    key={day}
                    data-today={day === today || undefined}
                    data-empty={!added || undefined}
                    aria-label={date(day, true) + ": " + plural(added, "question") + " added"}
                  >
                    <strong>{pulse.pending ? "–" : added}</strong>
                    <span className="added-bar" aria-hidden>
                      <i
                        style={{ blockSize: Math.max(added ? 12 : 0, (added / peak) * 100) + "%" }}
                      />
                    </span>
                    <small>{name}</small>
                  </li>
                );
              })}
            </ol>
          </div>
          <div className="board-list">
            <h3>
              Needs an answer
              <span>
                {pulse.unansweredCount === null
                  ? ""
                  : pulse.unansweredCount + (pulse.moreUnanswered ? "+" : "")}
              </span>
            </h3>
            {pulse.unanswered.length ? (
              <ul>
                {pulse.unanswered.slice(0, 3).map((item) => (
                  <li key={item.id} data-kind="unanswered">
                    <RouteLink page="questions" path={["view", item.id]} className="record-link">
                      {item.question}
                    </RouteLink>
                  </li>
                ))}
              </ul>
            ) : (
              <p role="status">{pulse.pending ? "Loading…" : "Every question has an answer."}</p>
            )}
          </div>
          <div className="board-list">
            <h3>
              Added this week
              <span>{pulse.addedWeek + (pulse.truncated ? "+" : "")}</span>
            </h3>
            {pulse.latest.length ? (
              <ul>
                {pulse.latest.slice(0, 3).map((item) => (
                  <li key={item.id} data-kind={item.answer ? "answered" : "unanswered"}>
                    <RouteLink page="questions" path={["view", item.id]} className="record-link">
                      {item.question}
                    </RouteLink>
                    <AnswerState answered={!!item.answer} />
                  </li>
                ))}
              </ul>
            ) : (
              <p role="status">
                {pulse.pending ? "Loading…" : "Nothing added in the last 7 days."}
              </p>
            )}
          </div>
        </div>
      )}
    </section>
  );
}
