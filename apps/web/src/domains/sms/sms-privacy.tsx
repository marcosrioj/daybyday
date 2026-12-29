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
import type { SmsStatus } from "../../shared/types/contracts";

// Exactly what comes here and who else can read it, beside the choices that cause it.
export function SmsPrivacy({ status }: { status: SmsStatus }) {
  const days = Number(status.keepDays);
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
        "Nothing, unless you allow it above. The first choice gives it the replies of you and of the people you text, to say what each one answers. The second gives it every text to the service number, to find tasks and events in it. The names, the last messages, and the titles, times and places of what a text can be about go along, and never a phone number or a STOP. It writes to nobody, deletes nothing, and changes nothing that you have without your yes.",
      icon: Bot,
    },
    {
      title: "Texts with a code",
      detail:
        "Only you see them. Neither OpenAI nor your assistants get a text of somebody else with a code to sign in. Never pass such a code on, whoever asks for it.",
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
      detail: `A conversation is deleted ${days} days after its last change. A number leaves your list with its last conversation, unless that person agreed to your messages or you blocked them. The records of who agreed or refused, and of the responsibility that you took, stay while you have an account, because they show why a message was allowed.`,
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
