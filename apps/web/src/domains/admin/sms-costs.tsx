import { useState, type FormEvent } from "react";
import { Receipt, Wallet } from "lucide-react";
import { smsProviderName } from "../../platform/providers";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import type { SmsAdmin } from "../../shared/types/contracts";
import { ContextHint } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { SectionTitle } from "../../shared/ui/section-title";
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
    <details className="sms-invoice">
      <summary>Record an amount of an invoice</summary>
      <form className="stack field-form" onSubmit={save} autoComplete="off">
        <p>
          Enter the full monthly total for one category. It replaces the estimate for that category
          and counts against the budget.
        </p>
        <div className="grid">
          <Field label="Month" description="Enter the invoice month in YYYY-MM format.">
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
          <Field label="Category" description="Choose the matching line on the invoice.">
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
            description="Use the amount before tax in the configured currency."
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
  const { intl } = useLocale();
  const money = useMoney();
  const { spending, usage } = admin;
  const limit = Number(spending.limitMicros);
  const spent = Number(spending.spentMicros);
  const months = [...new Set(usage.map((row) => row.month))].map((month) => ({
    month,
    title:
      "Usage in " +
      intl.formatDate(month + "-01", { month: "long", year: "numeric", timeZone: "UTC" }),
  }));
  return (
    <section className="panel stack" id="sms-costs" tabIndex={-1} aria-label="Costs">
      <SectionTitle icon={Wallet} title="Costs" tone="green">
        {spending.exhausted && <span className="badge red">Budget used up</span>}
      </SectionTitle>
      <div className="sms-budget">
        <div className="between">
          <h4>Monthly budget</h4>
          <p>
            <strong>{money(spent, spending.currency)}</strong> of {money(limit, spending.currency)}{" "}
            used
          </p>
        </div>
        <progress
          className="day-progress"
          value={Math.min(spent, limit)}
          max={limit}
          aria-label="Budget used this month"
        />
      </div>
      {spending.exhausted && (
        <p role="alert">
          Raise ENV_SMS_BUDGET or wait until next month to send more messages. Opt-outs still work.
        </p>
      )}
      <ContextHint>
        Estimates use the prices in Settings before tax. Confirmed costs come from the provider or
        an invoice. Simulated messages count separately and cost nothing. Carrier charges for each
        person are separate.
      </ContextHint>
      {!months.length && <p>No usage to report in the last six months.</p>}
      {months.map(({ month, title }, index) => (
        <details key={month} className="sms-usage" open={index === 0} aria-label={title}>
          <summary>{title}</summary>
          <table aria-label={title}>
            <thead>
              <tr>
                <th scope="col">Category</th>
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
        </details>
      ))}
      <Invoice admin={admin} />
    </section>
  );
}
