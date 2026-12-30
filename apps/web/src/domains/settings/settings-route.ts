import { parseRoute } from "../../shared/lib/route";

// The pages under Messages. Anything else after it, such as a dialog, belongs to the page of the accounts.
export const messageSections = ["sms", "ai", "activity"];

// The browser can change the fragment before it dispatches hashchange. Never submit an old review.
export function stillReviewing(...expected: string[]) {
  const { page, path } = parseRoute(location.hash);
  return (
    page === "settings" &&
    path.length === expected.length &&
    expected.every((part, index) => part === path[index])
  );
}
