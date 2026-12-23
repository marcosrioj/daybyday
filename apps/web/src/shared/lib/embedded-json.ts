// Match one complete object or array without consuming the surrounding prose.
// Brackets in quoted strings (including escaped quotes) are data. A budget
// limits the characters read by all the searches in one text, because each
// bracket that never closes would otherwise be followed to the end.
export function jsonPrefix(text: string, budget?: { left: number }) {
  if (!/^(?:\{\s*["}]|\[\s*["{[\]\dtfn-])/.test(text)) return;
  let depth = 0;
  let quoted = false;
  for (let index = 0; index < text.length; index++) {
    if (budget && budget.left-- <= 0) return;
    const char = text[index];
    if (quoted && char === "\\") index++;
    else if (char === '"') quoted = !quoted;
    else if (!quoted && (char === "[" || char === "{")) depth++;
    else if (!quoted && (char === "]" || char === "}") && --depth === 0) {
      const raw = text.slice(0, index + 1);
      try {
        JSON.parse(raw);
        return raw;
      } catch {
        return;
      }
    }
  }
}

// Only change whitespace between validated tokens. Serializing JSON.parse's
// result would round large IDs, normalize decimals and lose duplicate keys.
export function prettyJson(raw: string) {
  const tokens = raw.match(/"(?:[^"\\]|\\.)*"|[{}[\],:]|[^\s{}[\],:"]+/g) ?? [];
  let depth = 0;
  let output = "";
  const newline = () => "\n" + "  ".repeat(Math.min(depth, 20));
  for (const [index, token] of tokens.entries()) {
    if (token === "{" || token === "[") {
      depth++;
      output += token;
      if (tokens[index + 1] !== "}" && tokens[index + 1] !== "]") output += newline();
    } else if (token === "}" || token === "]") {
      depth--;
      if (tokens[index - 1] !== "{" && tokens[index - 1] !== "[") output += newline();
      output += token;
    } else if (token === ",") output += "," + newline();
    else if (token === ":") output += ": ";
    else output += token;
  }
  return output;
}
