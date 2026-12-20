import { expect, it } from "vitest";
import { delimitedRows } from "../src/shared/lib/delimited-text";

it("detects compact CSV, numeric records and pasted tab-separated cells", () => {
  expect(delimitedRows("Task,Status\nRead,Done\nWrite,Open")).toEqual([
    ["Task", "Status"],
    ["Read", "Done"],
    ["Write", "Open"],
  ]);
  expect(delimitedRows("Item, Count\nBlue pen, 001\nPaper, 9007199254740993")?.[2]).toEqual([
    "Paper",
    " 9007199254740993",
  ]);
  expect(delimitedRows("Task\tOwner\r\nRead, sign\tLee\r\nSend\tSam\r\n")?.[1]).toEqual([
    "Read, sign",
    "Lee",
  ]);
});

it("keeps quoted separators, doubled quotes, embedded newlines and empty cells", () => {
  expect(delimitedRows('Item,Owner\n"Pen, blue",Lee\nBook,Sam')?.[1]).toEqual(["Pen, blue", "Lee"]);
  expect(delimitedRows('Item,Notes,Code\n"Pen, blue","1"" tip\r\nBoxed",', "csv")).toEqual([
    ["Item", "Notes", "Code"],
    ["Pen, blue", '1" tip\r\nBoxed', ""],
  ]);
  expect(delimitedRows('Item\tNotes\nPaper\t"check\tstock"', "tsv")?.[1]).toEqual([
    "Paper",
    "check\tstock",
  ]);
});

it("requires stronger evidence outside labelled fences", () => {
  for (const text of [
    "Task,Status\nRead,Done",
    "Today, please call\nTomorrow, please write\nLater, please check",
    "1,2\n3,4\n5,6",
    "Task,Status\n- Read,1\n- Write,2",
    '["Task","Status"]\n["Read","Done"]\n["Write","Open"]',
  ]) {
    expect(delimitedRows(text)).toBeNull();
  }
});

it("rejects malformed or excessive tables without returning partial data", () => {
  for (const text of [
    "A,B",
    "A\nB",
    "A,B\n1,2,3",
    "A,B\n1,2\n\n3,4",
    'A,B\n1,"missing',
    'A,B\n1,un"quoted',
    'A,B\n1,"closed"extra',
    "A,B\n1," + "x".repeat(16_384),
    "A,B\n" + "1,2\n".repeat(500),
    ("A,".repeat(20) + "B\n").repeat(2),
  ]) {
    expect(delimitedRows(text, "csv")).toBeNull();
  }
});
