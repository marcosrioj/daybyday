import {
  Ban,
  Banknote,
  Bot,
  EyeOff,
  Inbox,
  KeyRound,
  RadioTower,
  Timer,
  type LucideIcon,
} from "lucide-react";
import { smsProvider } from "../../platform/providers";

// Exactly what comes here and who else can read it, beside the choices that cause it.
export function SmsPrivacy({ days }: { days: number }) {
  const facts: { title: string; detail: string; icon: LucideIcon }[] = [
    {
      title: "What reaches DayByDay",
      detail:
        "Every text to the service number, whoever sends it, and nothing else. DayByDay has no app on your phone, and cannot see your contacts, your calls or your other messages.",
      icon: Inbox,
    },
    {
      title: "Who can read a text",
      detail: `${smsProvider} and the carriers carry each message and can read it, and may check it for abuse. A text message is not encrypted on its way.`,
      icon: RadioTower,
    },
    {
      title: "What OpenAI reads",
      detail:
        "Only what you allow under Settings, Messages, AI. To understand replies or sort texts, OpenAI may receive the text, names, recent messages and the titles, times and places of relevant tasks and events. DayByDay adds no phone numbers and sends no STOP. Acting on replies and passing on your words are separate choices.",
      icon: Bot,
    },
    {
      title: "Texts with a code",
      detail:
        "Only you see them. Neither OpenAI nor your assistants get a text of somebody else with a code to sign in, and what you text yourself goes to OpenAI without the code. Never pass such a code on, whoever asks for it.",
      icon: EyeOff,
    },
    {
      title: "What it is not for",
      detail:
        "Never text a password, a payment card or a private health matter. DayByDay does not open pictures or files that arrive, and does not keep them.",
      icon: Ban,
    },
    {
      title: "How it is kept",
      detail:
        "Your messages, and the names and numbers in them, are encrypted with your key. An admin sees counts and costs, never a text.",
      icon: KeyRound,
    },
    {
      title: "How long",
      detail: `A conversation is deleted ${days} days after its last change. If it has no task or event, incoming texts are deleted after AI sorts them, in 7 days by default. You can change that in Message settings. A number leaves your list with its last conversation, unless that person agreed to your messages or you blocked them. The records of who agreed or refused, and of the responsibility that you took, stay while you have an account, because they show why a message was allowed.`,
      icon: Timer,
    },
    {
      title: "What it costs you",
      detail:
        "Your carrier may charge for each text that you send or receive, as for any other. So may the carriers of the people you text.",
      icon: Banknote,
    },
  ];
  return (
    <section className="panel stack" aria-label="Privacy and charges">
      <h2>Privacy and charges</h2>
      <ul className="capabilities">
        {facts.map(({ title, detail, icon: Icon }) => (
          <li key={title}>
            <Icon aria-hidden />
            <div>
              <h3>{title}</h3>
              <p>{detail}</p>
            </div>
          </li>
        ))}
      </ul>
      <p>
        Text STOP to the service number to end every message from it, or HELP to ask what it is. In
        French, ARRET and AIDE do the same.
      </p>
    </section>
  );
}
