// Outside a labelled fence, leave ambiguous paragraphs to the Markdown reader.
function looksLikeData(rows: string[][], text: string) {
  const [header, ...body] = rows;
  const column = /^\p{L}[\p{L}\p{M}\p{N}_ -]{0,47}$/u;
  if (body.length < 2 || !header.every((name) => column.test(name.trim()))) return false;
  if (/[{}[\]|`<>*~]|^ *(?:[-+#]|\d+[.)])\s/m.test(text)) return false;
  return (
    /[\t"]/.test(text) ||
    rows.every((row) => row.every((value) => !/\s/.test(value))) ||
    body.every((row) => row.some((value) => /^[+-]?\d+(?:\.\d+)?%?$/.test(value.trim())))
  );
}

/** The first row supplies column headings. Never convert or trim cell values. */
export function delimitedRows(text: string, format?: "csv" | "tsv"): string[][] | null {
  if (text.length > 16_384) return null;
  const separator = format === "tsv" || (!format && text.includes("\t")) ? "\t" : ",";
  if (!text.includes(separator)) return null;

  // Match at the current position only. A quoted field can span lines and
  // escape a quote by doubling it. A closing quote must end the field.
  const field = new RegExp(
    `(?:"((?:[^"]|"")*)"|([^"${separator}\r\n]*))(${separator}|\r\n?|\n|$)`,
    "y",
  );
  const rows: string[][] = [];
  let row: string[] = [];
  for (;;) {
    const match = field.exec(text);
    if (!match) return null;
    const [, quoted, plain, end] = match;
    row.push(plain ?? quoted.replaceAll('""', '"'));
    if (row.length > 20) return null;
    if (end === separator) continue;

    if (row.length < 2 || (rows.length && row.length !== rows[0].length)) return null;
    rows.push(row);
    if (rows.length * row.length > 1000) return null;
    if (field.lastIndex === text.length) break;
    row = [];
  }
  if (rows.length < 2 || (!format && !looksLikeData(rows, text))) return null;
  return rows;
}
