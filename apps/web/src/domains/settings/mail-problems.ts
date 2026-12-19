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
const noModel: MailProblem = {
  title: "No OpenAI model chosen",
  detail: "Choose a model for the selected connection so that DayByDay can sort new mail.",
  tone: "red",
  action: openAiSettings,
};
const signedOut: MailProblem = {
  title: "ChatGPT is disconnected",
  detail: "Sign in with ChatGPT again, or switch to the OpenAI Platform, to resume sorting.",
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

// Stable server codes only. Provider text never reaches the page. Older chatgpt_ codes stay readable
// because earlier failures keep the code they were saved with.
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
    "openai_quota",
    {
      title: "OpenAI Platform credit or limit reached",
      detail:
        "The Platform account has no credit left, reached its budget or hit a rate limit. Mail that arrives meanwhile is not sorted or retried.",
      tone: "red",
      action: { label: "Check Platform usage", href: "https://platform.openai.com/usage" },
    },
  ],
  ["openai_timeout", slow],
  ["chatgpt_timeout", slow],
  ["openai_model_required", noModel],
  ["chatgpt_model_required", noModel],
  ["chatgpt_reconnect", signedOut],
  ["chatgpt_disconnected", signedOut],
  [
    "chatgpt_plan_disabled",
    {
      title: "ChatGPT plan access is off",
      detail:
        "This account does not allow apps to use the plan. Check the plan and workspace settings.",
      tone: "red",
      action: openAiSettings,
    },
  ],
  [
    "openai_key_required",
    {
      title: "No OpenAI Platform key",
      detail:
        "The OpenAI Platform is selected but has no API key. Add one or use the ChatGPT plan.",
      tone: "red",
      action: openAiSettings,
    },
  ],
  [
    "openai_key_invalid",
    {
      title: "The OpenAI Platform key stopped working",
      detail: "OpenAI no longer accepts the saved key. Add a new key to resume sorting.",
      tone: "red",
      action: openAiSettings,
    },
  ],
  [
    "openai_key_denied",
    {
      title: "The OpenAI Platform key lacks permission",
      detail:
        "Allow the key to read models and write responses, and allow the chosen model in its project.",
      tone: "red",
      action: openAiSettings,
    },
  ],
  [
    "openai_rejected",
    {
      title: "OpenAI rejected the request",
      detail: "The selected model may no longer be available. Choose a model again.",
      tone: "red",
      action: openAiSettings,
    },
  ],
  [
    "openai_storage_unavailable",
    {
      title: "OpenAI settings are unavailable",
      detail: "DayByDay could not read its OpenAI folder on the host computer.",
      tone: "red",
    },
  ],
  ["openai_unavailable", unavailable],
  ["chatgpt_unavailable", unavailable],
  ["openai_outcome_unknown", noAnswer],
  ["openai_failed", noAnswer],
  ["openai_incomplete", noAnswer],
  ["openai_invalid_output", noAnswer],
  ["chatgpt_outcome_unknown", noAnswer],
  ["chatgpt_failed", noAnswer],
  ["chatgpt_incomplete", noAnswer],
  ["chatgpt_invalid_output", noAnswer],
  ["openai_refused", refused],
  ["chatgpt_refused", refused],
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
