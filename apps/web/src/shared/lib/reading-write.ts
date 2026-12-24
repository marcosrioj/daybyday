import { useLayoutEffect, useRef, useState } from "react";
import { ApiFailure, type Api } from "../../platform/api";
import { useWrite } from "../../providers/session";
import { useRoute } from "./route";

type Revision = string | number;
type Result = Revision | boolean;
type Options<T> = {
  record: T;
  read: (record: T) => { text?: string | null; revision?: Revision | null };
  /** Joins a read of the record that has already started, unless `again` asks for a new one. */
  refresh: (again?: boolean) => Promise<T | undefined>;
};
type Change<T> = {
  text: string;
  /** Follows the last change of a run. It gets true when the saved record could not be read. */
  done: (saved: T | true) => Result | Promise<Result>;
  visible: () => boolean;
};
type Run<T> = Change<T> & { result?: Promise<Result> };

// The write receipt confirms a save but carries no revision. Join the refresh
// that useWrite started before enabling undo or a second, conditional write.
export function useReadingWrite<T extends object>({ record, read, refresh }: Options<T>) {
  const { api, write, error } = useWrite();
  const { hash } = useRoute();
  const [busy, setBusy] = useState(false);
  const [saving, setSaving] = useState(false);
  const [draft, setDraft] = useState<{ text: string; replaced?: Revision | null }>();
  const pending = useRef(false);
  const run = useRef<Run<T>>(undefined);
  const latest = useRef(record);
  const active = useRef<symbol | undefined>(undefined);
  useLayoutEffect(() => {
    latest.current = record;
  }, [record]);
  useLayoutEffect(() => {
    active.current = Symbol();
    return () => {
      active.current = undefined;
    };
  }, [hash]);

  // Show a new text at once, and until the page has read the revision after the one that it replaced.
  const saved = read(record);
  const settled = draft?.replaced !== undefined && draft.replaced !== saved.revision;
  const text = draft && !settled ? draft.text : (saved.text ?? "");

  // Back can hide a preserved view and restore it before a request settles.
  // Refresh the cache, but leave any further action to the visible page.
  function watch() {
    const view = active.current;
    return () => !!view && active.current === view && location.hash === hash && !api.disposed();
  }

  async function save(
    expected: string | true,
    action: (api: Api) => Promise<string | boolean>,
  ): Promise<T | boolean> {
    const visible = watch();
    if (pending.current || run.current || !visible()) return false;
    pending.current = true;
    setBusy(true);
    try {
      let sent = false;
      await write(
        async () => {
          if ((await action(api)) !== expected) throw new ApiFailure(502);
        },
        () => {
          sent = true;
        },
        false,
      );
      if (!sent || !visible()) return sent;
      const result = await refresh();
      if (result) latest.current = result;
      return visible() ? (result ?? true) : true;
    } finally {
      pending.current = false;
      setBusy(false);
    }
  }

  /** Saves a text. A change made meanwhile shows at once and is sent next, with the revision that this one gets. */
  function saveText(
    next: string,
    put: (api: Api, record: T, text: string) => Promise<boolean>,
    done: Change<T>["done"],
  ): Promise<Result> {
    const change = { text: next, done, visible: watch() };
    if (pending.current || !change.visible()) return Promise.resolve(false);
    setDraft({ text: next });
    if (run.current) {
      Object.assign(run.current, change);
      return run.current.result!;
    }
    const started: Run<T> = change;
    run.current = started;
    setSaving(true);
    started.result = send(started, put, text);
    return started.result;
  }

  async function send(
    current: Run<T>,
    put: (api: Api, record: T, text: string) => Promise<boolean>,
    before: string,
  ): Promise<Result> {
    let base = latest.current;
    function finish(left?: { text: string; replaced?: Revision | null }) {
      run.current = undefined;
      setDraft(left);
      setSaving(false);
    }
    for (;;) {
      const next = current.text;
      let sent = false;
      await write(
        async () => {
          for (let again = false; ; again = true) {
            try {
              // The revision also changes with another field. Only another text is a conflict.
              if ((read(base).text ?? "").trim() !== before.trim())
                throw new ApiFailure(409, "revision_conflict");
              if (!(await put(api, base, next))) throw new ApiFailure(502);
              return;
            } catch (failure) {
              if (again || !(failure instanceof ApiFailure) || failure.status !== 409)
                throw failure;
              base = (await refresh(true)) ?? base;
            }
          }
        },
        () => {
          sent = true;
        },
        false,
      );
      if (!sent) {
        finish();
        return false;
      }
      const { revision } = read(base);
      const more = () => current.text !== next;
      if (!more() && !current.visible()) {
        finish({ text: next, replaced: revision });
        return true;
      }
      // Leaving the page cancels its read, which then gives the record as it was.
      let result = await refresh();
      if (result && read(result).revision === revision) result = await refresh(true);
      if (result) latest.current = result;
      if (!more()) {
        finish({ text: next, replaced: revision });
        return current.visible() ? current.done(result ?? true) : true;
      }
      before = next;
      base = result ?? base;
    }
  }
  return { busy, saving, error, text, save, saveText };
}
