import { PrivacyStatement } from "./privacy";
import { TermsOfService } from "./terms";

// Pages with an address of their own. They open for anyone, signed in or not, and ask the server for nothing. The host
// serves the same addresses, see PublicPages.cs.
const pages = new Map([
  ["/privacy", PrivacyStatement],
  ["/terms", TermsOfService],
]);

export function publicPage(pathname: string) {
  const Content = pages.get(pathname);
  if (!Content) return null;
  return (
    <main className="entry">
      <Content />
      <p>
        <a href="/">Back to DayByDay</a>
      </p>
    </main>
  );
}
