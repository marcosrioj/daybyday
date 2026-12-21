import { ArrowRight, MessagesSquare, Plus } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { questionUpdated } from "../../shared/lib/recent";
import { RouteLink } from "../../shared/ui/route-link";
import { UpdatedTag } from "../../shared/ui/updated-tag";
import { AnswerState } from "./question-rows";
import type { QuestionPulse } from "./question-pulse";

// An updated range holds local dates, both included, in the selected time zone.
export type QuestionTarget =
  "all" | "unanswered" | "new" | { updatedFrom: string; updatedTo: string };
type Props = { pulse: QuestionPulse; today: string; open: (target: QuestionTarget) => void };

const plural = (count: number, word: string) => count + " " + word + (count === 1 ? "" : "s");

// Questions on Today: what changed each day, and what still needs an answer.
export function QuestionBoard({ pulse, today, open }: Props) {
  const { date, intl } = useLocale();
  const peak = Math.max(1, ...pulse.days.map(({ updated }) => updated));
  const empty = !pulse.pending && !pulse.error && !pulse.updatedWeek && !pulse.unanswered.length;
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
          <div className="updated-days">
            <h3>Updated per day</h3>
            <ol aria-label="Questions updated in the last 7 days">
              {pulse.days.map(({ day, updated }) => {
                const name =
                  day === today
                    ? "Today"
                    : intl.formatDate(day + "T12:00:00Z", { timeZone: "UTC", weekday: "short" });
                return (
                  <li
                    key={day}
                    data-today={day === today || undefined}
                    data-empty={!updated || undefined}
                  >
                    <button
                      type="button"
                      aria-label={date(day, true) + ": " + plural(updated, "question") + " updated"}
                      title="Show these questions"
                      disabled={pulse.pending}
                      onClick={() => open({ updatedFrom: day, updatedTo: day })}
                    >
                      <strong>{pulse.pending ? "–" : updated}</strong>
                      <span className="updated-bar" aria-hidden>
                        <i
                          style={{
                            blockSize: Math.max(updated ? 12 : 0, (updated / peak) * 100) + "%",
                          }}
                        />
                      </span>
                      <small>{name}</small>
                    </button>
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
                    {questionUpdated(item) && <UpdatedTag />}
                  </li>
                ))}
              </ul>
            ) : (
              <p role="status">{pulse.pending ? "Loading…" : "Every question has an answer."}</p>
            )}
          </div>
          <div className="board-list">
            <h3>
              Updated this week
              <span>{pulse.updatedWeek + (pulse.truncated ? "+" : "")}</span>
            </h3>
            {pulse.latest.length ? (
              <ul>
                {pulse.latest.slice(0, 3).map((item) => (
                  <li key={item.id} data-kind={item.answer ? "answered" : "unanswered"}>
                    <RouteLink page="questions" path={["view", item.id]} className="record-link">
                      {item.question}
                    </RouteLink>
                    <span className="board-tags">
                      <AnswerState answered={!!item.answer} />
                      {questionUpdated(item) && <UpdatedTag />}
                    </span>
                  </li>
                ))}
              </ul>
            ) : (
              <p role="status">
                {pulse.pending ? "Loading…" : "Nothing updated in the last 7 days."}
              </p>
            )}
            {pulse.latest.length > 0 && (
              <button
                type="button"
                className="inline-link"
                onClick={() =>
                  open({ updatedFrom: pulse.days[0].day, updatedTo: pulse.days.at(-1)!.day })
                }
              >
                All updated this week <ArrowRight aria-hidden />
              </button>
            )}
          </div>
        </div>
      )}
    </section>
  );
}
