import { useEffect, useState } from "react";
import { Check, Copy } from "lucide-react";

type CopyRowProps = {
  label: string;
  value: string;
};

export function CopyRow({ label, value }: CopyRowProps) {
  return (
    <div className="copy-row">
      <code>{value}</code>
      <CopyButton label={label} value={value} />
    </div>
  );
}

type CopyButtonProps = CopyRowProps & { showLabel?: boolean; onBlocked?: () => void };

export function CopyButton({ label, value, showLabel, onBlocked }: CopyButtonProps) {
  const [feedback, setFeedback] = useState<"copied" | "blocked" | null>(null);

  useEffect(() => {
    if (!feedback) return;
    const timer = window.setTimeout(() => setFeedback(null), feedback === "copied" ? 1800 : 6000);
    return () => window.clearTimeout(timer);
  }, [feedback]);

  async function copy() {
    try {
      await navigator.clipboard.writeText(value);
      setFeedback("copied");
    } catch {
      setFeedback("blocked");
      onBlocked?.();
    }
  }

  return (
    <>
      <button type="button" aria-label={`Copy ${label}`} onClick={copy}>
        {feedback === "copied" ? <Check aria-hidden="true" /> : <Copy aria-hidden="true" />}
        <span aria-live="polite">
          {feedback === "copied" ? "Copied" : showLabel ? `Copy ${label}` : "Copy"}
        </span>
      </button>
      {feedback === "blocked" && (
        <p role="alert">Clipboard unavailable. Select and copy the text manually.</p>
      )}
    </>
  );
}
