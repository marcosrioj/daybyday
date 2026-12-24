import type { PropsWithChildren } from "react";
import { LockKeyhole, LockKeyholeOpen } from "lucide-react";
import { useRoute } from "../../shared/lib/route";
import { RouteLink } from "../../shared/ui/route-link";
import { useEncryption } from "./use-encryption";

export const unavailable =
  "Your questions and answers cannot be opened, because this installation runs with another key. Nothing is lost while whoever runs it can put the right key back.";

// Stands above every page while the key needs the user: an account from before encryption has none until they create it.
export function EncryptionAlert() {
  const { data } = useEncryption();
  const { page, path } = useRoute();
  if (!data || (page === "settings" && path[0] === "encryption")) return null;
  if (!data.available)
    return (
      <p role="alert" className="notice">
        {unavailable}
      </p>
    );
  if (data.encrypted) return null;
  return (
    <div role="alert" className="actions notice">
      <span>
        <LockKeyholeOpen aria-hidden />
        Your questions and answers are not encrypted yet.
      </span>
      <RouteLink page="settings" path={["encryption"]} className="record-link">
        Create your key in Settings
      </RouteLink>
    </div>
  );
}

// Says beside questions, answers and what quotes them how they are kept, and leads to the key. The children add what
// matters in that place once they are encrypted.
export function EncryptionNote({ children }: PropsWithChildren) {
  const { data } = useEncryption();
  if (!data) return null;
  const Icon = data.encrypted ? LockKeyhole : LockKeyholeOpen;
  return (
    <div className="actions hint">
      <RouteLink page="settings" path={["encryption"]} className="record-link">
        <Icon aria-hidden />
        {data.encrypted ? "Encrypted" : "Not encrypted yet"}
      </RouteLink>
      {data.encrypted && children}
    </div>
  );
}
