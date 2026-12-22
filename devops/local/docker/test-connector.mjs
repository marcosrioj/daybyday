// Disposable Compose fixture only. The application can reach only this internal
// service, which relays the two test ports and signs synthetic Google responses.
import { createHash, generateKeyPairSync, sign } from "node:crypto";
import { readFileSync, writeFileSync } from "node:fs";
import { createServer } from "node:https";
import { connect, createServer as relay } from "node:net";

for (const [test, origin] of [
  [17443, 8443],
  [18081, Number(process.env.ENV_MCP_PORT)],
]) {
  relay((client) => {
    const app = connect(origin, "app");
    app.on("error", () => client.destroy());
    client.on("error", () => app.destroy());
    client.pipe(app).pipe(client);
  }).listen(test);
}

const { privateKey, publicKey } = generateKeyPairSync("rsa", { modulusLength: 2048 });
const jwk = { ...publicKey.export({ format: "jwk" }), kid: "fixture", alg: "RS256", use: "sig" };
const encode = (value) => Buffer.from(JSON.stringify(value)).toString("base64url");
const ssl = { key: readFileSync("/fixture/tls.key"), cert: readFileSync("/fixture/tls.crt") };

function signedToken(claims) {
  const header = encode({ alg: "RS256", kid: jwk.kid });
  const payload = encode({
    iss: "https://accounts.google.com",
    exp: Math.floor(Date.now() / 1000) + 300,
    email_verified: true,
    ...claims,
  });
  const token = header + "." + payload;
  return token + "." + sign("RSA-SHA256", Buffer.from(token), privateKey).toString("base64url");
}

// The test harness reads this short-lived synthetic Pub/Sub token via a private tmpfs.
writeFileSync(
  "/tmp/push",
  signedToken({
    aud: "https://mcp.example.com/api/mail/push",
    email: "daybyday-push@sample-project.iam.gserviceaccount.com",
    sub: "fixture-push",
  }),
  { mode: 0o600 },
);

createServer(ssl, async (request, response) => {
  response.setHeader("Content-Type", "application/json");
  if (request.url === "/oauth2/v3/certs" && request.method === "GET") {
    response.end(JSON.stringify({ keys: [jwk] }));
    return;
  }
  let body = "";
  for await (const chunk of request) body += chunk;
  const form = new URLSearchParams(body);
  const [nonce, challenge, host] = (form.get("code") || "").split("~");
  if (
    request.url !== "/token" ||
    request.method !== "POST" ||
    form.get("client_id") !== "fixture-2026.apps.googleusercontent.com" ||
    form.get("client_secret") !== "synthetic" ||
    form.get("grant_type") !== "authorization_code" ||
    form.get("redirect_uri") !== "https://" + host + "/api/session/google/callback" ||
    createHash("sha256")
      .update(form.get("code_verifier") || "")
      .digest("base64url") !== challenge
  ) {
    response.writeHead(400).end("{}");
    return;
  }
  response.end(
    JSON.stringify({
      id_token: signedToken({
        aud: form.get("client_id"),
        email: "daybyday.fixture@gmail.com",
        sub: "fixture-person",
        nonce,
      }),
      token_type: "Bearer",
      scope:
        "https://www.googleapis.com/auth/tasks https://www.googleapis.com/auth/calendar.events.owned",
      refresh_token: "synthetic",
    }),
  );
}).listen(443);
