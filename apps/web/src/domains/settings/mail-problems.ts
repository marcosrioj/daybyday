import { ApiFailure, message } from "../../platform/api";

export type MailAction =
  { label: string; tab: "openai" | "google" } | { label: string; href: string };

export type MailProblem = {
  title: string;
  detail: string;
  tone: "red" | "amber";
  action?: MailAction;
};

const openAiSettings: MailAction = { label: "Open OpenAI settings", tab: "openai" };
const googleSettings: MailAction = { label: "Open Google settings", tab: "google" };
const noAnswer: MailProblem = {
  title: "OpenAI gave no usable answer",
  detail:
    "The message was not sorted. DayByDay does not retry it, because the request may already count against your plan or credit.",
  tone: "red",
};
const slow: MailProblem = {
  title: "OpenAI took too long",
  detail:
    "The answer took longer than 45 seconds. A smaller model or a lower reasoning level is faster.",
  tone: "red",
  action: openAiSettings,
};
const notSetUp: MailProblem = {
  title: "OpenAI is not set up",
  detail:
    "The host has no OpenAI key, model or reasoning level that works. Whoever runs DayByDay sets them in its environment, and mail is sorted again after a restart.",
  tone: "red",
  action: openAiSettings,
};
const unavailable: MailProblem = {
  title: "OpenAI was unavailable",
  detail: "OpenAI did not accept the request. Later mail is sorted normally.",
  tone: "red",
};
const refused: MailProblem = {
  title: "OpenAI declined to answer",
  detail: "The message was not sorted. Review it in Gmail.",
  tone: "red",
};

// Stable server codes only. Provider text never reaches the page.
const problems = new Map<string, MailProblem>([
  [
    "openai_quota",
    {
      title: "OpenAI credit or limit reached",
      detail:
        "The OpenAI account has no credit left, reached its budget or hit a rate limit. Mail that arrives meanwhile is not sorted or retried.",
      tone: "red",
      action: { label: "Check OpenAI usage", href: "https://platform.openai.com/usage" },
    },
  ],
  ["openai_timeout", slow],
  ["openai_key_required", notSetUp],
  ["openai_model_required", notSetUp],
  ["openai_reasoning_invalid", notSetUp],
  [
    "openai_key_invalid",
    {
      title: "The OpenAI key stopped working",
      detail:
        "OpenAI no longer accepts the host's key. Whoever runs DayByDay replaces it and restarts the host to resume sorting.",
      tone: "red",
      action: openAiSettings,
    },
  ],
  [
    "openai_key_denied",
    {
      title: "The OpenAI key lacks permission",
      detail:
        "Allow the key to write responses, and allow the chosen model in its project. Then restart the host.",
      tone: "red",
      action: openAiSettings,
    },
  ],
  [
    "openai_rejected",
    {
      title: "OpenAI rejected the request",
      detail: "The host's model may no longer be available. Whoever runs DayByDay chooses another.",
      tone: "red",
      action: openAiSettings,
    },
  ],
  ["openai_unavailable", unavailable],
  ["openai_outcome_unknown", noAnswer],
  ["openai_failed", noAnswer],
  ["openai_incomplete", noAnswer],
  ["openai_invalid_output", noAnswer],
  ["openai_refused", refused],
  [
    "gmail_disconnected",
    {
      title: "Gmail is disconnected",
      detail: "Sign in with Google again and allow Gmail.",
      tone: "red",
      action: googleSettings,
    },
  ],
  [
    "google_reconnect",
    {
      title: "Google needs you to sign in again",
      detail: "Sign in with Google again to resume sorting and creating records.",
      tone: "red",
      action: googleSettings,
    },
  ],
  [
    "google_unavailable",
    {
      title: "Google was unavailable",
      detail: "Gmail or Google Tasks did not respond. Later mail is sorted normally.",
      tone: "red",
    },
  ],
  [
    "history_expired",
    {
      title: "Some messages were skipped",
      detail: "Gmail no longer had the earlier changes. Sorting resumed from the latest message.",
      tone: "amber",
    },
  ],
  [
    "mail_triage_failed",
    {
      title: "A message could not be sorted",
      detail:
        "An unexpected error stopped the review of this message. It is not retried automatically.",
      tone: "red",
    },
  ],
]);

export function mailProblem(code: string): MailProblem {
  return (
    problems.get(code) ?? {
      title: "A message could not be sorted",
      detail: message(new ApiFailure(0, code)),
      tone: "red",
    }
  );
}

// Gmail accepts the API message ID in its web address. The account selects the right session.
export function gmailLink(account: string | null, messageId: string) {
  const user = account ? "?authuser=" + encodeURIComponent(account) : "";
  return `https://mail.google.com/mail/${user}#all/${encodeURIComponent(messageId)}`;
}
