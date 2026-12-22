"""Connect a synthetic assistant to one user's MCP address, as a real client and the approving browser would."""

import base64
import hashlib
import secrets
from urllib.parse import parse_qs, urlencode, urlsplit

REDIRECT = "https://client.example.test/callback"


def connect(browser, machine, address, scopes):
    """Return the client ID and the token response.

    browser(path, body=None, status=200) sends a request of the signed-in browser. machine(path, body, form=False) sends
    one of the client, which has no cookie.
    """
    client = machine(
        "/api/oauth/register",
        {"client_name": "Synthetic assistant", "redirect_uris": [REDIRECT]},
    )["client_id"]
    verifier = secrets.token_urlsafe(48)
    challenge = base64.urlsafe_b64encode(hashlib.sha256(verifier.encode()).digest()).rstrip(b"=")
    state = secrets.token_hex(16)
    page = browser(
        "/api/oauth/authorize?"
        + urlencode(
            {
                "client_id": client,
                "redirect_uri": REDIRECT,
                "response_type": "code",
                "scope": " ".join(scopes),
                "state": state,
                "code_challenge": challenge.decode(),
                "code_challenge_method": "S256",
                "resource": address,
            }
        ),
        status=302,
    )
    assert "/#/settings/mcp/connect/" in page
    request = "/api/oauth/requests/" + page.rsplit("/", 1)[1]
    assert sorted(browser(request)["requested"]) == sorted(scopes)
    answer = browser(request, {"approve": True, "scopes": list(scopes)})
    query = parse_qs(urlsplit(answer).query)
    assert answer.startswith(REDIRECT + "?") and query["state"] == [state]
    token = machine(
        "/api/oauth/token",
        {
            "grant_type": "authorization_code",
            "code": query["code"][0],
            "redirect_uri": REDIRECT,
            "client_id": client,
            "code_verifier": verifier,
            "resource": address,
        },
        form=True,
    )
    assert token["token_type"] == "Bearer" and token["access_token"] and token["refresh_token"]
    return client, token
