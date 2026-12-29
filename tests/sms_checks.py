"""Exercise simulated text messages with the real worker and the restricted database role. Nothing leaves the host."""

import json
import re
import time
import uuid
from datetime import datetime, timedelta, timezone

from backup_checks import sql

# Fictional numbers. Simulation accepts no others.
OWNER = "+14165550142"
GUEST = "+16135550120"
PASSCODE = "246810"
CODE = r"[A-Z][0-9][A-Z][0-9][A-Z][0-9]"


def daytime_zone():
    # A zone where it is about noon now, so that quiet hours never hold a message of this check.
    ahead = 12 - datetime.now(timezone.utc).hour
    return "Etc/UTC" if ahead == 0 else f"Etc/GMT{-ahead:+d}"


def check_sms(request, local, person, assistant, invoke, disconnect):
    def change(path, data=None, *, status=200, method=None):
        return request(path, status, data, method=method, **local)

    def wait(read, done, what):
        # The worker looks every few seconds. The person can also ask for a look at once.
        for _ in range(60):
            value = read()
            if done(value):
                return value
            change("sms/run", {})
            time.sleep(0.5)
        raise SystemExit(f"Text messages: {what} did not happen.")

    def letters(thread):
        return request(f"sms/threads/{thread}")["messages"]

    # Off until an admin turns it on.
    status = request("sms")
    assert status["mode"] == "disabled" and status["phone"] is None and not status["participants"]
    proof = {"number": OWNER, "agreed": True, "noticeVersion": status["noticeVersion"]}
    change("sms/verifications", proof, status=409)
    mode = "admin/variables/ENV_SMS_MODE"
    change(mode, {"value": "on"}, status=422, method="PUT")
    change(mode, {"value": "simulation"}, method="PUT")

    line = change("admin/sms/lines", {"provider": "simulated", "label": "Sample"}, status=201)
    assignment = f"admin/sms/lines/{line}/assignment"
    change(assignment, {"userId": person}, method="PUT")
    admin = request("admin/sms")
    (row,) = admin["lines"]
    assert row["maskedNumber"].startswith("+1 ••• •••") and "+1604555" not in json.dumps(admin)
    ready = {item["code"]: item["ready"] for item in admin["checks"]}
    assert not any(ready[name] for name in ("credentials", "signing", "hostname", "line", "mode"))

    # The person proves the phone, and chooses each thing it may do.
    change("sms/verifications", {**proof, "number": "+12125550142"}, status=422)
    change("sms/verifications", {**proof, "agreed": False}, status=422)
    verification = change("sms/verifications", proof, status=201)
    zone = daytime_zone()
    check = f"sms/verifications/{verification}/check"
    assert change(check, {"code": "000000", "zone": zone}) is False
    assert change(check, {"code": PASSCODE, "zone": zone}) is True
    phone = request("sms")["phone"]
    assert phone["maskedNumber"] == "+1 ••• ••• 0142"
    assert not any(phone[name] for name in ("reminders", "commands", "forwarding", "previews"))
    names = ("version", "zone", "leadMinutes", "dayTime", "senderName", "paused")
    settings = {
        **{name: phone[name] for name in names},
        "quietFrom": "00:00",
        "quietTo": "00:00",
        "senderName": "Pat Sample",
        "noticeVersion": status["noticeVersion"],
        **dict.fromkeys(("reminders", "commands", "forwarding", "previews"), True),
    }
    change("sms/settings", settings, method="PUT")
    change("sms/settings", settings, status=409, method="PUT")

    # A reminder of a task, which the phone completes, and one of an appointment, which it snoozes.
    now = datetime.now(timezone.utc)
    soon = (now + timedelta(minutes=30)).strftime("%Y-%m-%dT%H:%M:00Z")
    later = (now + timedelta(minutes=60)).strftime("%Y-%m-%dT%H:%M:00Z")
    (task_list,) = [
        change("planning/task-lists", {"title": "Text messages"}),
    ]
    task = {
        "listId": task_list,
        "title": "Private errand",
        "description": "",
        "dueDate": now.strftime("%Y-%m-%d"),
        "completed": False,
        "reminders": [{"atUtc": (now + timedelta(seconds=1)).strftime("%Y-%m-%dT%H:%M:%SZ")}],
    }
    errand = change("planning/tasks", task)
    visit = change(
        "planning/calendar",
        {
            "id": uuid.uuid4().hex,
            "title": "Private appointment",
            "description": "",
            "zone": "America/Toronto",
            "startUtc": soon,
            "endUtc": later,
        },
    )
    texts = {}
    items = (("task", errand), ("event", visit))
    for kind, item in items:
        change(f"sms/items/{kind}/{item}/reminder", {"enabled": True}, method="PUT")
    for kind, item in items:
        path = f"sms/items/{kind}/{item}"
        found = wait(
            lambda path=path: request(path),
            lambda value: value["reminder"]["lastState"] == "delivered",
            f"the reminder of the {kind}",
        )
        (letter,) = letters(found["threads"][0]["id"])
        texts[kind] = letter["text"]
    # A title is in a reminder because this person chose previews.
    assert "Private errand" in texts["task"] and "Private appointment" in texts["event"]
    simulate = "sms/simulation/inbound"
    done = re.search(f"DONE ({CODE})", texts["task"])[1]
    snooze = re.search(f"SNOOZE ({CODE})", texts["event"])[1]
    change(simulate, {"text": f"DONE {done}"})
    find = f"planning/tasks/find/{errand}"
    wait(lambda: request(find), lambda value: value["completed"], "DONE")
    change(simulate, {"text": f"SNOOZE {snooze} 5"})
    wait(
        lambda: request(f"sms/items/event/{visit}")["reminder"],
        lambda value: value["snoozedUtc"],
        "SNOOZE",
    )
    # A code works once. The second try changes nothing and waits for the person.
    change(simulate, {"text": f"DONE {done}"})
    reviews = wait(
        lambda: request("sms/reviews")["items"], lambda value: value, "the review of a used code"
    )
    assert reviews[0]["reason"] == "used_code"
    assert change(f"sms/messages/{reviews[0]['id']}/review", {})

    # Another person, who agreed in writing.
    guest = change(
        "sms/participants", {"name": "Sam Guest", "number": GUEST, "language": "en"}, status=201
    )
    draft = {"itemKind": "event", "itemId": visit, "participantId": guest, "text": "See you there"}
    assert change("sms/preview", {**draft})["problem"] == "no_consent"
    consent = {
        "granted": True,
        "method": "form",
        "obtainedUtc": now.strftime("%Y-%m-%dT%H:%M:%SZ"),
        "evidence": "Synthetic form 12",
        "noticeVersion": status["noticeVersion"],
    }
    change(f"sms/participants/{guest}/consents", consent, status=201)
    saved = change("sms/drafts", draft)
    preview, thread = saved["preview"], saved["threadId"]
    assert preview["problem"] is None and "Private appointment" not in preview["text"]
    send = f"sms/drafts/{saved['id']}/send"
    change(send, {"approval": "wrong"}, status=409)
    change(send, {"approval": preview["approval"]})

    def text(leg, words):
        # What went out to one phone of this conversation. Each message carries its own code.
        def read():
            rows = [row for row in letters(thread) if row["direction"] == "out"]
            return [row["text"] for row in rows if row["leg"] == leg and words in row["text"]]

        return wait(read, bool, f"a message to the {leg}")[-1]

    code = re.search(f"ASK ({CODE})", text("participant", "See you there"))[1]
    change(simulate, {"text": f"ASK {code} Could we do 3 pm?", "participantId": guest})
    answer = re.search(f"REPLY ({CODE})", text("owner", "Could we do 3 pm?"))[1]
    change(simulate, {"text": f"REPLY {answer} 3 pm works."})
    code = re.search(f"CONFIRM ({CODE})", text("participant", "3 pm works."))[1]
    change(simulate, {"text": f"CONFIRM {code}", "participantId": guest})
    wait(
        lambda: request(f"sms/threads/{thread}")["thread"],
        lambda value: value["confirmedUtc"],
        "CONFIRM",
    )
    # The words of a message move no appointment.
    event = request(f"planning/calendar/{visit}")
    assert event["startUtc"].startswith(soon[:16])
    found = request("sms/threads", **{"DayByDay-Search": "3%20pm%20works"})
    assert [item["id"] for item in found["items"]] == [thread]

    # An assistant reads with its own permission, never sees a code and sends nothing without another one.
    assistant("sms:read")
    seen = json.dumps(invoke("sms_get", {"threadId": thread}))
    assert "3 pm works." in seen and code not in seen and answer not in seen
    invoke("sms_send", status=403)
    invoke("sms_draft_create", status=403)
    invoke("tasks_list", status=403)
    disconnect()

    # Nothing readable is in the tables, and no text, number or name is in the activity.
    tables = sql(
        "SELECT string_agg(relname, ',') FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace"
        " WHERE n.nspname = 'sms' AND relkind = 'r' AND relname NOT LIKE '%migrations'"
    ).split(",")
    assert len(tables) == 19, tables
    for table in tables:
        rows = sql(f"SELECT coalesce(string_agg(to_jsonb(t)::text, ' '), '') FROM sms.{table} t")
        for private in (
            "3 pm",
            "See you there",
            "Sam Guest",
            "Synthetic form",
            OWNER[2:],
            GUEST[2:],
        ):
            assert private not in rows, (table, "holds readable text")
    activity = json.dumps(request("activity?source=sms&limit=100"))
    assert "sms_reply" in activity
    for private in ("3 pm", "See you there", "Sam Guest", code, answer, "0142", "0120"):
        assert private not in activity

    # STOP counts at once and for good. START brings nothing back by itself.
    change(simulate, {"text": "STOP", "participantId": guest})
    assert change("sms/preview", {"threadId": thread, "text": "Hello"})["problem"] == "opted_out"
    (person_row,) = request("sms")["participants"]
    assert person_row["suppressed"]

    # Leave no phone, person or number behind, and stop.
    change(f"sms/participants/{guest}", method="DELETE")
    change("sms/phone", method="DELETE")
    status = request("sms")
    assert status["phone"] is None and not status["participants"]
    change("admin/sms/maintenance", {})
    change(assignment, method="DELETE")
    change(mode, method="DELETE")
    assert request("sms")["mode"] == "disabled"
    assert int(sql("SELECT count(*) FROM sms.suppressions WHERE lifted_utc IS NULL")) == 1
