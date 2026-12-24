"""Exercise the Settings backup workflow against a disposable database."""

import json
import os
import subprocess
import uuid


def configure_zone(request, local, zone):
    settings = {"triageEnabled": False, "taskListId": None, "zone": zone}
    assert request("mail/settings", 200, settings, method="PUT", **local)
    assert request("mail")["zone"] == zone


def check_rollback(request, restore, confirmation, local, interaction, history, root):
    # Fail at the last insert after all four tables have been cleared in the transaction.
    if os.environ.get("PGHOST") != str(root) or not (root / "data/postmaster.pid").is_file():
        raise SystemExit("The rollback test requires the disposable socket.")

    def permissions(statement):
        subprocess.run(
            ["psql", "-Xqw", "-v", "ON_ERROR_STOP=1", "-c", statement],
            env={**os.environ, "PGUSER": "migrator"},
            check=True,
        )

    permissions("REVOKE INSERT ON security.activity FROM dayapp")
    try:
        request(restore, 500, confirmation, **local)
        # A failed log insert must not invite a repeat of a committed change.
        note = {"question": "Synthetic record", "answer": None, "tags": []}
        path = "questions/" + request("questions", 201, note, log_warning=True, **local)
        assert request(path + "?version=1", method="DELETE", log_warning=True, **local)
        request(path, 404)
    finally:
        permissions("GRANT INSERT ON security.activity TO dayapp")
    assert request("questions")["items"] == []
    assert request(interaction) == history
    # Settings are applied only after every record was written, so a failed restore keeps them.
    assert request("mail")["zone"] == "UTC"


def sql(statement, **values):
    # The migrator owns the tables, so this reaches rows that the runtime role may only change through the host.
    return subprocess.run(
        [
            "psql",
            "-XqwAt",
            "-v",
            "ON_ERROR_STOP=1",
            *[f"-v{name}={value}" for name, value in values.items()],
        ],
        input=statement,
        env={**os.environ, "PGUSER": "migrator"},
        check=True,
        capture_output=True,
        text=True,
    ).stdout.strip()


def check_key_change(request, local, bearer):
    # The runtime role encrypts everything again. A database export shows what a stolen copy would.
    request("encryption/key", 403, method="POST")
    request("encryption/key", 401, method="POST", **bearer)
    before = request("activity?limit=100")["items"]
    assert request("encryption/key", 200, method="POST", **local)
    state = request("encryption")
    assert state["encrypted"] and state["changedUtc"] and state["nextChangeUtc"]
    request("encryption/key", 409, method="POST", **local)
    changed, *after = request("activity?limit=100")["items"]
    assert changed["action"] == "encryption_key_change" and after == before[:99]
    dump = subprocess.run(["pg_dump"], check=True, capture_output=True).stdout
    # Tags and tasks are not encrypted. They prove that the words below would be found.
    assert "résumé".encode() in dump and b"Pack the van" in dump
    for private in (b"When should we plan?", b"Friday afternoon", b"disposable task list"):
        assert private not in dump, private


MAIL_DOCUMENT = "WHERE name = 'mail'"


def check_settings_recovery(request, local, restore, confirmation):
    # The mail settings live in the database. A damaged document must stop the backup and the restore without
    # losing anything, and a restore of records alone must still work.
    original = sql(f"SELECT content FROM security.user_documents {MAIL_DOCUMENT}")
    assert original.startswith("{")
    try:
        sql(f"UPDATE security.user_documents SET content = '{{' {MAIL_DOCUMENT}")
        request("backups", 503, method="POST", **local)
        request(restore, 503, confirmation, **local)
        assert request("questions")["items"] == []
        safety = request("backups?limit=1")["items"][0]
        assert safety["source"] == "safety" and not safety["hasSettings"]
        copy = json.loads(request(f"backups/{safety['id']}/download", download=True))
        assert copy["version"] == 1 and copy["data"]["settings"] is None
        # Records can still be restored without replacing the damaged document.
        request(f"backups/{safety['id']}/restore", 200, confirmation, **local)
        assert sql(f"SELECT content FROM security.user_documents {MAIL_DOCUMENT}") == "{"
    finally:
        sql(
            f"UPDATE security.user_documents SET content = :'content' {MAIL_DOCUMENT}",
            content=original,
        )
    assert request("mail")["zone"] == "UTC"


def check_backups(request, local, bearer, interaction, root):
    draft = {
        "question": "When should we plan?",
        "answer": "Friday afternoon",
        "tags": ["work", "résumé"],
    }
    first = "questions/" + request("questions", 201, draft, **local)
    second = "questions/" + request(
        "questions", 201, {**draft, "question": "Which day?", "tags": ["work"]}, **local
    )
    expected = [request(first), request(second)]
    # Tasks and events live in the planning schema and belong in the archive too.
    task = "planning/tasks/" + request(
        "planning/tasks",
        200,
        {
            "listId": "@default",
            "title": "Pack the van",
            "description": "Synthetic task.",
            "dueDate": "2026-12-30",
            "completed": False,
        },
        **local,
    )
    event = "planning/calendar/" + request(
        "planning/calendar",
        200,
        {
            "id": uuid.uuid4().hex,
            "title": "Synthetic review",
            "description": "",
            "zone": "UTC",
            "dueDate": "2026-12-31",
        },
        **local,
    )
    task += "?listId=@default"
    planned = [request(task), request(event)]
    links = request("questions/tags")
    history = request(interaction)
    change = request("activity?source=web&action=question_update&changesOnly=true")["items"][0]
    change_path = "activity?interactionId=" + change["id"]
    fields = request(change_path)["items"][0]["changes"]
    assert fields and change["hasChanges"]

    # Archives carry records, planning data, the mail settings and the rules for assistants, never credentials or user
    # IDs.
    configure_zone(request, local, "America/Toronto")
    rules = {"rules": "Answer in French.", "askDays": 0}
    assert request("mcp-access/settings", 200, rules, method="PUT", **local)

    request("backups", 401, **bearer)
    request("backups", 401, method="POST", **bearer)
    request("backups", 403, method="POST")
    original = str(uuid.UUID(request("backups", 201, method="POST", **local)))
    download = f"backups/{original}/download"
    request(download, 401, **bearer)
    request(download, 403, **{"Sec-Fetch-Site": "cross-site"})
    archive = request(download, download=True)
    payload = json.loads(archive)
    assert payload["format"] == "daybyday" and payload["version"] == 1
    planning = payload["data"]["planning"]
    assert [row["title"] for row in planning["tasks"]] == ["Pack the van"]
    assert [row["title"] for row in planning["events"]] == ["Synthetic review"]
    assert len(planning["taskLists"]) == 1 and len(planning["calendars"]) == 1
    assert len(planning["versions"]) >= 2 and len(payload["data"]["questionVersions"]) >= 2
    settings = payload["data"]["settings"]
    assert settings["mail"] == {
        "triageEnabled": False,
        "taskListId": None,
        "zone": "America/Toronto",
    }
    for private in (request("session")["email"], "userId"):
        at = archive.find(private.encode())
        assert at < 0, archive[max(0, at - 300) : at + 60]
    assert settings["assistants"] == rules and list(settings) == ["mail", "assistants"]
    entry = next(row for row in payload["data"]["activity"] if row["id"] == change["id"])
    assert json.loads(entry["changesJson"]) == fields
    assert b"Friday afternoon" in archive
    # The activity log redacts secret-looking values. Record history keeps the previous content so that an undo can
    # restore it, which makes the archive as private as the records themselves.
    activity = json.dumps(payload["data"]["activity"]).encode()
    assert b"password=old-fixture" not in activity and b"password=new-fixture" not in activity
    # An archive from before a new key downloads unchanged, and it is restored below.
    check_key_change(request, local, bearer)
    assert [request(first), request(second)] == expected
    assert request(interaction) == history
    assert request(download, download=True) == archive
    page = request("backups?limit=1")
    saved = page["items"][0]
    assert saved["id"] == original and saved["source"] == "manual" and saved["hasSettings"]
    assert saved["questions"] == 2 and saved["tags"] == 2
    assert saved["activity"] >= history["total"]
    assert saved["sizeBytes"] == len(archive)

    # Reject malformed or changed archives without saving them or touching the database.
    request("backups/upload", 403, archive)
    request("backups/upload", 401, archive, **bearer)
    for invalid in (b"PGDMP", b"{}", archive.replace(b"Friday afternoon", b"Sunday afternoon")):
        request("backups/upload", 422, invalid, **local)
    assert request("backups?limit=1") == page
    for path in (first, second):
        assert request(path + "?version=1", method="DELETE", **local)
    for path, current in zip((task, event), planned):
        assert request(path, method="DELETE", **local, **{"If-Match": current["etag"]})

    # Only the upload action accepts a body larger than the 64 KiB host default.
    large_archive = archive + b" " * (256 * 1024)
    uploaded = str(uuid.UUID(request("backups/upload", 201, large_archive, **local)))
    assert uploaded != original
    assert request(f"backups/{uploaded}/download", download=True) == large_archive
    latest = request("backups?limit=1")
    assert latest["hasMore"] and latest["items"][0]["source"] == "upload"
    assert latest["items"][0]["id"] == uploaded
    assert request("backups?offset=1&limit=1")["items"] == [saved]
    restore = f"backups/{uploaded}/restore"
    confirmation = {"confirmation": "RESTORE"}
    request(restore, 401, confirmation, **bearer)
    request(restore, 403, confirmation)
    request(restore, 422, {"confirmation": "CANCEL"}, **local)
    assert request("backups?limit=1") == latest
    assert request("questions")["items"] == []

    configure_zone(request, local, "UTC")
    newer = {"rules": "Answer in English.", "askDays": 90}
    assert request("mcp-access/settings", 200, newer, method="PUT", **local)
    check_rollback(request, restore, confirmation, local, interaction, history, root)
    check_settings_recovery(request, local, restore, confirmation)
    safety = str(uuid.UUID(request(restore, 200, confirmation, **local)))
    assert request("mail")["zone"] == "America/Toronto"
    assert request("mcp-access/settings") == rules
    safety_archive = json.loads(request(f"backups/{safety}/download", download=True))
    assert safety_archive["data"]["settings"]["mail"]["zone"] == "UTC"
    assert safety not in (uploaded, original)
    before_restore = request("backups?limit=1")["items"][0]
    assert before_restore["id"] == safety and before_restore["source"] == "safety"
    assert before_restore["questions"] == 0 and before_restore["tags"] == 0
    assert [request(first), request(second)] == expected
    assert [request(task), request(event)] == planned
    assert request("questions/tags") == links
    assert request(interaction) == history
    assert request(change_path)["items"][0]["changes"] == fields

    # Roll back from the safety copy and confirm that the assistant connections were left alone.
    request(f"backups/{safety}/restore", 200, confirmation, **local)
    assert request("questions")["items"] == []
    assert len(request("oauth/connections")["items"]) == 1
    assert request("questions/tags")["items"] == []
    request(task, 404)
    request(event, 404)
    assert request("mail")["zone"] == "UTC"
    assert request("mcp-access/settings") == newer
    configure_zone(request, local, "America/Vancouver")
    assert request("mcp-access/settings", 200, {"rules": "", "askDays": 30}, method="PUT", **local)
    print("Settings backups, a new key, file transfer, restore and safety rollback passed.")
