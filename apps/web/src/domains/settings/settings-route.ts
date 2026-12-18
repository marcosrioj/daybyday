import { parseRoute } from "../../shared/lib/route";

// The browser can change the fragment before it dispatches hashchange. Never submit an old review.
export function stillReviewing(...expected: string[]) {
  const { page, path } = parseRoute(location.hash);
  return (
    page === "settings" &&
    path.length === expected.length &&
    expected.every((part, index) => part === path[index])
  );
}
