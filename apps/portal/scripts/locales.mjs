import fs from "node:fs";
import path from "node:path";
import ts from "typescript";
let count = 0;
for (const file of fs
  .readdirSync("src", { recursive: true })
  .filter((f) => /\.tsx?$/.test(f))) {
  const code = ts.createSourceFile(
    file,
    fs.readFileSync(path.join("src", file), "utf-8"),
    ts.ScriptTarget.Latest,
    true,
  );
  const visit = (node) => {
    if (ts.isCallExpression(node) && node.expression.getText() === "t") {
      if (
        node.arguments.length !== 2 ||
        !node.arguments.every((n) => ts.isStringLiteral(n) && n.text.trim())
      )
        throw Error(file + " " + node.getText());
      count++;
    }
    ts.forEachChild(node, visit);
  };
  visit(code);
}
if (!count) throw Error("Missing translations");
console.log(count + " pt-BR / en-CA pairs");
