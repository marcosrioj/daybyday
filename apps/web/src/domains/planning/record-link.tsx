import { ChevronRight } from "lucide-react";
import { useRoute } from "../../shared/lib/route";
import { RouteLink } from "../../shared/ui/route-link";
import { recordDestination, recordRoute, type RecordRef } from "./record-route";

export function RecordLink({
  item,
  editor = false,
}: {
  item: RecordRef & { title: string };
  editor?: boolean;
}) {
  const { page, path } = useRoute();
  if (editor && recordRoute(page, path)) return null;
  const destination = recordDestination(page, path, item);
  const label = editor ? "Details and activity" : "Details";
  return (
    <RouteLink
      {...destination}
      className="record-link"
      replace={editor || path.at(-1) === "search"}
      aria-label={editor ? label : "View details · " + (item.title || "Untitled " + item.kind)}
    >
      <span>{label}</span>
      <ChevronRight aria-hidden />
    </RouteLink>
  );
}
