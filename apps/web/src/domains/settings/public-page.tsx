import { PrivacyStatement } from "./privacy";
import { TermsOfService } from "./terms";

// Pages with an address of their own. They open for anyone, signed in or not, and ask the server for nothing. The build
// writes each one as an HTML file (vite.config.ts) and the host serves it at the same address (PublicPages.cs).
export const publicPages = new Map([
  ["/privacy", { title: "Privacy policy", Content: PrivacyStatement }],
  ["/terms", { title: "Terms of service", Content: TermsOfService }],
]);

export function publicPage(pathname: string) {
  const page = publicPages.get(pathname);
  if (!page) return null;
  const { Content } = page;
  return (
    <main className="entry">
      <Content />
      <p>
        <a href="/">Back to DayByDay</a>
      </p>
    </main>
  );
}
