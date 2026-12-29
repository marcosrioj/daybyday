import {
  Fragment,
  useContext,
  useMemo,
  useState,
  useRef,
  useSyncExternalStore,
  type ComponentProps,
  type ReactNode,
} from "react";
import {
  Braces,
  ChevronRight,
  CodeXml,
  MessageSquareReply,
  Text,
  Undo2,
  type LucideIcon,
} from "lucide-react";
import type { MarkedToken, Token, Tokens } from "marked";
import { delimitedFormat, delimitedRows } from "../lib/delimited-text";
import { fieldRows, tableCheckbox } from "../lib/description-tokens";
import { jsonPrefix, prettyJson } from "../lib/embedded-json";
import { setChecks } from "../lib/reading-checks";
import {
  quoteSource,
  readDescription,
  readingLimit,
  sourceMap,
  type Source,
  type ChangeText,
} from "../lib/reading-source";
import {
  autoCompleteChecklist,
  setAutoCompleteChecklist,
  watchChecklistPreference,
} from "../lib/checklist-preference";
import { ReadingChecks } from "./reading-check";
import { ReadingList } from "./reading-list";
import { ReadingTable } from "./reading-table";
import { tableLabel } from "../lib/reading-table";
import { EditableBlock, ReadingRevision } from "./reading-editor";
import { CopyButton } from "./copy-row";
import { LinkedText, linkTarget, TextLink } from "./linked-text";
import { SectionTitle } from "./section-title";

function JsonBlock({ raw }: { raw: string }) {
  const lines = prettyJson(raw).split("\n");
  return (
    <details open className="reading-json">
      <summary>
        <ChevronRight aria-hidden />
        <Braces aria-hidden />
        JSON
      </summary>
      <pre tabIndex={0} aria-label="JSON data">
        <code>
          {lines.map((line, index) => {
            const key = /^\s*"(?:[^"\\]|\\.)*"(?=:)/.exec(line)?.[0];
            return (
              <Fragment key={index}>
                {index > 0 && "\n"}
                {key ? <span>{key}</span> : null}
                {line.slice(key?.length)}
              </Fragment>
            );
          })}
        </code>
      </pre>
    </details>
  );
}

function dataTable(
  token: Token,
  rows: string[][],
  format: "csv" | "tsv",
  text: string,
  busy: boolean,
  source?: Source,
  pasted = false,
) {
  return (
    <ReadingTable
      token={token}
      source={source?.raw ?? text}
      format={format}
      values={rows}
      pasted={pasted}
      cells={rows.map((row, index) =>
        row.map((value) => {
          const check = index && !pasted ? tableCheckbox(value) : undefined;
          return { check, content: <LinkedText text={check?.label ?? value} /> };
        }),
      )}
      onChange={source?.change}
      busy={busy}
    />
  );
}

function codeBlock(token: Tokens.Code, busy: boolean, source?: Source) {
  const { text, lang } = token;
  const language = lang?.split(/\s/)[0].toLowerCase();
  const map = source && sourceMap(source);
  const start = map?.normalized.match(/^ {0,3}(?:`{3,}|~{3,})[^\n]*\n/)?.[0].length ?? 0;
  const body = map?.range(start, text);
  if (language === "csv" || language === "tsv") {
    const rows = delimitedRows(text, language);
    if (rows) return dataTable(token, rows, language, text, busy, body);
  }
  if (!language || language === "json") {
    const raw = text.trim();
    if (jsonPrefix(raw) === raw) {
      const json = map?.range(start + text.indexOf(raw), raw);
      return (
        <EditableBlock label="JSON" kind="json" source={json} busy={busy}>
          <JsonBlock raw={raw} />
        </EditableBlock>
      );
    }
  }
  return (
    <EditableBlock label="code" source={body} busy={busy}>
      <pre tabIndex={0} aria-label="Code block">
        <code>{text}</code>
      </pre>
    </EditableBlock>
  );
}

function paragraph(token: Tokens.Paragraph, busy: boolean, source?: Source) {
  const { text, tokens } = token;
  const body = source && sourceMap(source).range(0, text);
  const rows = delimitedRows(text);
  if (rows) return dataTable(token, rows, delimitedFormat(text), text, busy, body, true);
  const fields = fieldRows(tokens);
  if (fields) {
    const map = body && sourceMap(body);
    const lines = text.split("\n");
    let offset = 0;
    return (
      <dl className="reading-fields">
        {fields.map(({ name, tokens }, index) => {
          const line = lines[index] ?? "";
          const prefix = line.match(/^[^:=]+(?:: +| *= *)/)?.[0];
          const value =
            prefix && lines.length === fields.length
              ? map?.range(offset + prefix.length, line.slice(prefix.length))
              : undefined;
          offset += line.length + 1;
          return (
            <div key={index}>
              <dt>{name}</dt>
              <dd>
                {value && tokens.length === 1 && tokens[0].type === "json" ? (
                  prose(tokens, busy, value)
                ) : (
                  <EditableBlock label={name} context={text} kind="line" source={value} busy={busy}>
                    {prose(tokens)}
                  </EditableBlock>
                )}
              </dd>
            </div>
          );
        })}
      </dl>
    );
  }
  return prose(tokens, busy, body);
}

// Only expose a replacement if inline tokens still match the original block.
function prose(tokens: Token[], busy = false, source?: Source) {
  const blocks: ReactNode[] = [];
  const map = source && sourceMap(source);
  const exact = map?.normalized === tokens.map((token) => token.raw).join("");
  let first = 0;
  let offset = 0;
  function addParagraph(end: number) {
    const part = tokens.slice(first, end);
    if (part[0]?.type === "br") offset += part.shift()!.raw.length;
    const trailing = part.at(-1)?.type === "br" ? part.pop()!.raw.length : 0;
    const raw = part.map((token) => token.raw).join("");
    if (part.length)
      blocks.push(
        <EditableBlock
          key={first}
          label="paragraph"
          source={exact ? map?.range(offset, raw) : undefined}
          busy={busy}
        >
          <p>{renderTokens(part)}</p>
        </EditableBlock>,
      );
    offset += raw.length + trailing;
  }
  for (const [index, token] of tokens.entries()) {
    if (token.type !== "json") continue;
    addParagraph(index);
    blocks.push(
      <EditableBlock
        key={index}
        label="JSON"
        kind="json"
        source={exact ? map?.range(offset, token.raw) : undefined}
        busy={busy}
      >
        <JsonBlock raw={token.raw} />
      </EditableBlock>,
    );
    offset += token.raw.length;
    first = index + 1;
  }
  addParagraph(tokens.length);
  return blocks;
}

type ReadingToken = MarkedToken | { type: "json"; raw: string };

function renderTokens(tokens: Token[], inLink = false): ReactNode {
  return tokens.map((token, index) => (
    <Fragment key={index}>{renderToken(token as ReadingToken, inLink)}</Fragment>
  ));
}

function renderToken(
  token: ReadingToken,
  inLink: boolean,
  busy = false,
  source?: Source,
): ReactNode {
  switch (token.type) {
    case "space":
      return null;
    case "def":
      return (
        <p>
          <LinkedText text={token.raw} />
        </p>
      );
    case "html":
      return token.block ? <p>{token.raw}</p> : token.raw;
    case "heading": {
      const Heading = token.depth === 1 ? "h4" : token.depth === 2 ? "h5" : "h6";
      return <Heading>{renderTokens(token.tokens)}</Heading>;
    }
    case "paragraph":
      return paragraph(token, busy, source);
    case "blockquote": {
      const quote = source?.change && quoteSource(source, token.tokens);
      if (quote) return <blockquote>{renderBlocks(token.tokens, quote, busy)}</blockquote>;
      return (
        <EditableBlock
          label="quote"
          source={source && sourceMap(source).range(0, token.raw.trimEnd())}
          busy={busy}
        >
          <blockquote>{renderTokens(token.tokens)}</blockquote>
        </EditableBlock>
      );
    }
    case "hr":
      return <hr />;
    case "br":
      return <br />;
    case "list":
      return (
        <ReadingList
          source={source?.raw ?? token.raw}
          token={token}
          renderTokens={renderTokens}
          onChange={source?.change}
          busy={busy}
        />
      );
    case "list_item":
      return (
        <li className={token.task ? "reading-check" : undefined}>{renderTokens(token.tokens)}</li>
      );
    case "checkbox":
      return (
        <input
          type="checkbox"
          checked={token.checked}
          disabled
          aria-label={token.checked ? "Completed" : "Incomplete"}
        />
      );
    case "code":
      return codeBlock(token, busy, source);
    case "json":
      return <code>{token.raw}</code>;
    case "codespan":
      return <code>{token.text}</code>;
    case "strong":
      return <strong>{renderTokens(token.tokens, inLink)}</strong>;
    case "em":
      return <em>{renderTokens(token.tokens, inLink)}</em>;
    case "del":
      return <del>{renderTokens(token.tokens, inLink)}</del>;
    case "table": {
      const rows = [token.header, ...token.rows];
      return (
        <ReadingTable
          token={token}
          source={source?.raw ?? token.raw}
          format="markdown"
          values={rows.map((row) => row.map((cell) => cell.text))}
          labels={rows.map((row) => row.map((cell) => tableLabel(cell.tokens)))}
          cells={rows.map((row, index) =>
            row.map((cell) => {
              const check = index ? tableCheckbox(cell.text, cell.tokens) : undefined;
              return { check, content: renderTokens(check?.tokens ?? cell.tokens) };
            }),
          )}
          align={token.align}
          onChange={source?.change}
          busy={busy}
        />
      );
    }
    case "link": {
      const target = !inLink && linkTarget(token.href);
      return target ? (
        <TextLink target={target}>{renderTokens(token.tokens, true)}</TextLink>
      ) : (
        token.raw
      );
    }
    case "text":
      if (token.tokens?.some((item) => item.type === "json")) return prose(token.tokens);
      if (token.tokens) return renderTokens(token.tokens, inLink);
      return inLink ? token.text : <LinkedText text={token.text} />;
    case "escape":
      return token.text;
    default:
      // HTML, images and unsupported syntax stay inert. Never insert markup.
      return token.raw;
  }
}

function Section({
  heading,
  source,
  busy,
  children,
}: {
  heading: Tokens.Heading;
  source?: Source;
  busy: boolean;
  children: ReactNode;
}) {
  const [open, setOpen] = useState(true);
  const start = heading.raw.match(/^ {0,3}#{1,6}[ \t]+/)?.[0].length ?? 0;
  const value = source && sourceMap(source).range(start, heading.text);
  return (
    <div className="reading-section">
      <div className="reading-heading">
        <button
          type="button"
          className="icon"
          aria-expanded={open}
          aria-label={(open ? "Collapse " : "Expand ") + heading.text}
          onClick={() => setOpen(!open)}
        >
          <ChevronRight aria-hidden />
        </button>
        <EditableBlock label="heading" kind="line" source={value} busy={busy}>
          {renderToken(heading, false)}
        </EditableBlock>
      </div>
      <div hidden={!open}>{children}</div>
    </div>
  );
}

function renderBlocks(tokens: Token[], source: Source, busy: boolean) {
  const map = sourceMap(source);
  let index = 0;
  let offset = 0;
  // A section ends at the next heading of equal or higher rank.
  function section(depth: number): ReactNode[] {
    const result: ReactNode[] = [];
    while (index < tokens.length) {
      const token = tokens[index] as ReadingToken;
      if (token.type === "heading" && token.depth <= depth) break;
      const block = map.range(offset, token.raw);
      const key = index++;
      offset += token.raw.length;
      if (token.type === "heading") {
        result.push(
          <Section key={key} heading={token} source={block} busy={busy}>
            {section(token.depth)}
          </Section>,
        );
      } else {
        result.push(<Fragment key={key}>{renderToken(token, false, busy, block)}</Fragment>);
      }
    }
    return result;
  }
  return section(0);
}

function Progress({
  checks,
  allowAutoComplete,
}: {
  checks: { on: boolean }[];
  allowAutoComplete: boolean;
}) {
  const enabled = useSyncExternalStore(watchChecklistPreference, autoCompleteChecklist);
  const { set, busy } = useContext(ReadingChecks);
  const total = checks.length;
  const checked = checks.filter(({ on }) => on).length;
  const all = checked === total;
  return (
    <div className="reading-progress">
      <div>
        <span>
          {checked} of {total} done
        </span>
        <progress aria-label="Checklist progress" value={checked} max={total} />
        <span>{all ? 100 : Math.min(99, Math.round((checked * 100) / total))}%</span>
        {set && total > 1 && (
          <button
            type="button"
            className="quiet"
            disabled={busy}
            onClick={() =>
              set(
                checks.flatMap(({ on }, index) => (on === all ? [index] : [])),
                !all,
              )
            }
          >
            {all ? "Uncheck all" : "Check all"}
          </button>
        )}
      </div>
      {allowAutoComplete && (
        <label>
          <input
            type="checkbox"
            role="switch"
            checked={enabled}
            disabled={busy}
            onChange={(e) => setAutoCompleteChecklist(e.target.checked)}
          />
          Auto-complete tasks and events on this browser when I check the last item
        </label>
      )}
    </div>
  );
}

type Revision = string | number;
type FormattedTextProps = {
  text: string;
  title?: string;
  icon?: LucideIcon;
  tone?: ComponentProps<typeof SectionTitle>["tone"];
  busy?: boolean;
  revision?: Revision;
  maxLength?: number;
  allowAutoComplete?: boolean;
  onSave?: (next: string, completedChecklist: boolean) => Promise<boolean | Revision>;
};

export function FormattedText(props: FormattedTextProps) {
  return (
    <ReadingRevision value={props.revision}>
      <Reader {...props} />
    </ReadingRevision>
  );
}

function Reader({
  text,
  title,
  icon = MessageSquareReply,
  tone = "green",
  busy = false,
  onSave,
  revision,
  maxLength = readingLimit,
  allowAutoComplete = false,
}: FormattedTextProps) {
  const document = useMemo(() => readDescription(text), [text]);
  const [original, setOriginal] = useState(false);
  const [undo, setUndo] = useState<{ before: string; after: string; revision?: Revision }>();
  const [saving, setSaving] = useState(false);
  const [validation, setValidation] = useState("");
  const pending = useRef(0);
  const last = useRef(0);
  const root = useRef<HTMLDivElement>(null);
  const locked = busy || saving;
  const canUndo = onSave && undo?.after === text && undo.revision === revision;
  // A check can follow another one at once. Any other change waits until the text is saved.
  async function save(next: string, kind?: "undo" | "check", complete = false) {
    if (!onSave || busy || (pending.current && kind !== "check") || !next.trim()) return false;
    if (
      kind === "undo" &&
      root.current?.querySelector("[data-unsaved]") &&
      !window.confirm("Discard unsaved edits and undo the last text change?")
    )
      return false;
    if (next.length > maxLength) {
      setValidation(
        "Use at most " +
          maxLength.toLocaleString("en-CA") +
          " characters. Your edit has not been saved.",
      );
      return false;
    }
    setValidation("");
    if (next === text) return true;
    const turn = ++last.current;
    pending.current++;
    setSaving(true);
    try {
      const result = await onSave(next, complete);
      if (result === false) return false;
      // Undo is a new conditional text edit. It takes back the last change and never restores over a different revision.
      if (turn === last.current)
        setUndo(
          kind === "undo" || (result === true && revision !== undefined)
            ? undefined
            : { before: text, after: next, revision: result === true ? undefined : result },
        );
      return true;
    } finally {
      pending.current--;
      setSaving(pending.current > 0);
    }
  }
  function check(numbers: number[], on: boolean) {
    const checks = document?.checks ?? [];
    const next = setChecks(text, checks.length, numbers, on);
    if (next === undefined) {
      setValidation("This check was not found in the original text. Use the full editor.");
      return;
    }
    const complete = on && checks.every((check, index) => check.on || numbers.includes(index));
    void save(next, "check", complete);
  }

  const change: ChangeText | undefined =
    onSave && text.length <= readingLimit ? (next) => save(next) : undefined;
  let formatted: ReactNode;
  if (document && !original) {
    try {
      formatted = renderBlocks(
        document.tokens,
        { raw: text, change: document.mapped ? change : undefined },
        locked,
      );
    } catch {
      // Extremely deep or malformed input is still readable as plain text.
      formatted = null;
    }
  }
  const plain = (
    <p className="summary">
      <LinkedText text={text} />
    </p>
  );
  if (!document && !canUndo)
    return (
      <div className={change ? "reading" : undefined}>
        {title && <SectionTitle icon={icon} tone={tone} title={title} />}
        {validation && <p role="alert">{validation}</p>}
        <EditableBlock
          label={title?.toLowerCase() ?? "answer"}
          busy={locked}
          source={{ raw: text, change }}
        >
          {plain}
        </EditableBlock>
      </div>
    );

  function showSource(next: boolean) {
    if (
      next &&
      root.current?.querySelector("[data-unsaved]") &&
      !window.confirm("Discard unsaved edits and show the original text?")
    )
      return;
    setOriginal(next);
  }
  return (
    <ReadingChecks value={{ first: document?.first ?? new Map(), set: change && check, busy }}>
      <div className="reading" ref={root} aria-busy={locked}>
        <SectionTitle icon={icon} tone={tone} title={title ?? "Answer"}>
          {saving && <small role="status">Saving…</small>}
          {canUndo && (
            <button
              type="button"
              disabled={locked}
              title="Undo text change"
              onClick={() => void save(undo.before, "undo")}
            >
              <Undo2 aria-hidden />
              <span>Undo text change</span>
            </button>
          )}
          <button
            type="button"
            title={original ? "Show formatted" : "Show original"}
            onClick={() => showSource(!original)}
          >
            {original ? <Text aria-hidden /> : <CodeXml aria-hidden />}
            <span>{original ? "Show formatted" : "Show original"}</span>
          </button>
          <CopyButton label="original" value={text} showLabel onBlocked={() => showSource(true)} />
        </SectionTitle>
        {validation && <p role="alert">{validation}</p>}
        {original ? (
          <pre tabIndex={0} aria-label="Original text">
            {text}
          </pre>
        ) : (
          <>
            {document && document.checks.length > 0 && (
              <Progress
                checks={document.checks}
                allowAutoComplete={!!change && allowAutoComplete}
              />
            )}
            <div className="reading-body">
              {formatted ?? (
                <EditableBlock label="text" source={{ raw: text, change }} busy={locked}>
                  {plain}
                </EditableBlock>
              )}
            </div>
          </>
        )}
      </div>
    </ReadingChecks>
  );
}
