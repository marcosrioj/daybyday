import { useId, useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { Check, ChevronsUpDown, Search } from "lucide-react";
import { zones } from "../constants/app";
import { FieldLabel } from "./form-fields";

type Option = { value: string; label: string; description?: string };
type SearchSelectProps = {
  label: string;
  description: string;
  options: Option[];
  value: string;
  onChange: (value: string) => void;
  placeholder: string;
  clearLabel?: string;
  disabled?: boolean;
  required?: boolean;
};

function normalize(value: string) {
  return value
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .replaceAll("_", " ")
    .toLowerCase();
}

export function SearchSelect({
  label,
  description,
  options,
  value,
  onChange,
  placeholder,
  clearLabel,
  disabled,
  required,
}: SearchSelectProps) {
  const id = useId();
  const listId = id + "-options";
  const popup = useRef<HTMLDivElement>(null);
  const [query, setQuery] = useState<string | null>(null);
  const [highlight, setHighlight] = useState<string>();
  const open = query !== null && !disabled;
  const selected = options.find((option) => option.value === value);
  const term = normalize(query?.trim() ?? "");
  const choices: Option[] = clearLabel ? [{ value: "", label: clearLabel }, ...options] : options;
  const matches = term
    ? choices.filter((option) => normalize(option.label).includes(term))
    : choices;
  const active = matches.findIndex((option) => option.value === highlight);
  const activeId = active < 0 ? undefined : listId + "-" + active;

  useLayoutEffect(() => {
    const menu = popup.current;
    if (!menu) return;
    const anchor = menu.parentElement!;
    const dialog = anchor.closest("dialog");
    const position = () => {
      const field = anchor.getBoundingClientRect();
      const bounds = dialog?.getBoundingClientRect();
      const viewport = window.visualViewport;
      const top = viewport?.offsetTop ?? 0;
      const bottom = top + (viewport?.height ?? window.innerHeight);
      const above = field.top - Math.max(bounds?.top ?? 0, top);
      const below = Math.min(bounds?.bottom ?? bottom, bottom) - field.bottom;
      const up = below < 220 && above > below;
      menu.dataset.above = String(up);
      menu.style.maxHeight = Math.min(260, Math.max(64, (up ? above : below) - 12)) + "px";
    };
    position();
    window.addEventListener("resize", position);
    window.addEventListener("scroll", position, true);
    window.visualViewport?.addEventListener("resize", position);
    return () => {
      window.removeEventListener("resize", position);
      window.removeEventListener("scroll", position, true);
      window.visualViewport?.removeEventListener("resize", position);
    };
  }, [open]);

  useLayoutEffect(() => {
    if (activeId) document.getElementById(activeId)?.scrollIntoView?.({ block: "nearest" });
  }, [activeId]);

  function close() {
    setQuery(null);
    setHighlight(undefined);
  }
  function choose(option: Option) {
    close();
    onChange(option.value);
  }
  function navigate(event: KeyboardEvent<HTMLInputElement>) {
    if (event.nativeEvent.isComposing) return;
    const { key } = event;
    if (key === "Escape" && open) {
      event.preventDefault();
      event.stopPropagation();
      close();
    } else if (key === "ArrowDown" || key === "ArrowUp") {
      event.preventDefault();
      const direction = key === "ArrowDown" ? 1 : -1;
      if (!open) setQuery("");
      if (matches.length) {
        const from = active < 0 && direction < 0 ? 0 : active;
        setHighlight(matches[(from + direction + matches.length) % matches.length].value);
      }
    } else if (key === "Enter" && open) {
      event.preventDefault();
      const match = matches[active] ?? (term ? matches[0] : undefined);
      if (match) choose(match);
      else if (!term) close();
    } else if (!open && key.length === 1 && !event.ctrlKey && !event.metaKey && !event.altKey) {
      event.currentTarget.select();
    }
  }

  const Icon = open ? Search : ChevronsUpDown;
  return (
    <div className="form-field search-select">
      <FieldLabel htmlFor={id} label={label} description={description} />
      <div className="search-select-control">
        <input
          id={id}
          role="combobox"
          aria-autocomplete="list"
          aria-describedby={id + "-help"}
          aria-required={required}
          aria-expanded={open}
          aria-controls={open ? listId : undefined}
          aria-activedescendant={activeId}
          disabled={disabled}
          autoComplete="off"
          spellCheck={false}
          placeholder={open ? placeholder : clearLabel || placeholder}
          value={open ? query : (selected?.label ?? "")}
          onFocus={() => setQuery("")}
          onClick={() => {
            if (!open) setQuery("");
          }}
          onChange={(event) => {
            setQuery(event.target.value);
            setHighlight(undefined);
          }}
          onKeyDown={navigate}
          onBlur={close}
        />
        <Icon aria-hidden />
        {open && (
          <div
            className="search-options"
            ref={popup}
            onMouseDown={(event) => event.preventDefault()}
          >
            <div id={listId} role="listbox" aria-label={label + " options"}>
              {matches.map((option, index) => (
                <button
                  type="button"
                  role="option"
                  key={option.value}
                  id={listId + "-" + index}
                  aria-selected={option.value === value}
                  data-active={index === active}
                  tabIndex={-1}
                  onClick={() => choose(option)}
                >
                  <span>
                    {option.label}
                    {option.description && <small>{option.description}</small>}
                  </span>
                  {option.value === value && <Check aria-hidden />}
                </button>
              ))}
            </div>
            {!matches.length && <p role="status">No matches found.</p>}
          </div>
        )}
      </div>
    </div>
  );
}

const timeZones = zones.map((value) => ({ value, label: value }));

export function TimeZoneField(
  props: Pick<SearchSelectProps, "description" | "value" | "onChange" | "disabled">,
) {
  const zone = props.value;
  return (
    <SearchSelect
      {...props}
      required
      label="Time zone"
      placeholder="Find a time zone"
      options={
        zone && !zones.includes(zone) ? [{ value: zone, label: zone }, ...timeZones] : timeZones
      }
    />
  );
}
