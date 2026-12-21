"""Exercise the local Settings backup workflow against a disposable database."""

import hashlib
import json
import os
import subprocess
import uuid

MAIL = {"topic": None, "subscription": None, "serviceAccount": None, "triageEnabled": False}
PROJECT = "p" * 30
RESOURCE = "r" * 255
LONG_NAMES = {
    **MAIL,
    "topic": f"projects/{PROJECT}/topics/{RESOURCE}",
    "subscription": f"projects/{PROJECT}/subscriptions/{RESOURCE}",
}


def configure_zone(request, local, zone, mail=MAIL):
    assert request(
        "mail/settings", 200, {**mail, "taskListId": None, "zone": zone}, method="PUT", **local
    )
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


def check_settings_recovery(request, local, root, archive, restore, confirmation):
    # A well-formed archive with an unsupported model name fails after writing Mail.
    # Keep the serializer's exact bytes for all other fields in this synthetic fixture.
    header, data = archive[:-1].split(b'"data":', 1)
    data = data.replace(b'"chatGptModel":null', b'"chatGptModel":"bad model"', 1)
    digest = hashlib.sha256(data).hexdigest().upper().encode()
    header = header.replace(json.loads(archive)["sha256"].encode(), digest)
    invalid = request("backups/upload", 201, header + b'"data":' + data + b"}", **local)
    request(f"backups/{invalid}/restore", 422, confirmation, **local)
    assert request("mail")["zone"] == "UTC"
    assert request("questions")["items"] == []

    for directory, name in (("google", "gmail.json"), ("openai", "openai.json")):
        folder = root / directory
        if os.environ.get(f"DAY_{directory.upper()}_DIR") != str(folder) or folder.is_symlink():
            raise SystemExit("Expected a disposable settings directory.")
        path = folder / name
        previous = folder / (name + ".fixture")
        if path.exists():
            path.rename(previous)
        try:
            with path.open("xb") as file:
                file.write(b"{")
            path.chmod(0o600)
            request("backups", 503, method="POST", **local)
            request(restore, 503, confirmation, **local)
            assert request("questions")["items"] == []
            safety = request("backups?limit=1")["items"][0]
            assert safety["source"] == "safety" and not safety["hasSettings"]
            copy = json.loads(request(f"backups/{safety['id']}/download", download=True))
            assert copy["version"] == 4 and copy["data"]["settings"] is None
            # Records can still be restored without replacing the unreadable file.
            request(f"backups/{safety['id']}/restore", 200, confirmation, **local)
            assert path.read_bytes() == b"{"
        finally:
            path.unlink(missing_ok=True)
            if previous.exists():
                previous.rename(path)
        assert request("mail")["zone"] == "UTC"


def check_backups(request, local, bearer, interaction, root):
    # Every run starts with a clean question collection, including after the upgrade.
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
    task = "planning/google-tasks/" + request(
        "planning/google-tasks",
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

    # Archives carry records, planning data and the mail and OpenAI settings, never credentials.
    configure_zone(request, local, "America/Toronto", LONG_NAMES)

    request("backups", 401, **bearer)
    request("backups", 401, method="POST", **bearer)
    request("backups", 403, method="POST")
    original = str(uuid.UUID(request("backups", 201, method="POST", **local)))
    download = f"backups/{original}/download"
    request(download, 401, **bearer)
    request(download, 403, **{"Sec-Fetch-Site": "cross-site"})
    archive = request(download, download=True)
    payload = json.loads(archive)
    assert payload["format"] == "daybyday" and payload["version"] == 4
    planning = payload["data"]["planning"]
    assert [row["title"] for row in planning["tasks"]] == ["Pack the van"]
    assert [row["title"] for row in planning["events"]] == ["Synthetic review"]
    assert len(planning["taskLists"]) == 1 and len(planning["calendars"]) == 1
    assert len(planning["versions"]) >= 2 and len(payload["data"]["questionVersions"]) >= 2
    settings = payload["data"]["settings"]
    assert settings["mail"] == {**LONG_NAMES, "taskListId": None, "zone": "America/Toronto"}
    assert settings["openAi"]["provider"] == "chatgpt"
    entry = next(row for row in payload["data"]["activity"] if row["id"] == change["id"])
    assert json.loads(entry["changesJson"]) == fields
    assert b"Friday afternoon" in archive
    # The activity log redacts secret-looking values. Record history keeps the previous content so that an undo can
    # restore it, which makes the archive as private as the records themselves.
    activity = json.dumps(payload["data"]["activity"]).encode()
    assert b"password=old-fixture" not in activity and b"password=new-fixture" not in activity
    page = request("backups?limit=1")
    saved = page["items"][0]
    assert saved["id"] == original and saved["source"] == "manual" and saved["hasSettings"]
    assert saved["questions"] == 2 and saved["tags"] == 2
    assert saved["activity"] >= history["total"]
    for retired in ("routines", "runs"):
        assert retired not in saved and retired not in payload["data"]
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
    check_rollback(request, restore, confirmation, local, interaction, history, root)
    check_settings_recovery(request, local, root, archive, restore, confirmation)
    safety = str(uuid.UUID(request(restore, 200, confirmation, **local)))
    mail = request("mail")
    assert mail["zone"] == "America/Toronto"
    assert (
        mail["topic"] == LONG_NAMES["topic"] and mail["subscription"] == LONG_NAMES["subscription"]
    )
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

    # Roll back from the safety copy and confirm machine credentials were left alone.
    request(f"backups/{safety}/restore", 200, confirmation, **local)
    assert request("questions", **bearer)["items"] == []
    assert request("questions/tags")["items"] == []
    request(task, 404)
    request(event, 404)
    assert request("mail")["zone"] == "UTC"
    configure_zone(request, local, "America/Vancouver")
    print("Settings backups, file transfer, confirmed restore and safety rollback passed.")
