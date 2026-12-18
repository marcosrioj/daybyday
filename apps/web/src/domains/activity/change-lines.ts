type Line = { kind: "removed" | "added"; number: number; text: string };

function lines(value: string | null) {
  return value === null ? [] : value.split(/\r\n?|\n/);
}

// Use the longest common subsequence for ordinary fields. For long, unrelated
// documents, match lines in order with a linear index instead of a quadratic table.
function matchLines(before: string[], after: string[]) {
  const matches: [number, number][] = [];
  if (!before.length || !after.length) return matches;
  if (before.length * after.length > 65_536) {
    const positions = new Map<string, number[]>();
    for (let j = after.length - 1; j >= 0; j--) {
      const line = after[j];
      const indices = positions.get(line);
      if (indices) indices.push(j);
      else positions.set(line, [j]);
    }
    let last = -1;
    before.forEach((line, i) => {
      const indices = positions.get(line);
      if (!indices) return;
      while (indices.length && indices[indices.length - 1] <= last) indices.pop();
      const j = indices.pop();
      if (j !== undefined) {
        matches.push([i, j]);
        last = j;
      }
    });
    return matches;
  }

  const width = after.length + 1;
  const lengths = new Uint16Array((before.length + 1) * width);
  for (let i = before.length - 1; i >= 0; i--) {
    for (let j = after.length - 1; j >= 0; j--) {
      const k = i * width + j;
      lengths[k] =
        before[i] === after[j]
          ? 1 + lengths[k + width + 1]
          : Math.max(lengths[k + width], lengths[k + 1]);
    }
  }
  let i = 0;
  let j = 0;
  while (i < before.length && j < after.length) {
    const k = i * width + j;
    if (before[i] === after[j]) matches.push([i++, j++]);
    else if (lengths[k + width] >= lengths[k + 1]) i++;
    else j++;
  }
  return matches;
}

export function changeLines(before: string | null, after: string | null): Line[] {
  if (before === after) return [];
  const oldLines = lines(before);
  const newLines = lines(after);
  const matches = matchLines(oldLines, newLines);
  matches.push([oldLines.length, newLines.length]);
  const changes: Line[] = [];
  let i = 0;
  let j = 0;
  for (const [oldIndex, newIndex] of matches) {
    for (; i < oldIndex; i++) changes.push({ kind: "removed", number: i + 1, text: oldLines[i] });
    for (; j < newIndex; j++) changes.push({ kind: "added", number: j + 1, text: newLines[j] });
    i++;
    j++;
  }
  return changes;
}
