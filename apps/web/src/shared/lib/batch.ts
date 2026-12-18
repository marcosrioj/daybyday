import { ApiFailure } from "../../platform/api";

export type BatchResult<T> = { saved: number; failed: T[]; interrupted: boolean };

// Callers supply only the visible, reviewed records. Never replay a write automatically.
export async function runBatch<T>(
  rows: T[],
  apply: (row: T) => Promise<unknown>,
): Promise<BatchResult<T>> {
  const failed: T[] = [];
  for (const [index, row] of rows.entries()) {
    try {
      await apply(row);
    } catch (error) {
      if (error instanceof ApiFailure && [400, 404, 409, 412, 422].includes(error.status)) {
        failed.push(row);
        continue;
      }
      // Network, authorization, rate limit and service failures affect the remaining writes.
      failed.push(...rows.slice(index));
      return { saved: rows.length - failed.length, failed, interrupted: true };
    }
  }
  return { saved: rows.length - failed.length, failed, interrupted: false };
}
