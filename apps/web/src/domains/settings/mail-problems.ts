import { ApiFailure, message } from "../../platform/api";

// An action marked admin leads somewhere only an admin can go, so nobody else is offered it.
export type MailAction =
  | { label: string; tab: "integrations" }
  | { label: string; admin: "openai" }
  | { label: string; admin: true; href: string };

export type MailProblem = {
  title: string;
  detail: string;
  tone: "red" | "amber";
  action?: MailAction;
};

const openAiStatus: MailAction = { label: "Open OpenAI status", admin: "openai" };
const integrations: MailAction = { label: "Open Integrations", tab: "integrations" };
const noAnswer: MailProblem = {
  title: "OpenAI gave no usable answer",
  detail:
    "The message was not sorted. DayByDay does not retry it, because the request may already count against the credit of this installation.",
  tone: "red",
};
const slow: MailProblem = {
  title: "OpenAI took too long",
  detail:
    "The answer took longer than 45 seconds. A smaller model or a lower reasoning level is faster.",
  tone: "red",
  action: openAiStatus,
};
const notSetUp: MailProblem = {
  title: "OpenAI is not set up",
  detail:
    "The host has no OpenAI key. Whoever runs DayByDay sets it in its environment, and mail is sorted again after a restart.",
  tone: "red",
  action: openAiStatus,
};
const noModel: MailProblem = {
  title: "No OpenAI model is set",
  detail: "An admin chooses one under Admin, OpenAI. Later mail is sorted normally.",
  tone: "red",
  action: openAiStatus,
};
const unavailable: MailProblem = {
  title: "OpenAI was unavailable",
  detail: "OpenAI did not accept the request. Later mail is sorted normally.",
  tone: "red",
};
const mailUnavailable: MailProblem = {
  title: "Your mail account was unavailable",
  detail: "The provider did not respond. Later mail is sorted normally.",
  tone: "red",
};
const refused: MailProblem = {
  title: "OpenAI declined to answer",
  detail: "The message was not sorted. Review it in your mailbox.",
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
      action: {
        label: "Check OpenAI usage",
        admin: true,
        href: "https://platform.openai.com/usage",
      },
    },
  ],
  ["openai_timeout", slow],
  ["openai_key_required", notSetUp],
  ["openai_model_required", noModel],
  [
    "openai_key_invalid",
    {
      title: "The OpenAI key stopped working",
      detail:
        "OpenAI no longer accepts the host's key. Whoever runs DayByDay replaces it and restarts the host to resume sorting.",
      tone: "red",
      action: openAiStatus,
    },
  ],
  [
    "openai_key_denied",
    {
      title: "The OpenAI key lacks permission",
      detail:
        "Allow the key to write responses, and allow the chosen model in its project. Then restart the host.",
      tone: "red",
      action: openAiStatus,
    },
  ],
  [
    "openai_rejected",
    {
      title: "OpenAI rejected the request",
      detail:
        "The model may no longer be available, or does not accept the reasoning level. An admin chooses another.",
      tone: "red",
      action: openAiStatus,
    },
  ],
  ["openai_unavailable", unavailable],
  ["openai_outcome_unknown", noAnswer],
  ["openai_failed", noAnswer],
  ["openai_incomplete", noAnswer],
  ["openai_invalid_output", noAnswer],
  ["openai_refused", refused],
  [
    "mail_disconnected",
    {
      title: "No mailbox is connected",
      detail: "Connect an account and allow mail.",
      tone: "red",
      action: integrations,
    },
  ],
  [
    "provider_reconnect",
    {
      title: "Your mail account needs you to sign in again",
      detail: "Sign in again to resume sorting and creating records.",
      tone: "red",
      action: integrations,
    },
  ],
  ["provider_unavailable", mailUnavailable],
  ["mail_unavailable", mailUnavailable],
  [
    "history_expired",
    {
      title: "Some messages were skipped",
      detail:
        "The mailbox no longer had the earlier changes. Sorting resumed from the latest message.",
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
