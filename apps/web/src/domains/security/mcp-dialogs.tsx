import { useEffect, useState, type PropsWithChildren } from "react";
import { Copy } from "lucide-react";
import { Dialog } from "../../shared/ui/controls";

export function McpDialog({
  title,
  close,
  children,
}: PropsWithChildren<{ title: string; close: () => void }>) {
  // A restored page must not reopen a passphrase or one-time key.
  useEffect(() => {
    window.addEventListener("pagehide", close);
    return () => window.removeEventListener("pagehide", close);
  }, [close]);
  return (
    <Dialog title={title} close={close}>
      {children}
    </Dialog>
  );
}

export function NewMcpKey({
  secret,
  close,
  initial = false,
}: {
  secret: string;
  close: () => void;
  initial?: boolean;
}) {
  const [visible, setVisible] = useState(false);
  const [feedback, setFeedback] = useState("");
  async function copy() {
    try {
      await navigator.clipboard.writeText(secret);
      setFeedback("Key copied.");
    } catch {
      setVisible(true);
      setFeedback("Clipboard unavailable. Select and copy the key manually.");
    }
  }
  return (
    <McpDialog title="Save your MCP key" close={close}>
      <div className="stack">
        <p>
          This key appears only once. Save it in your client’s secure credential
          store before closing this window.
        </p>
        {initial && (
          <p>
            This read-only key shows today’s counts while your vault is
            unlocked. It has no automatic expiry. Replace or revoke it in{" "}
            <strong>Settings → MCP access</strong>.
          </p>
        )}
        <label>
          New MCP key
          <input
            type={visible ? "text" : "password"}
            readOnly
            autoComplete="off"
            spellCheck={false}
            value={secret}
            onFocus={(e) => e.currentTarget.select()}
          />
        </label>
        <div className="actions flex-wrap">
          <button data-focus className="primary" onClick={copy}>
            <Copy />
            Copy key
          </button>
          <button aria-pressed={visible} onClick={() => setVisible(!visible)}>
            {visible ? "Hide key" : "Show key"}
          </button>
          <button onClick={close}>Dismiss</button>
        </div>
        <p role="status">{feedback}</p>
      </div>
    </McpDialog>
  );
}
