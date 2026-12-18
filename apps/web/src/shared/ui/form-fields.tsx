import { cloneElement, useId, type PropsWithChildren, type ReactElement } from "react";
import { Circle, CircleCheck } from "lucide-react";
import { Hint } from "./controls";

export function FieldLabel({
  htmlFor,
  label,
  description,
}: {
  htmlFor: string;
  label: string;
  description: string;
}) {
  return (
    <div className="field-label">
      <label htmlFor={htmlFor}>{label}</label>
      <Hint label={label}>{description}</Hint>
      <span className="sr-only" id={htmlFor + "-help"}>
        {description}
      </span>
    </div>
  );
}

export function Field({
  label,
  description,
  children,
}: {
  label: string;
  description: string;
  children: ReactElement<{ id?: string; "aria-describedby"?: string }>;
}) {
  const generated = useId();
  const id = children.props.id ?? generated;
  return (
    <div className="form-field">
      <FieldLabel htmlFor={id} label={label} description={description} />
      {cloneElement(children, {
        id,
        "aria-describedby": [id + "-help", children.props["aria-describedby"]]
          .filter(Boolean)
          .join(" "),
      })}
    </div>
  );
}

export function FormSection({
  title,
  description,
  children,
}: PropsWithChildren<{ title: string; description?: string }>) {
  const heading = useId();
  return (
    <section className="form-section" aria-labelledby={heading}>
      <div className="section-heading">
        <h3 id={heading}>{title}</h3>
        {description && <Hint label={title}>{description}</Hint>}
      </div>
      {children}
    </section>
  );
}

export function SetupProgress({ steps }: { steps: Record<string, boolean> }) {
  const entries = Object.entries(steps);
  const done = entries.filter(([, ready]) => ready).length;
  if (done === entries.length) return null;
  return (
    <div className="setup-progress" role="status">
      <div>
        <strong>Required fields</strong>
        <progress value={done} max={entries.length} aria-label="Required fields" />
        <span>
          {done} of {entries.length}
        </span>
      </div>
      <div>
        {entries.map(([label, ready]) => {
          const Icon = ready ? CircleCheck : Circle;
          return (
            <span key={label} data-ready={ready}>
              <Icon aria-hidden />
              {label}
              <span className="sr-only">{ready ? " entered" : " needs attention"}</span>
            </span>
          );
        })}
      </div>
    </div>
  );
}

export function ActionBar({ children }: PropsWithChildren) {
  return (
    <div className="form-actions actions" role="group" aria-label="Actions">
      <span aria-hidden>Actions</span>
      {children}
    </div>
  );
}
