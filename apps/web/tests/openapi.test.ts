// @vitest-environment node
import { readFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";
import openapiTS, { astToString, COMMENT_HEADER } from "openapi-typescript";
import { format, resolveConfig } from "prettier";
import { expect, it } from "vitest";

it("keeps the checked-in web client in sync with the server export", async () => {
  const schema = new URL("../../../docs/backend/openapi.json", import.meta.url);
  const filepath = fileURLToPath(new URL("../src/platform/openapi.ts", import.meta.url));
  const generated = COMMENT_HEADER + astToString(await openapiTS(schema));
  const expected = await format(generated, { ...(await resolveConfig(filepath)), filepath });
  expect(await readFile(filepath, "utf8"), "Run npm run api:generate in apps/web").toBe(expected);
});
