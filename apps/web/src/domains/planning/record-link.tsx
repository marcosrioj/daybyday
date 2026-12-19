import type { ReactNode } from "react";
import { useRoute } from "../../shared/lib/route";
import { RouteLink } from "../../shared/ui/route-link";
import { recordDestination, type RecordRef } from "./record-route";

export function RecordLink({ item, children }: { item: RecordRef; children: ReactNode }) {
  const { page, path } = useRoute();
  return (
    <RouteLink
      {...recordDestination(page, path, item)}
      replace={path.at(-2) === "overlay"}
      className="title record-title"
    >
      {children}
    </RouteLink>
  );
}
