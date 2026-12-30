import type { SmsPreview } from "../../shared/types/contracts";
import { reasonText } from "../messages/message-text";
import { useMoney } from "./use-sms";

// A message exactly as it would go out, with where it goes and what it costs. The last digits of the phone are enough to
// recognize it.
export function SmsPreviewCard({ preview }: { preview: SmsPreview }) {
  const money = useMoney();
  const segments = Number(preview.segments);
  const plain = preview.encoding === "GSM-7";
  return (
    <figure className="message-preview" aria-label="Final message">
      <figcaption>To {preview.maskedRecipient || "your phone"}</figcaption>
      <blockquote>{preview.text}</blockquote>
      <p>
        <strong>
          {segments} {segments === 1 ? "segment" : "segments"} · about{" "}
          {money(preview.estimateMicros, preview.currency)}
        </strong>{" "}
        <small>
          {preview.characters} characters. The cost is an estimate with the highest carrier fee.
          {!plain &&
            " A letter outside the plain SMS alphabet, such as an emoji, makes each segment shorter."}
        </small>
      </p>
      {preview.problem && <p role="alert">{reasonText(preview.problem)}</p>}
    </figure>
  );
}
