import { useLocale } from "../../providers/preferences";
import type { Schema } from "../../shared/types/contracts";
import { ProblemCard } from "../messages/problem-card";

type Import = Schema["MailboxImportDto"];

const states = new Map([
  ["waiting", ["Waiting for its turn", "badge amber"]],
  ["running", ["Running", "badge blue"]],
  ["done", ["Finished", "badge green"]],
  ["cancelled", ["Cancelled", "badge"]],
  ["failed", ["Stopped", "badge red"]],
]);
const phases = new Map([
  ["messages", "DayByDay copies what you received and sent."],
  ["drafts", "DayByDay copies your drafts."],
  ["records", "DayByDay links the conversations to your tasks and events."],
]);

// How far the copy of earlier email came, with every email that it could not take.
export function MailboxImport({ item }: { item: Import }) {
  const { stamp, date } = useLocale();
  const [name, badge] = states.get(item.state) ?? ["Unknown", "badge"];
  const counts = [
    ["Found in the mailbox", item.found],
    ["Copied", item.saved],
    ["Were here already", item.known],
    ["Left out, such as spam", item.skipped],
    ["Gone from the mailbox", item.missing],
    ["Linked to tasks and events", item.linked],
  ] as const;
  return (
    <section className="stack" aria-label="Earlier email">
      <div className="actions">
        <h3>Earlier email</h3>
        <span className={badge}>{name}</span>
      </div>
      <p>
        From {date(item.sinceUtc.slice(0, 10))}.{" "}
        {item.finishedUtc
          ? `Ended ${stamp(item.finishedUtc)}`
          : `${phases.get(item.phase) ?? ""} It goes on by itself, also after a restart.`}
      </p>
      <dl className="data">
        {counts.map(([label, value]) => (
          <div key={label}>
            <dt>{label}</dt>
            <dd>{Number(value)}</dd>
          </div>
        ))}
      </dl>
      {item.error && <ProblemCard code={item.error} />}
    </section>
  );
}
