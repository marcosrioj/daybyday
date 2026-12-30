import { fileSize } from "../../shared/lib/files";
import type { Schema } from "../../shared/types/contracts";
import { useAccountName } from "./accounts";
import { EmailHeaders } from "./email-message";
import { reasonText } from "./message-text";

// An email exactly as it would go out: from which mailbox, to whom, with which files.
export function EmailPreviewCard({ email }: { email: Schema["EmailPreviewDto"] }) {
  const nameOf = useAccountName();
  return (
    <figure className="message-preview" aria-label="Final email">
      <figcaption>{nameOf(email.account)}</figcaption>
      <EmailHeaders
        headers={{
          From: email.from,
          To: email.to,
          Cc: email.cc,
          Bcc: email.bcc,
          Subject: email.subject,
        }}
      />
      <blockquote>{email.text || "No words of your own"}</blockquote>
      {email.quotes && <small>The original message follows your words.</small>}
      {email.files.length > 0 && (
        <ul className="message-files" aria-label="Files">
          {email.files.map((file, index) => (
            <li key={index}>
              <span>
                {file.fileName} <small>{fileSize(Number(file.size))}</small>
              </span>
            </li>
          ))}
        </ul>
      )}
      {email.problem && <p role="alert">{reasonText(email.problem, "email")}</p>}
    </figure>
  );
}
