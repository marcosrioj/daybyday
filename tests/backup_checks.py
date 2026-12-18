"""Exercise the local Settings backup workflow against a disposable database."""

import json
import os
import subprocess
import uuid


def check_rollback(request, restore, confirmation, local, interaction, history, root):
    # Fail at the last insert after all six tables have been cleared in the transaction.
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
        path = "questions/" + request("questions", 201, note, **local)
        assert request(path + "?version=1", method="DELETE", log_warning=True, **local)
        request(path, 404)
    finally:
        permissions("GRANT INSERT ON security.activity TO dayapp")
    assert request("questions")["items"] == []
    assert request(interaction) == history
    assert any(not row["paused"] for row in request("automation/routines"))


def check_backups(request, local, bearer, interaction, root):
    # Every run starts with a clean question collection, including after the two-schema upgrade.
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
    links = request("questions/tags")
    history = request(interaction)
    routine = request("automation/routines")[0]
    schedule = "automation/routines/" + routine["id"]
    request(schedule, 200, {**routine, "paused": False}, method="PUT", **local)
    change = request("activity?source=web&action=routine_update&changesOnly=true")[0]
    change_path = "activity?interactionId=" + change["id"]
    fields = request(change_path)[0]["changes"]
    assert fields and change["hasChanges"]

    request("backups", 401, **bearer)
    request("backups", 401, method="POST", **bearer)
    request("backups", 403, method="POST")
    original = str(uuid.UUID(request("backups", 201, method="POST", **local)))
    download = f"backups/{original}/download"
    request(download, 401, **bearer)
    request(download, 403, **{"Sec-Fetch-Site": "cross-site"})
    archive = request(download, download=True)
    payload = json.loads(archive)
    assert payload["format"] == "daybyday"
    entry = next(row for row in payload["data"]["activity"] if row["id"] == change["id"])
    assert json.loads(entry["changesJson"]) == fields
    assert b"Friday afternoon" in archive
    assert b"password=old-fixture" not in archive and b"password=new-fixture" not in archive
    page = request("backups?limit=1")
    saved = page["items"][0]
    assert saved["id"] == original and saved["source"] == "manual"
    assert saved["questions"] == 2 and saved["tags"] == 2
    assert saved["activity"] >= len(history) and saved["routines"] >= 1
    assert saved["sizeBytes"] == len(archive)

    # Reject malformed or changed archives without saving them or touching the database.
    request("backups/upload", 403, archive)
    request("backups/upload", 401, archive, **bearer)
    for invalid in (b"PGDMP", b"{}", archive.replace(b"Friday afternoon", b"Sunday afternoon")):
        request("backups/upload", 422, invalid, **local)
    assert request("backups?limit=1") == page
    for path in (first, second):
        assert request(path + "?version=1", method="DELETE", **local)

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

    check_rollback(request, restore, confirmation, local, interaction, history, root)
    safety = str(uuid.UUID(request(restore, 200, confirmation, **local)))
    assert safety not in (uploaded, original)
    before_restore = request("backups?limit=1")["items"][0]
    assert before_restore["id"] == safety and before_restore["source"] == "safety"
    assert before_restore["questions"] == 0 and before_restore["tags"] == 0
    assert [request(first), request(second)] == expected
    assert request("questions/tags") == links
    assert request(interaction) == history
    assert request(change_path)[0]["changes"] == fields
    assert all(item["paused"] for item in request("automation/routines"))

    # Roll back from the safety copy and confirm machine credentials were left alone.
    request(f"backups/{safety}/restore", 200, confirmation, **local)
    assert request("questions", **bearer)["items"] == []
    assert request("questions/tags")["items"] == []
    print("Settings backups, file transfer, confirmed restore and safety rollback passed.")
