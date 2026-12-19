import {
  useCallback,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type ComponentPropsWithoutRef,
  type HTMLAttributes,
} from "react";
import { createPortal } from "react-dom";
import { RouteLink } from "./route-link";

type Props = {
  label: string;
  hint?: string;
  tone?: "default" | "danger" | "primary" | "success";
} & (
  | ComponentPropsWithoutRef<typeof RouteLink>
  | (ComponentPropsWithoutRef<"button"> & { page?: never })
);

// Keep the tip in the active dialog's top layer and outside clipped list rows.
function ActionTip({
  anchor,
  id,
  text,
  stay,
  leave,
  close,
}: {
  anchor: HTMLElement;
  id: string;
  text: string;
  stay: () => void;
  leave: () => void;
  close: () => void;
}) {
  const ref = useRef<HTMLSpanElement>(null);
  useLayoutEffect(() => {
    const tip = ref.current!;
    function place() {
      const rect = anchor.getBoundingClientRect();
      if (rect.bottom < 0 || rect.top > window.innerHeight) return close();
      const left = rect.left + (rect.width - tip.offsetWidth) / 2;
      const above = rect.top - tip.offsetHeight - 6;
      const top = above >= 8 ? above : rect.bottom + 6;
      tip.style.left =
        Math.max(12, Math.min(left, window.innerWidth - tip.offsetWidth - 12)) + "px";
      tip.style.top = Math.max(8, Math.min(top, window.innerHeight - tip.offsetHeight - 8)) + "px";
    }
    function dismiss(event: KeyboardEvent) {
      if (event.key !== "Escape") return;
      event.preventDefault();
      event.stopPropagation();
      close();
    }
    function outside(event: Event) {
      if (!anchor.contains(event.target as Node) && !tip.contains(event.target as Node)) close();
    }
    place();
    // A previously focused icon may still have a tip when the mouse reaches another icon.
    const opened = "daybyday:action-tip";
    document.dispatchEvent(new Event(opened));
    document.addEventListener(opened, close);
    document.addEventListener("keydown", dismiss, true);
    document.addEventListener("pointerdown", outside, true);
    document.addEventListener("focusin", outside, true);
    window.addEventListener("scroll", place, true);
    window.addEventListener("resize", place);
    return () => {
      document.removeEventListener(opened, close);
      document.removeEventListener("keydown", dismiss, true);
      document.removeEventListener("pointerdown", outside, true);
      document.removeEventListener("focusin", outside, true);
      window.removeEventListener("scroll", place, true);
      window.removeEventListener("resize", place);
    };
  }, [anchor, close, text]);
  return createPortal(
    <span
      role="tooltip"
      ref={ref}
      id={id}
      className="context-popover action-tooltip"
      onPointerEnter={stay}
      onPointerLeave={leave}
    >
      {text}
    </span>,
    anchor.closest("dialog") ?? document.body,
  );
}

export function ActionIcon({ label, hint, tone = "default", className = "", ...control }: Props) {
  const id = useId();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const timer = useRef<number | undefined>(undefined);
  const held = useRef(false);
  const clear = () => window.clearTimeout(timer.current);
  const close = useCallback(() => {
    window.clearTimeout(timer.current);
    setAnchor(null);
  }, []);
  function leave() {
    clear();
    timer.current = window.setTimeout(close, 150);
  }
  useLayoutEffect(() => clear, []);

  const trigger: HTMLAttributes<HTMLElement> = {
    className: ("icon action-icon " + className).trim(),
    "aria-label": label,
    "aria-describedby":
      [control["aria-describedby"], anchor && id].filter(Boolean).join(" ") || undefined,
    onFocus(event) {
      if (event.currentTarget.matches(":focus-visible")) setAnchor(event.currentTarget);
    },
    onBlur: close,
    onPointerEnter({ currentTarget, pointerType }) {
      if (pointerType !== "mouse") return;
      clear();
      timer.current = window.setTimeout(() => setAnchor(currentTarget), 200);
    },
    onPointerLeave({ pointerType }) {
      if (pointerType === "mouse") leave();
    },
    onPointerDown({ currentTarget, pointerType }) {
      close();
      held.current = false;
      if (pointerType === "touch") {
        timer.current = window.setTimeout(() => {
          held.current = true;
          setAnchor(currentTarget);
        }, 500);
      }
    },
    onPointerCancel: clear,
    onPointerUp: clear,
    onContextMenu(event) {
      if (held.current) event.preventDefault();
    },
    onKeyDownCapture() {
      held.current = false;
    },
    // A touch hold can synthesize a click even after pointerup. Intercept
    // that click before either a router link or a button can act on it.
    onClickCapture(event) {
      if (held.current) {
        event.preventDefault();
        event.stopPropagation();
      } else close();
    },
  };
  return (
    <>
      {control.page !== undefined ? (
        <RouteLink {...control} {...trigger} data-tone={tone} />
      ) : (
        <button type="button" {...control} {...trigger} data-tone={tone} />
      )}
      {anchor && (
        <ActionTip
          anchor={anchor}
          id={id}
          text={hint || label}
          stay={clear}
          leave={leave}
          close={close}
        />
      )}
    </>
  );
}
