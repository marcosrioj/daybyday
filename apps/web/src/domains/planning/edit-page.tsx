import type { PropsWithChildren } from "react";
import { EditPage } from "../../shared/layout/edit-page";
import { CalendarDays, ListChecks } from "lucide-react";
import type { Entry } from "../../shared/types/contracts";
import { Dialog } from "../../shared/ui/controls";

type Props = PropsWithChildren<{ item: Entry; close: () => void; busy: boolean; dirty?: boolean }>;

// Creation is a quick capture. Existing records have an addressable workspace page.
export function EditorFrame({ item, close, busy, dirty, children }: Props) {
  if (!item.etag) {
    return (
      <Dialog title={item.kind === "task" ? "Google task" : "Google Calendar event"} close={close}>
        {children}
      </Dialog>
    );
  }
  return (
    <EditPage
      title={item.title || "Untitled " + item.kind}
      icon={item.kind === "task" ? ListChecks : CalendarDays}
      close={close}
      busy={busy}
      dirty={dirty}
    >
      {children}
    </EditPage>
  );
}
