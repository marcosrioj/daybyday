import { useId, useMemo, useState } from "react";
import type { Activity } from "../../shared/types/contracts";
import { changeLines } from "./change-lines";

const pageSize = 80;
const processingPrefix = "Message · ";

function FieldDiff({ lines }: { lines: ReturnType<typeof changeLines> }) {
  const [limit, setLimit] = useState(pageSize);
  return (
    <>
      {lines.slice(0, limit).map(({ kind, number, text }) => {
        const removed = kind === "removed";
        const Tag = removed ? "del" : "ins";
        return (
          <Tag key={kind + number}>
            <span className="sr-only">
              {removed ? "Removed" : "Added"} line {number}
            </span>
            <span className="diff-gutter" aria-hidden>
              {number} {removed ? "−" : "+"}
            </span>
            <code dir="auto">{text || <em>Empty line</em>}</code>
          </Tag>
        );
      })}
      {lines.length > limit && (
        <button type="button" className="inline-link" onClick={() => setLimit(limit + pageSize)}>
          Show {Math.min(pageSize, lines.length - limit)} more
        </button>
      )}
    </>
  );
}

export function ActivityDiff({ changes }: { changes: NonNullable<Activity["changes"]> }) {
  const title = useId();
  const processing = changes.filter(({ field }) => field.startsWith(processingPrefix));
  const fields = useMemo(
    () =>
      changes
        .filter(({ field }) => !field.startsWith(processingPrefix))
        .filter(
          ({ before, after }) =>
            before !== after || before === "[redacted]" || before === "[value too long]",
        )
        .map(({ field, before, after }) => ({
          field,
          lines: changeLines(before, after),
          withheld: before === after ? before : null,
        })),
    [changes],
  );
  return (
    <>
      {processing.length > 0 && (
        <section className="activity-diff" aria-label="Message processing">
          <h3>Message processing</h3>
          <ol className="message-steps">
            {processing.map(({ field, after }) => (
              <li key={field}>
                <strong>{field.slice(processingPrefix.length)}</strong>
                <p className="message-text">{after}</p>
              </li>
            ))}
          </ol>
        </section>
      )}
      {fields.length > 0 && (
        <section className="activity-diff" aria-labelledby={title}>
          <div className="between">
            <h3 id={title}>Changes</h3>
            <div className="actions" aria-hidden>
              {fields.some(({ lines }) => lines.some((line) => line.kind === "removed")) && (
                <span className="badge red">− Removed</span>
              )}
              {fields.some(({ lines }) => lines.some((line) => line.kind === "added")) && (
                <span className="badge green">+ Added</span>
              )}
            </div>
          </div>
          {fields.map(({ field, lines, withheld }) => (
            <div className="activity-field" key={field}>
              <h4>{field}</h4>
              {lines.length ? (
                <FieldDiff lines={lines} />
              ) : (
                <p>{withheld ? "Value changed " + withheld : "Line endings changed."}</p>
              )}
            </div>
          ))}
        </section>
      )}
    </>
  );
}
