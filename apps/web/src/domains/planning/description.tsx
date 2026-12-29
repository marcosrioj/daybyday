import { useState } from "react";
import { createPortal } from "react-dom";
import { TextAlignStart } from "lucide-react";
import { ApiFailure, type Api } from "../../platform/api";
import { useLocale } from "../../providers/preferences";
import { autoCompleteChecklist } from "../../shared/lib/checklist-preference";
import { readingLimit } from "../../shared/lib/reading-source";
import { useReadingWrite } from "../../shared/lib/reading-write";
import type { Entry } from "../../shared/types/contracts";
import { Dialog } from "../../shared/ui/controls";
import { FormattedText } from "../../shared/ui/formatted-text";
import { targetOf } from "./record-route";

function editable(item: Entry) {
  if (item.readOnly || !item.id || !item.etag || !item.title.trim()) return false;
  if (item.kind === "task") return !!item.listId && item.title.length <= 1024;
  return (
    item.title.length <= 240 && (!item.recurring || (!!item.seriesId && item.seriesId !== item.id))
  );
}

function updateDescription(api: Api, item: Entry, description: string, displayZone: string) {
  if (item.kind === "task") return api.saveItem({ ...item, description });
  // Preserve exact instants and the exclusive all-day end date. Leave optional
  // settings out of this update, including series-wide visibility.
  const { id, etag, title, zone, dueDate, endDate, startUtc, endUtc } = item;
  return api.saveEvent({
    id,
    etag,
    title,
    description,
    zone: zone || displayZone,
    dueDate,
    endDate,
    startUtc,
    endUtc,
    recurrence: "none",
  });
}

// A refresh may include another edit. Never apply a follow-up action to a
// different list, a moved occurrence or a newly edited description.
function matches(expected: Entry, current: Entry) {
  if (
    !editable(current) ||
    current.id !== expected.id ||
    current.etag === expected.etag ||
    current.title !== expected.title ||
    current.description !== expected.description ||
    current.completed !== expected.completed ||
    current.dueDate !== expected.dueDate
  )
    return false;
  if (expected.kind === "task") {
    return (
      current.kind === "task" &&
      current.listId === expected.listId &&
      current.parentId === expected.parentId &&
      current.deadline === expected.deadline
    );
  }
  return (
    current.kind === "event" &&
    current.endDate === expected.endDate &&
    current.startUtc === expected.startUtc &&
    current.endUtc === expected.endUtc &&
    current.seriesId === expected.seriesId &&
    current.recurring === expected.recurring &&
    current.attendeeCount === expected.attendeeCount &&
    current.location === expected.location &&
    current.zone === expected.zone &&
    current.visibility === expected.visibility
  );
}

type GuestReview = { etag: string; complete: boolean; decide: (approved: boolean) => void };

const read = (item: Entry) => ({ text: item.description, revision: item.etag });
const hasGuests = (item: Entry) => item.kind === "event" && Number(item.attendeeCount) > 0;

export function useDescription(
  item: Entry,
  fetching: boolean,
  refresh: (again?: boolean) => Promise<Entry | undefined>,
) {
  const { zone } = useLocale();
  const { busy, saving, error, text, save, saveText } = useReadingWrite({
    record: item,
    read,
    refresh,
  });
  const [review, setReview] = useState<GuestReview>();
  const [offer, setOffer] = useState<string>();
  const [warning, setWarning] = useState("");
  const subject = item.kind === "event" && item.recurring ? "this occurrence" : "this " + item.kind;
  const locked = !editable(item);
  const shared = hasGuests(item);
  // A change to a shared event needs an answer first, so it cannot follow another one at once.
  const blocked = busy || !!review || (shared && saving);
  const disabled = blocked || saving || fetching;
  const stale = locked || item.etag !== review?.etag;

  function decide(approved: boolean) {
    review?.decide(approved && !stale && !fetching);
    setReview(undefined);
  }
  async function complete(saved: Entry) {
    setOffer(undefined);
    const current = await save(saved.id, async (api) => {
      const receipt =
        saved.kind === "task"
          ? await api.setTaskCompletion(saved, true)
          : await api.setEventCompletion(saved.id, saved.etag, true);
      return receipt.id;
    });
    if (!current) {
      setWarning("Checklist saved. Completion could not be confirmed.");
      return saved.etag;
    }
    return current !== true && matches({ ...saved, completed: true }, current)
      ? current.etag
      : true;
  }
  async function change(description: string, completedChecklist: boolean) {
    if (blocked || locked) return false;
    const finish = completedChecklist && !item.completed;
    const automatic = finish && autoCompleteChecklist();
    if (shared) {
      const approved = await new Promise<boolean>((decide) =>
        setReview({ etag: item.etag, complete: automatic, decide }),
      );
      if (!approved) return false;
    }
    setOffer(undefined);
    setWarning("");
    return saveText(
      description,
      async (api, current, text) => {
        // Guests added since then need an answer too.
        if (!shared && hasGuests(current)) throw new ApiFailure(409, "revision_conflict");
        return (await updateDescription(api, current, text, zone)).id === item.id;
      },
      (saved) => {
        if (saved === true || !matches({ ...item, description }, saved)) {
          if (finish)
            setWarning(
              "Checklist saved. Review the latest details before marking " + subject + " done.",
            );
          return true;
        }
        if (automatic) return complete(saved);
        if (finish) setOffer(saved.etag);
        return saved.etag;
      },
    );
  }

  const description = (
    <>
      {text && (
        <FormattedText
          key={targetOf(item)}
          title="Description"
          icon={TextAlignStart}
          tone="blue"
          text={text}
          revision={item.etag}
          busy={blocked}
          onSave={locked ? undefined : change}
          allowAutoComplete={!locked && !item.completed}
          maxLength={item.kind === "task" ? readingLimit : 20000}
        />
      )}
      {offer === item.etag && !locked && !item.completed && (
        <div className="actions" role="status">
          <span>Checklist complete.</span>
          <button
            type="button"
            className="primary"
            disabled={disabled}
            onClick={() => void complete(item)}
          >
            Complete {subject}
          </button>
          <button type="button" disabled={disabled} onClick={() => setOffer(undefined)}>
            Keep open
          </button>
        </div>
      )}
      {(warning || error) && (
        <p role="alert">
          {warning} {error}
        </p>
      )}
      {review &&
        createPortal(
          <Dialog title="Update shared event" close={() => decide(false)}>
            <div className="stack">
              <strong>{item.title}</strong>
              <p>Guests are listed on {subject}. DayByDay does not email them about changes.</p>
              {review.complete && <p>Saving the last check will also mark {subject} done.</p>}
              {stale && (
                <p role="alert">This event changed. Cancel and review the latest version.</p>
              )}
              <div className="actions">
                <button type="button" data-focus onClick={() => decide(false)}>
                  Cancel
                </button>
                <button
                  type="button"
                  className="primary"
                  disabled={stale || fetching}
                  onClick={() => decide(true)}
                >
                  {review.complete ? "Save and mark done" : "Save description"}
                </button>
              </div>
            </div>
          </Dialog>,
          document.body,
        )}
    </>
  );
  return { busy: busy || saving || !!review, description };
}
