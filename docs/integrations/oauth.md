# Sign in assistants with OAuth

DayByDay is an OAuth 2.1 authorization server for MCP clients. An assistant that supports MCP authorization finds the server on its own, registers itself, sends you to approve it in the web app and then holds short-lived tokens that you can end at any time. The [static MCP key](mcp.md#issue-a-key) keeps working beside it unless you switch it off.

OAuth is on by default. A token acts for the person who approved it: the owner, or a [member](../security/multi-user.md). Mail permissions on a member's token reach only that member's own Gmail grant, never the owner's. A member sees only their own connections.

## Connect an assistant

1. In the assistant, add the MCP server at your [remote address](mcp.md#choose-an-endpoint), for example `https://mcp.example.com`, and choose OAuth or leave the key empty. A request without a key answers `401` with `WWW-Authenticate: Bearer realm="DayByDay", resource_metadata="https://mcp.example.com/.well-known/oauth-protected-resource"`.
2. The assistant reads the metadata, registers a public client and opens your browser at `/api/oauth/authorize`. DayByDay checks the request and sends the browser to **Settings → MCP access** with the request open.
3. Sign in if needed. The page names the assistant, shows the host the browser returns to and lists every permission. The permissions it asked for are ticked. Tick or clear any of the nine, then choose **Allow** or **Decline**.
4. The browser returns to the assistant with a one-time code, and the assistant trades it for tokens.

The approval page needs the owner session, so it works only on a browser address: the [browser hostname](cloudflare-tunnel.md#enable-browser-access) when it is enabled, or `https://localhost:7443` on the computer that runs DayByDay. If you cannot sign in on that browser, decline and start again from a browser that can. A request waits 10 minutes and is answered once.

**Connected assistants** in **Settings → MCP access** lists each connection with its permissions, when it was approved and when it last renewed. **Disconnect** ends it at once. **Recent activity** shows the last 100 events: registrations, approvals, declines, renewals, revocations and any replay that closed a connection.

## Switch the static key off

Set `DAY_MCP_STATIC_KEY=0` before `./daybyday` starts the app (the Compose file passes it through). The static key then stops working on the MCP route and on the local script routes, and **Settings → MCP access** hides the key controls. Local scripts that use the key for `/api/activity`, `/api/questions` or `mail:send` need the key, so keep it on while you use them. Switch OAuth off with `DAY_OAUTH=0`: the endpoints answer `404` and every token stops working. Unset either variable to turn it back on.

## Protocol details

| Item                                          | Behaviour                                                                                                                                                                                                                                                                                 |
| --------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `GET /.well-known/oauth-protected-resource`   | RFC 9728 metadata. `resource` is the MCP origin and `authorization_servers` names the issuer.                                                                                                                                                                                             |
| `GET /.well-known/oauth-authorization-server` | RFC 8414 metadata: the endpoints, `S256` as the only PKCE method, `none` as the only client authentication, the two grants and the nine scopes.                                                                                                                                           |
| `POST /api/oauth/register`                    | RFC 7591 dynamic registration of a public client. Needs `redirect_uris` (1 to 5). Answers `200` with the `client_id`. At most 100 clients exist and an unused one is removed after 7 days.                                                                                                |
| `GET /api/oauth/authorize`                    | `response_type=code`, `code_challenge` with `code_challenge_method=S256`, optional `scope`, `state` and `resource`. An unknown client or an unregistered redirect URI is an error page, never a redirect. Other mistakes return to the client with `error`, `state` and `iss` (RFC 9207). |
| `POST /api/oauth/token`                       | A form with `authorization_code` (`code`, `code_verifier`, `redirect_uri`, `client_id`) or `refresh_token`. Answers `access_token`, `refresh_token`, `expires_in` (900) and `scope`.                                                                                                      |
| `POST /api/oauth/revoke`                      | RFC 7009. A refresh token ends the whole connection and an access token ends itself. Always answers `200`.                                                                                                                                                                                |

- **Redirect URIs** match exactly. They must be `https`, `http` on a loopback address with any port, or a private-use scheme written as a reversed domain name such as `com.example.app:/callback`. Fragments, user information and other schemes are refused.
- **Audience.** `resource`, when sent, must equal the MCP origin (the MCP hostname, or `https://localhost:7443` without one) and a token is accepted only for that origin. A token issued for one hostname does not work after the hostname changes.
- **Lifetimes.** A code lasts 60 seconds and works once. An access token lasts 15 minutes. A refresh token lasts 30 days and rotates on every use. Presenting a used code or a used refresh token closes the connection and deletes its tokens.
- **Scopes.** The granted scope may be narrower than the one requested, and a refresh may ask for less than the grant. The nine [permission scopes](mcp.md#permission-scopes) are the only ones, and the same checks that guard the static key guard a token. A request without a scope asks for read access.
- **Storage.** Codes and tokens are stored as SHA-256 hashes only, so a database copy holds none. The [audit log](#connect-an-assistant) holds fixed event names and never a token or code. [Settings backups](../operations/recovery.md#sync-after-a-restore) do not carry OAuth tables.
- **Errors** use the RFC 6749 shape `{"error": "...", "error_description": "..."}`. A refused scope on the MCP route answers `403` with `WWW-Authenticate: Bearer error="insufficient_scope", resource_metadata="..."`, and a bad token answers `401` with `error="invalid_token"`.
- **Routes through the tunnel.** The metadata, registration, token and revocation routes are reachable on the [MCP hostname](cloudflare-tunnel.md#oauth-routes). They refuse a cookie or a key. The approval page and the connections list need the owner session and live only on the browser address.

## Verify

Run the [OAuth service tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Session/OAuthTests.cs) and the [host tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/OAuthHostTests.cs), which use a disposable database and no real assistant. No real MCP client has completed this flow yet: that check stays in [remaining work](../future/README.md#stage-3-multi-user-and-oauth).
