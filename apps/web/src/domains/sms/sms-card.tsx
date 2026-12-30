import { ChevronRight } from "lucide-react";
import { RouteLink } from "../../shared/ui/route-link";
import { smsOn } from "../messages/use-messages";
import { smsSettingsPath, useSms } from "./use-sms";

// Stands among the other integrations and leads to the page with everything about text messages.
export function SmsCard() {
  const { data: status } = useSms();
  const on = smsOn(status);
  const phone = status?.phone;
  return (
    <section className="panel stack" aria-label="SMS">
      <div className="between">
        <div>
          <h2>SMS</h2>
          <p>
            {phone
              ? phone.maskedNumber
              : on
                ? "Get reminders on your own phone and answer them by text. You keep your number."
                : "Text messages are not set up on this host."}
          </p>
        </div>
        <span className={phone ? "badge green" : "badge"}>
          {phone ? "Connected" : on ? "Not connected" : "Not available"}
        </span>
      </div>
      <RouteLink page="settings" path={smsSettingsPath} className="record-link">
        {on ? "Open SMS settings" : "About text messages"}
        <ChevronRight aria-hidden />
      </RouteLink>
    </section>
  );
}
