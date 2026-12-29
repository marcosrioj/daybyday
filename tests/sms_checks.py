"""Exercise simulated text messages with the real worker and the restricted database role. Nothing leaves the host."""

import json
import time
import uuid
from datetime import datetime, timedelta, timezone

from backup_checks import sql

# Fictional numbers. Simulation accepts no others.
OWNER = "+14165550142"
GUEST = "+16135550120"
STRANGER = "+16045550133"
VISITOR = "+17785550121"
PASSCODE = "246810"


def daytime_zone():
    # A zone where it is about noon now, so that quiet hours never hold a message of this check.
    ahead = 12 - datetime.now(timezone.utc).hour
    return "Etc/UTC" if ahead == 0 else f"Etc/GMT{-ahead:+d}"


def check_sms(request, local, person, assistant, invoke, disconnect):
    def change(path, data=None, *, status=200, method=None):
        return request(path, status, data, method=method, **local)

    def wait(read, done, what):
        # The worker looks every few seconds. The person can also ask for a look at once. One look a second leaves room for
        # the other checks in the 600 requests that a person has in a minute.
        for _ in range(40):
            value = read()
            if done(value):
                return value
            change("sms/run", {})
            time.sleep(1)
        raise SystemExit(f"Text messages: {what} did not happen.")

    def letters(thread):
        return request(f"sms/threads/{thread}")["messages"]

    def about(kind, item):
        # The conversations of one task or event, also those that the person linked to it.
        return request(f"sms/threads?itemKind={kind}&itemId={item}")["items"]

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
    names = ("version", "zone", "leadMinutes", "dayTime", "senderName")
    names += ("reading", "sorting", "paused")
    assert phone["reading"] is False and phone["sorting"] is False
    settings = {
        **{name: phone[name] for name in names},
        "quietFrom": "00:00",
        "quietTo": "00:00",
        "senderName": "Pat Sample",
        "noticeVersion": status["noticeVersion"],
        "responsibility": False,
        **dict.fromkeys(("reminders", "commands", "forwarding", "previews"), True),
    }
    # Other people read the first and last name of the person, so one word is not enough.
    change("sms/settings", {**settings, "senderName": "Pat"}, status=422, method="PUT")
    # OpenAI adds nothing from a text that it may not read.
    change("sms/settings", {**settings, "sorting": True}, status=422, method="PUT")
    change("sms/settings", settings, method="PUT")
    change("sms/settings", settings, status=409, method="PUT")

    # A reminder of a task, which the phone completes, and one of an appointment, which it snoozes.
    # The task is due in a moment, but not before the reminder is asked for: what is already over is not announced.
    now = datetime.now(timezone.utc)
    due = (now + timedelta(seconds=4)).strftime("%Y-%m-%dT%H:%M:%SZ")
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
        "reminders": [{"atUtc": due}],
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
        wait(
            lambda path=path: request(path),
            lambda value: value["reminder"]["lastState"] == "delivered",
            f"the reminder of the {kind}",
        )
        (own,) = about(kind, item)
        (letter,) = letters(own["id"])
        texts[kind] = letter["text"]
    # A title is in a reminder because this person chose previews.
    assert "Private errand" in texts["task"] and "Private appointment" in texts["event"]
    assert "Reply DONE, or SNOOZE 30." in texts["task"] and "DONE" not in texts["event"]
    simulate = "sms/simulation/inbound"
    # Two reminders arrived together. Only one of them offers DONE, and afterwards only the other one is left.
    change(simulate, {"text": "DONE"})
    find = f"planning/tasks/find/{errand}"
    wait(lambda: request(find), lambda value: value["completed"], "DONE")
    change(simulate, {"text": "Snooze 5"})
    wait(
        lambda: request(f"sms/items/event/{visit}")["reminder"],
        lambda value: value["snoozedUtc"],
        "SNOOZE",
    )

    def reason(words):
        # Why a text of the person did nothing. The phone is told, and the text waits until the person looked at it.
        change(simulate, {"text": words})
        found = wait(lambda: request("sms/reviews")["items"], bool, f"the review of {words!r}")
        assert [row["text"] for row in found] == [words]
        assert change(f"sms/messages/{found[0]['id']}/review", {})
        assert request("sms/reviews")["items"] == []
        return found[0]["reason"]

    # Nobody wrote to this person, and DayByDay does not guess what else the words can mean.
    assert reason("What is next?") == "unclear"

    # Another person. Nobody is registered first: the number joins the list with the first draft to it.
    draft = {"itemKind": "event", "itemId": visit, "text": "See you there"}
    saved = change("sms/drafts", {**draft, "number": GUEST, "name": "Sam Guest"})
    guest, thread = saved["participantId"], saved["threadId"]
    assert saved["preview"]["problem"] == "no_consent"
    # They agree in writing, which turns the message into an invitation to the appointment.
    consent = {
        "granted": True,
        "method": "form",
        "obtainedUtc": now.strftime("%Y-%m-%dT%H:%M:%SZ"),
        "evidence": "Synthetic form 12",
        "noticeVersion": status["noticeVersion"],
    }
    change(f"sms/participants/{guest}/consents", consent, status=201)
    preview = request(f"sms/drafts/{saved['id']}")["preview"]
    assert preview["problem"] is None and "Private appointment" not in preview["text"]
    assert preview["text"].startswith("Pat Sample: ") and "DayByDay" not in preview["text"]
    send = f"sms/drafts/{saved['id']}/send"
    change(send, {"approval": "wrong"}, status=409)
    change(send, {"approval": preview["approval"]})

    def text(leg, words, thread=thread):
        # What arrived at one phone of this conversation. Nobody can answer a message before that.
        def read():
            rows = [row for row in letters(thread) if row["state"] == "delivered"]
            return [row["text"] for row in rows if row["leg"] == leg and words in row["text"]]

        return wait(read, bool, f"a message to the {leg}")[-1]

    # Both phones just write. The first message to a phone says how to stop, and no other one does.
    assert "Reply CONFIRM" in text("participant", "See you there") and "STOP" in preview["text"]
    change(simulate, {"text": "Could we do 3 pm?", "participantId": guest})
    assert "Reply with your answer" in text("owner", "Could we do 3 pm?")
    # Someone who counts on OpenAI also writes to DayByDay itself. Without it, as on this host, no text goes to a person.
    reading = {**settings, "reading": True, "sorting": True}
    reading["version"] = request("sms")["phone"]["version"]
    change("sms/settings", reading, method="PUT")
    assert reason("tell Sam 3 pm works") == "openai_key_required"
    settings["version"] = request("sms")["phone"]["version"]
    change("sms/settings", settings, method="PUT")
    change(simulate, {"text": "3 pm works."})
    assert text("participant", "3 pm works.") == "Pat Sample: 3 pm works."
    change(simulate, {"text": "CONFIRM", "participantId": guest})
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

    # The conversation is about the errand too, and both records lead to it. A link sends nothing.
    link = f"sms/threads/{thread}/items/task/{errand}"
    before = len(letters(thread))
    assert change(link, {"linked": True}, method="PUT") and change(
        link, {"linked": True}, method="PUT"
    )
    for kind, item in items:
        (row,) = [row for row in about(kind, item) if row["id"] == thread]
        assert row["title"] == "Private appointment"
        assert [entry["title"] for entry in row["links"]] == ["Private errand"]
    saved = change(
        "sms/drafts",
        {"itemKind": "task", "itemId": errand, "text": "And the errand?", "participantId": guest},
    )
    assert saved["threadId"] == thread and saved["preview"]["text"] == "Pat Sample: And the errand?"
    change(f"sms/drafts/{saved['id']}", method="DELETE")
    assert len(letters(thread)) == before
    first = f"sms/threads/{thread}/items/event/{visit}"
    change(first, {"linked": False}, status=409, method="PUT")
    change(
        f"sms/threads/{own['id']}/items/task/{errand}", {"linked": True}, status=409, method="PUT"
    )
    # An assistant takes the link away with the permission to write, and not with the one to read.
    call = {"threadId": thread, "itemKind": "task", "itemId": errand, "linked": False}
    call["detail"] = "The user asked for it."
    assistant("sms:read")
    invoke("sms_link", call, status=403)
    disconnect()
    assistant("sms:write")
    assert not invoke("sms_link", call).get("isError")
    disconnect()
    assert thread not in [row["id"] for row in about("task", errand)]
    change(link, {"linked": True}, method="PUT")

    # A number and nothing more, which an assistant found for the person. It writes the draft, and only the person can
    # answer for texting it: once, on their own page and for every number.
    draft = {"itemKind": "event", "itemId": visit, "text": "Is the job still open?"}
    call = {
        "draft": {**draft, "number": STRANGER},
        "detail": "The user asked about the job.",
        "idempotencyKey": "job-1",
    }
    assistant("sms:write")
    asking = invoke("sms_draft_create", call)["structuredContent"]
    disconnect()
    assert STRANGER[2:] not in json.dumps(asking) and asking["preview"]["problem"] == "no_consent"
    stranger, asked = asking["participantId"], asking["threadId"]
    draft["participantId"] = stranger
    accepted = {**settings, "responsibility": True, "version": request("sms")["phone"]["version"]}
    change("sms/settings", {**accepted, "noticeVersion": "2026-01-01"}, status=409, method="PUT")
    change("sms/settings", accepted, method="PUT")
    status = request("sms")
    (found,) = [row for row in status["participants"] if row["id"] == stranger]
    assert status["phone"]["responsibleSinceUtc"] and found["name"] == ""
    assert found["responsible"] and not found["consented"]
    assert request(f"sms/participants/{stranger}/consents") == []
    assert int(sql("SELECT count(*) FROM sms.consents WHERE purpose = 'responsibility'")) == 1
    assert change("sms/preview", {**draft, "text": ""})["problem"] == "no_text"
    # What the person was shown before goes out as it was. The assistant that sends it needs another permission.
    call = {"draftId": asking["id"], "detail": "The user agreed.", "idempotencyKey": "job-2"}
    assistant("sms:send")
    refused = invoke("sms_send", {**call, "approval": "0" * 32})
    assert refused["isError"] and "APPROVAL_REQUIRED" in json.dumps(refused)
    call["idempotencyKey"] = "job-3"
    sent = invoke("sms_send", {**call, "approval": asking["preview"]["approval"]})
    disconnect()
    assert sent["structuredContent"]["threadId"] == asked
    first = text("participant", "Is the job still open?", asked)
    assert first == "Pat Sample: Is the job still open? Reply STOP to opt out."
    # The same number is the same person, also when the person types it on the page.
    typed = {"itemKind": "event", "itemId": visit, "number": STRANGER, "text": "Just asking again."}
    saved = change("sms/drafts", typed)
    assert (saved["participantId"], saved["threadId"]) == (stranger, asked)
    assert saved["preview"]["text"] == "Pat Sample: Just asking again."
    change(f"sms/drafts/{saved['id']}/send", {"approval": saved["preview"]["approval"]})
    text("participant", "Just asking again.", asked)
    # Two messages without an answer are enough. The answer opens the conversation again.
    more = {"threadId": asked, "text": "One more thing"}
    assert change("sms/preview", more)["problem"] == "unanswered"
    change(simulate, {"text": "It is. When can you come?", "participantId": stranger})
    text("owner", "When can you come?", asked)
    assert change("sms/preview", more)["problem"] is None

    # Anybody can write to the number. It shows as about nothing, and rings the phone of nobody.
    def free():
        return [row for row in request("sms/threads")["items"] if row["itemId"] is None]

    code = "Your sign-in code is 481516"
    for words in ("Are you open today?", code):
        change(simulate, {"text": words, "number": VISITOR})
    (wrote,) = wait(free, lambda rows: rows and rows[0]["unread"] == 2, "a text of somebody new")
    visitor = wrote["participantId"]
    assert wrote["participant"] == "+1 778-555-0121" and not wrote["needsReview"]
    assert [row["leg"] for row in letters(wrote["id"])] == ["participant"] * 2
    # The person may answer. It needs neither a consent nor the responsibility for texting strangers.
    answer = {"text": "Until six."}
    preview = change("sms/preview", {**answer, "threadId": wrote["id"]})
    assert preview["problem"] is None
    change(f"sms/threads/{wrote['id']}/reply", {**answer, "approval": preview["approval"]})
    text("participant", "Until six.", wrote["id"])
    # Whoever is blocked reaches nobody, and is not told.
    block = f"sms/participants/{visitor}/block"
    change(block, {"blocked": True})
    change(simulate, {"text": "Hello?", "number": VISITOR})
    change(block, {"blocked": False})
    change(simulate, {"text": "Hello again", "number": VISITOR})
    rows = wait(free, lambda rows: len(rows) == 2, "a text after the block")
    assert [row["lastText"] for row in rows] == ["Hello again", preview["text"]]

    # An assistant reads with its own permission and sends nothing without another one.
    assistant("sms:read")
    assert "3 pm works." in json.dumps(invoke("sms_get", {"threadId": thread}))
    # It gets no whole number and no code of somebody else.
    seen = json.dumps(invoke("sms_get", {"threadId": wrote["id"]}))
    assert "Are you open today?" in seen
    assert not any(private in seen for private in ("481516", "778-555", VISITOR[2:]))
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
            "Pat Sample",
            "Is the job still open",
            "What is next",
            "Are you open",
            "481516",
            OWNER[2:],
            GUEST[2:],
            STRANGER[2:],
            VISITOR[2:],
        ):
            assert private not in rows, (table, "holds readable text")
    recorded = [request(f"activity?source={name}&limit=100") for name in ("sms", "mcp")]
    activity = json.dumps(recorded, ensure_ascii=False)
    assert all(action in activity for action in ("sms_reply", "sms_draft_create", "sms_link"))
    for private in (
        "3 pm",
        "See you there",
        "Sam Guest",
        "Is the job still open",
        "What is next",
        "Are you open",
        "•••",
        OWNER[2:],
        GUEST[2:],
        STRANGER[2:],
        VISITOR[2:],
    ):
        assert private not in activity
    change(f"sms/participants/{visitor}", method="DELETE")

    # STOP counts at once and for good. START brings nothing back by itself, and nobody answers for a person who said no.
    change(simulate, {"text": "STOP", "participantId": guest})
    change(simulate, {"text": "Stop texting me", "participantId": stranger})
    for closed in (thread, asked):
        hello = {"threadId": closed, "text": "Hello"}
        assert change("sms/preview", hello)["problem"] == "opted_out"
    assert all(row["suppressed"] for row in request("sms")["participants"])
    change(simulate, {"text": "START", "participantId": stranger})
    assert change("sms/preview", {"threadId": asked, "text": "Hello"})["problem"] == "declined"
    change(simulate, {"text": "STOP", "participantId": stranger})

    # Leave no phone, person or number behind, and stop.
    change(f"sms/participants/{guest}", method="DELETE")
    change(f"sms/participants/{stranger}", method="DELETE")
    change("sms/phone", method="DELETE")
    status = request("sms")
    assert status["phone"] is None and not status["participants"]
    change("admin/sms/maintenance", {})
    change(assignment, method="DELETE")
    change(mode, method="DELETE")
    assert request("sms")["mode"] == "disabled"
    assert int(sql("SELECT count(*) FROM sms.suppressions WHERE lifted_utc IS NULL")) == 2
