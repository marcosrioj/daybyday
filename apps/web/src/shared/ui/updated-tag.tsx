import { PencilLine } from "lucide-react";

// A short mark for a record changed in the last 2 hours. New records never carry it.
export function UpdatedTag() {
  return (
    <span className="kind-tag" data-kind="updated" title="Updated in the last 2 hours">
      <PencilLine aria-hidden />
      Updated
    </span>
  );
}
