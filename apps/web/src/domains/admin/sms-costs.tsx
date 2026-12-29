import { useState, type FormEvent } from "react";
import { Receipt } from "lucide-react";
import { smsProviderName } from "../../platform/providers";
import { useWrite } from "../../providers/session";
import type { SmsAdmin } from "../../shared/types/contracts";
import { ContextHint } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { useMoney } from "../sms/use-sms";

const categories = new Map([
  ["outbound", ["Messages sent", "segment"]],
  ["carrier", ["Carrier fees", "segment"]],
  ["inbound", ["Messages received", "segment"]],
  ["number", ["Service numbers", "number"]],
  ["verification", ["One-time codes", "code"]],
  ["registration", ["Registration", ""]],
]);
// The provider reports the price of a sent message by itself. The other amounts are on its invoice only.
const invoiced = ["carrier", "inbound", "number", "verification", "registration"];

function Invoice({ admin }: { admin: SmsAdmin }) {
  const { api, write, busy, error } = useWrite();
  const [month, setMonth] = useState("");
  const [category, setCategory] = useState(invoiced[0]);
  const [amount, setAmount] = useState("");
  const { currency } = admin.spending;
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy || !month || amount === "") return;
    void write(
      () =>
        api.recordSmsCharge({
          month,
          category,
          currency,
          amountMicros: Math.round(Number(amount) * 1_000_000),
        }),
      () => setAmount(""),
    );
  }
  return (
    <details>
      <summary>Record an amount of an invoice</summary>
      <form className="stack field-form" onSubmit={save} autoComplete="off">
        <p>
          The amount takes the place of the estimate of that month, and it counts against the
          budget. Write the whole amount of the month, not a part of it.
        </p>
        <div className="grid">
          <Field label="Month" description="The month of the invoice.">
            <input
              type="month"
              required
              placeholder="2026-12"
              pattern="\d{4}-\d{2}"
              value={month}
              disabled={busy}
              onChange={(event) => setMonth(event.target.value)}
            />
          </Field>
          <Field label="What for" description="The line of the invoice.">
            <select
              value={category}
              disabled={busy}
              onChange={(event) => setCategory(event.target.value)}
            >
              {invoiced.map((id) => (
                <option key={id} value={id}>
                  {categories.get(id)?.[0]}
                </option>
              ))}
            </select>
          </Field>
          <Field
            label={`Amount in ${currency}`}
            description="Before tax, in the currency of the settings below."
          >
            <input
              type="number"
              required
              min={0}
              step="0.0001"
              inputMode="decimal"
              value={amount}
              disabled={busy}
              onChange={(event) => setAmount(event.target.value)}
            />
          </Field>
        </div>
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button className="primary" type="submit" disabled={busy}>
            <Receipt aria-hidden />
            Save amount
          </button>
        </div>
      </form>
    </details>
  );
}

// What messages cost. Everything is an estimate from the settings until the provider or an invoice says the real amount.
export function SmsCosts({ admin }: { admin: SmsAdmin }) {
  const money = useMoney();
  const { spending, usage } = admin;
  const limit = Number(spending.limitMicros);
  const spent = Number(spending.spentMicros);
  const months = [...new Set(usage.map((row) => row.month))];
  return (
    <section className="panel stack" aria-label="Costs">
      <div className="between">
        <div>
          <h2>Costs</h2>
          <p>
            {money(spent, spending.currency)} of {money(limit, spending.currency)} is used this
            month.
          </p>
        </div>
        {spending.exhausted && <span className="badge red">Budget used up</span>}
      </div>
      <progress
        className="day-progress"
        value={Math.min(spent, limit)}
        max={limit}
        aria-label="Budget used this month"
      />
      {spending.exhausted && (
        <p role="alert">
          No message is sent until next month, or until you raise ENV_SMS_BUDGET. Someone who texts
          STOP is still heard.
        </p>
      )}
      {months.map((month) => (
        <div key={month} className="sms-usage" role="group" aria-label={"Usage in " + month}>
          <h3>{month}</h3>
          <table>
            <thead>
              <tr>
                <th scope="col">What</th>
                <th scope="col">Units</th>
                <th scope="col">Estimate</th>
                <th scope="col">Confirmed</th>
              </tr>
            </thead>
            <tbody>
              {usage
                .filter((row) => row.month === month)
                .map((row) => {
                  const [name, unit] = categories.get(row.category) ?? [row.category, ""];
                  const units = Number(row.units);
                  return (
                    <tr key={row.provider + row.category + row.currency}>
                      <th scope="row">
                        {name}
                        <small>{smsProviderName(row.provider)}</small>
                      </th>
                      <td data-label="Units">
                        {units} {unit && (units === 1 ? unit : unit + "s")}
                      </td>
                      <td data-label="Estimate">{money(row.estimatedMicros, row.currency)}</td>
                      <td data-label="Confirmed">{money(row.actualMicros, row.currency)}</td>
                    </tr>
                  );
                })}
            </tbody>
          </table>
        </div>
      ))}
      <Invoice admin={admin} />
      <ContextHint>
        The estimates use the prices under Settings below, before tax. Simulated messages cost
        nothing and are counted apart. The people pay their own carriers separately.
      </ContextHint>
    </section>
  );
}
