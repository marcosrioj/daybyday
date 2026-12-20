import { Fragment, useMemo, useState, type ReactNode } from "react";
import { Braces, ChevronRight, CodeXml, Text } from "lucide-react";
import type { MarkedToken, Token, Tokens } from "marked";
import { delimitedRows } from "../lib/delimited-text";
import { descriptionTokens, fieldRows } from "../lib/description-tokens";
import { jsonPrefix, prettyJson } from "../lib/embedded-json";
import { CopyButton } from "./copy-row";
import { LinkedText, linkTarget, TextLink } from "./linked-text";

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

function table([header, ...rows]: ReactNode[][], align?: Tokens.Table["align"]) {
  return (
    <div className="reading-table" tabIndex={0} role="region" aria-label="Data table">
      <table>
        <thead>
          <tr>
            {header.map((cell, index) => (
              <th key={index} scope="col" data-align={align?.[index]}>
                {cell}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => (
            <tr key={index}>
              {row.map((cell, column) => (
                <td key={column} data-align={align?.[column]}>
                  {cell}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function dataTable(rows: string[][]) {
  return table(rows.map((row) => row.map((value) => <LinkedText text={value} />)));
}

function codeBlock({ text, lang }: Tokens.Code) {
  const language = lang?.split(/\s/)[0].toLowerCase();
  if (language === "csv" || language === "tsv") {
    const rows = delimitedRows(text, language);
    if (rows) return dataTable(rows);
  }
  if (!language || language === "json") {
    const raw = text.trim();
    if (jsonPrefix(raw) === raw) return <JsonBlock raw={raw} />;
  }
  return (
    <pre tabIndex={0} aria-label="Code block">
      <code>{text}</code>
    </pre>
  );
}

function paragraph({ text, tokens }: Tokens.Paragraph) {
  const rows = delimitedRows(text);
  if (rows) return dataTable(rows);
  const fields = fieldRows(tokens);
  if (fields)
    return (
      <dl className="reading-fields">
        {fields.map(({ name, tokens }, index) => (
          <div key={index}>
            <dt>{name}</dt>
            <dd>{prose(tokens)}</dd>
          </div>
        ))}
      </dl>
    );

  return prose(tokens);
}

// A JSON panel between two pieces of prose must sit outside both paragraphs.
function prose(tokens: Token[]) {
  const blocks: ReactNode[] = [];
  let start = 0;
  function addParagraph(end: number) {
    const part = tokens.slice(start, end);
    if (part[0]?.type === "br") part.shift();
    if (part.at(-1)?.type === "br") part.pop();
    if (part.length) blocks.push(<p key={start}>{renderTokens(part)}</p>);
  }
  for (const [index, token] of tokens.entries()) {
    if (token.type !== "json") continue;
    addParagraph(index);
    blocks.push(<JsonBlock key={index} raw={token.raw} />);
    start = index + 1;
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

function renderToken(token: ReadingToken, inLink: boolean): ReactNode {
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
      return paragraph(token);
    case "blockquote":
      return <blockquote>{renderTokens(token.tokens)}</blockquote>;
    case "hr":
      return <hr />;
    case "br":
      return <br />;
    case "list": {
      const items = renderTokens(token.items);
      return token.ordered ? <ol start={Number(token.start)}>{items}</ol> : <ul>{items}</ul>;
    }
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
      return codeBlock(token);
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
    case "table":
      return table(
        [token.header, ...token.rows].map((row) => row.map((cell) => renderTokens(cell.tokens))),
        token.align,
      );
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

function format(text: string) {
  // Provider reads may exceed the editor limits. Bound parsing and preserve
  // a readable fallback for oversized or excessively nested input.
  if (text.length > 16_384) return null;
  try {
    const tokens = descriptionTokens(text);
    return tokens && renderTokens(tokens);
  } catch {
    return null;
  }
}

export function FormattedText({ text, title }: { text: string; title?: string }) {
  const formatted = useMemo(() => format(text), [text]);
  const [original, setOriginal] = useState(false);
  if (!formatted)
    return (
      <div>
        {title && <h3>{title}</h3>}
        <p className="summary">
          <LinkedText text={text} />
        </p>
      </div>
    );
  return (
    <div className="reading">
      <div className="reading-tools">
        <h3>{title ?? "Answer"}</h3>
        <button type="button" onClick={() => setOriginal(!original)}>
          {original ? <Text aria-hidden /> : <CodeXml aria-hidden />}
          {original ? "Show formatted" : "Show original"}
        </button>
        <CopyButton label="original" value={text} showLabel onBlocked={() => setOriginal(true)} />
      </div>
      {original ? (
        <pre tabIndex={0} aria-label="Original text">
          {text}
        </pre>
      ) : (
        <div className="reading-body">{formatted}</div>
      )}
    </div>
  );
}
