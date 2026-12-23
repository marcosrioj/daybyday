const codes: Record<number, string> = {
  403: "FORBIDDEN",
  404: "NOT_FOUND",
  409: "ETAG_CONFLICT",
  422: "VALIDATION_ERROR",
};

// Several records in one request, as the server answers it: each is saved or refused alone.
export async function demoBatch<I extends { id: string }>(
  items: I[],
  one: (item: I) => Promise<Response>,
) {
  const results = [];
  for (const [index, item] of items.entries()) {
    const { ok, status } = await one(item);
    const error = { code: codes[status] ?? "INTERNAL_ERROR", message: "" };
    results.push({ index, id: item.id, ok, ...(!ok && { error }) });
  }
  return Response.json(results);
}

// A write names its operation, as on the server. The undo takes back everything that the write changed, or nothing when
// one of these records changed afterwards.
export function demoOperations<T>(
  snapshot: () => Map<string, T>,
  restore: (id: string, before: T | undefined) => void,
) {
  const operations = new Map<string, { before: Map<string, T>; after: Map<string, T> }>();
  return {
    async change(write: () => Promise<Response>) {
      const before = snapshot();
      const response = await write();
      if (!response.ok) return response;
      const operation = crypto.randomUUID();
      operations.set(operation, { before, after: snapshot() });
      response.headers.set("DayByDay-Operation", operation);
      return response;
    },
    undo(operation: string | null) {
      const change = operations.get(operation ?? "");
      if (!change) return Response.json({ errorCode: "nothing_to_undo" }, { status: 404 });
      const { before, after } = change;
      const changed = [...new Set([...before.keys(), ...after.keys()])].filter(
        (id) => before.get(id) !== after.get(id),
      );
      const now = snapshot();
      if (changed.some((id) => now.get(id) !== after.get(id)))
        return Response.json({ errorCode: "revision_conflict" }, { status: 409 });
      for (const id of changed) restore(id, before.get(id));
      operations.delete(operation!);
      return Response.json({ operation: crypto.randomUUID(), restored: changed });
    },
  };
}
