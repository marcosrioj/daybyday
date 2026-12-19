import { ApiFailure, message } from "../../platform/api";

export type MailAction =
  { label: string; tab: "chatgpt" | "google" } | { label: string; href: string };

export type MailProblem = {
  title: string;
  detail: string;
  tone: "red" | "amber";
  action?: MailAction;
};

const chatGptSettings: MailAction = { label: "Open ChatGPT settings", tab: "chatgpt" };
const googleSettings: MailAction = { label: "Open Google settings", tab: "google" };
const noAnswer: MailProblem = {
  title: "ChatGPT gave no usable answer",
  detail:
    "The message was not sorted. DayByDay does not retry it, because the request may have used plan allowance.",
  tone: "red",
};

// Stable server codes only. Provider text never reaches the page.
const problems = new Map<string, MailProblem>([
  [
    "chatgpt_quota",
    {
      title: "ChatGPT plan limit reached",
      detail:
        "Your plan's allowance for apps is used up. Mail that arrives before it resets is not sorted or retried.",
      tone: "red",
      action: { label: "Check ChatGPT usage", href: "https://chatgpt.com/#settings/Usage" },
    },
  ],
  [
    "chatgpt_timeout",
    {
      title: "ChatGPT took too long",
      detail:
        "The answer took longer than 45 seconds. A smaller model or a lower reasoning level is faster.",
      tone: "red",
      action: chatGptSettings,
    },
  ],
  [
    "chatgpt_model_required",
    {
      title: "No ChatGPT model chosen",
      detail: "Choose a model so that DayByDay can sort new mail.",
      tone: "red",
      action: chatGptSettings,
    },
  ],
  [
    "chatgpt_reconnect",
    {
      title: "ChatGPT is disconnected",
      detail: "Sign in with ChatGPT again to resume sorting.",
      tone: "red",
      action: chatGptSettings,
    },
  ],
  [
    "chatgpt_disconnected",
    {
      title: "ChatGPT is disconnected",
      detail: "Sign in with ChatGPT again to resume sorting.",
      tone: "red",
      action: chatGptSettings,
    },
  ],
  [
    "chatgpt_plan_disabled",
    {
      title: "ChatGPT plan access is off",
      detail:
        "This account does not allow apps to use the plan. Check the plan and workspace settings.",
      tone: "red",
      action: chatGptSettings,
    },
  ],
  [
    "chatgpt_unavailable",
    {
      title: "ChatGPT was unavailable",
      detail: "OpenAI did not accept the request. Later mail is sorted normally.",
      tone: "red",
    },
  ],
  ["chatgpt_outcome_unknown", noAnswer],
  ["chatgpt_failed", noAnswer],
  ["chatgpt_incomplete", noAnswer],
  ["chatgpt_invalid_output", noAnswer],
  [
    "chatgpt_refused",
    {
      title: "ChatGPT declined to answer",
      detail: "The message was not sorted. Review it in Gmail.",
      tone: "red",
    },
  ],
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
