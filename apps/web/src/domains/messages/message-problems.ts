import { codeText } from "../../platform/api";

// An action marked admin leads somewhere only an admin can go, so nobody else is offered it.
export type ProblemAction =
  | { label: string; settings: string[] }
  | { label: string; admin: "openai" }
  | { label: string; admin: true; href: string };

export type MessageProblem = {
  title: string;
  detail: string;
  tone: "red" | "amber";
  action?: ProblemAction;
};

const openAiStatus: ProblemAction = { label: "Open OpenAI status", admin: "openai" };
const integrations: ProblemAction = { label: "Open Integrations", settings: ["integrations"] };
const noAnswer: MessageProblem = {
  title: "OpenAI gave no usable answer",
  detail:
    "The message changed nothing. DayByDay does not ask again, because the request may already count against the credit of this installation.",
  tone: "red",
};
const slow: MessageProblem = {
  title: "OpenAI took too long",
  detail:
    "The answer took longer than 45 seconds. A smaller model or a lower reasoning level is faster.",
  tone: "red",
  action: openAiStatus,
};
const notSetUp: MessageProblem = {
  title: "OpenAI is not set up",
  detail:
    "The host has no OpenAI key. Whoever runs DayByDay sets it in its environment, and new messages are read after a restart.",
  tone: "red",
  action: openAiStatus,
};
const noModel: MessageProblem = {
  title: "No OpenAI model is set",
  detail: "An admin chooses one under Admin, OpenAI. Later messages are read normally.",
  tone: "red",
  action: openAiStatus,
};
const unavailable: MessageProblem = {
  title: "OpenAI was unavailable",
  detail: "OpenAI did not accept the request. Later messages are read normally.",
  tone: "red",
};
const mailUnavailable: MessageProblem = {
  title: "Your mail account was unavailable",
  detail: "The mail service did not respond. DayByDay looks again by itself, and nothing is lost.",
  tone: "amber",
};
const refused: MessageProblem = {
  title: "OpenAI declined to answer",
  detail: "The message changed nothing. Read it and decide yourself.",
  tone: "red",
};
const signIn: MessageProblem = {
  title: "Your mail account needs you to sign in again",
  detail: "The mail service no longer accepts the saved access. Sign in again to go on.",
  tone: "red",
  action: integrations,
};

// Stable server codes only. Provider text never reaches the page.
const problems = new Map<string, MessageProblem>([
  [
    "openai_quota",
    {
      title: "OpenAI credit or limit reached",
      detail:
        "The OpenAI account has no credit left, reached its budget or hit a rate limit. What arrives meanwhile is saved, and OpenAI does not read it later.",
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
        "OpenAI no longer accepts the host's key. Whoever runs DayByDay replaces it and restarts the host.",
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
    "interrupted",
    {
      title: "DayByDay stopped while it waited for OpenAI",
      detail:
        "Nobody knows what OpenAI answered, and DayByDay does not ask twice. Read the message and decide yourself.",
      tone: "red",
    },
  ],
  [
    "email_disconnected",
    {
      title: "This mailbox is not connected",
      detail: "Connect the same account again and allow mail. Then DayByDay goes on by itself.",
      tone: "red",
      action: integrations,
    },
  ],
  ["provider_reconnect", signIn],
  [
    "email_denied",
    {
      title: "Your mail account does not allow this",
      detail: "Connect the account again and allow mail.",
      tone: "red",
      action: integrations,
    },
  ],
  ["provider_unavailable", mailUnavailable],
  ["email_unavailable", mailUnavailable],
  [
    "email_busy",
    {
      title: "Your mail service asked to wait",
      detail: "It allows only so many requests at a time. DayByDay goes on by itself.",
      tone: "amber",
    },
  ],
  [
    "history_expired",
    {
      title: "Some changes were skipped",
      detail:
        "The mail service no longer had the changes since the last look. If new email is saved here, DayByDay copies what is missing. OpenAI does not read it.",
      tone: "amber",
    },
  ],
  [
    "messages_key_required",
    {
      title: "You have no encryption key yet",
      detail:
        "Messages are saved with your own key. Nothing is lost meanwhile, because the mail stays in your mailbox.",
      tone: "amber",
      action: { label: "Create your key", settings: ["encryption"] },
    },
  ],
  [
    "message_list_missing",
    {
      title: "The task list for new tasks is gone",
      detail: "Choose another one, so that new tasks have a place.",
      tone: "red",
      action: { label: "Open AI settings", settings: ["messages", "ai"] },
    },
  ],
]);

export const messageProblem = (code: string): MessageProblem =>
  problems.get(code) ?? {
    title: "Something went wrong with a message",
    detail:
      codeText(code) ?? "DayByDay does not try it again. Read the message and decide yourself.",
    tone: "red",
  };
