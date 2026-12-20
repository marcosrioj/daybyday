import { useLayoutEffect, useRef, useState } from "react";
import { ApiFailure, type Api } from "../../platform/api";
import { useWrite } from "../../providers/session";
import { useRoute } from "./route";

// The write receipt confirms a save but carries no revision. Join the refresh
// that useWrite started before enabling undo or a second, conditional write.
export function useReadingWrite<T extends object>(refresh: () => Promise<T | undefined>) {
  const { api, write, error } = useWrite();
  const { hash } = useRoute();
  const [busy, setBusy] = useState(false);
  const pending = useRef(false);
  const active = useRef<symbol | undefined>(undefined);
  useLayoutEffect(() => {
    active.current = Symbol();
    return () => {
      active.current = undefined;
    };
  }, [hash]);

  async function save(
    expected: string | true,
    action: (api: Api) => Promise<string | boolean>,
  ): Promise<T | boolean> {
    // Back can hide a preserved view and restore it before a request settles.
    // Refresh the cache, but leave any further action to the visible page.
    const view = active.current;
    const current = () =>
      !!view && active.current === view && location.hash === hash && !api.disposed();
    if (pending.current || !current()) return false;
    pending.current = true;
    setBusy(true);
    try {
      let saved = false;
      await write(
        async () => {
          if ((await action(api)) !== expected) throw new ApiFailure(502);
        },
        () => {
          saved = true;
        },
        false,
      );
      if (!saved || !current()) return saved;
      const result = await refresh();
      return current() ? (result ?? true) : true;
    } finally {
      pending.current = false;
      setBusy(false);
    }
  }
  return { busy, error, save };
}
