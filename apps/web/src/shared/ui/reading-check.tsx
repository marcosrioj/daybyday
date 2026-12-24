import { createContext, useContext, type AriaAttributes } from "react";
import type { Token } from "marked";

type Checks = {
  /** The number of the first check that a token shows. */
  first: Map<Token, number>;
  /** Missing on a read-only text. */
  set?: (checks: number[], on: boolean) => void;
  busy: boolean;
};

export const ReadingChecks = createContext<Checks>({ first: new Map(), busy: false });

type Props = Pick<AriaAttributes, "aria-label" | "aria-labelledby"> & {
  /** The numbers of the checks to change. */
  checks: number[];
  checked: boolean;
  mixed?: boolean;
  disabled?: boolean;
  className: string;
};

// The label is a target that a finger can hit. Checks stay available while another one is saved. When one has to wait,
// it keeps the focus instead of being disabled.
export function ReadingCheck({
  checks,
  checked,
  mixed = false,
  disabled = false,
  className,
  ...name
}: Props) {
  const { set, busy } = useContext(ReadingChecks);
  return (
    <label className={className}>
      <input
        type="checkbox"
        ref={(input) => {
          if (input) input.indeterminate = mixed;
        }}
        checked={checked}
        disabled={!set || disabled}
        aria-disabled={busy || undefined}
        onChange={({ target }) => {
          // The browser clears a mixed state, also when the change is refused.
          target.indeterminate = mixed;
          set?.(checks, target.checked);
        }}
        {...name}
      />
    </label>
  );
}
