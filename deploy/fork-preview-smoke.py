"""Smoke test a newly created, disposable 24seven Docker container only."""
import json
import urllib.request
import urllib.error

BASE = "http://127.0.0.1:18080"
token = None

def request(path, method="GET", body=None, raw=None):
    headers = {"Accept": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    data = None
    if body is not None:
        data = json.dumps(body).encode()
        headers["Content-Type"] = "application/json"
    elif raw is not None:
        data = raw.encode()
        headers["Content-Type"] = "text/calendar"
    req = urllib.request.Request(BASE + path, data=data, headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=30) as resp:
        payload = resp.read()
        return json.loads(payload) if payload else None

account = {"email": "preview@example.test", "password": "Preview-only-ci-123456!"}
request("/api/auth/register", "POST", account)
session = request("/api/auth/login", "POST", account)
token = session["accessToken"]
assert any(c["name"] == "Pessoal" and c["accessRole"] == "owner" for c in request("/api/calendars")), "Portuguese default calendar missing"
calendar = request("/api/calendars", "POST", {"name": "Outlook smoke test"})
calendar_id = calendar["id"]
assert calendar.get("accessRole") == "owner"
path = f"/api/calendars/{calendar_id}/outlook?folderKey=" + "A" * 64

def ics(title):
    return "\r\n".join([
        "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//24seven//CI//EN",
        "BEGIN:VEVENT", "UID:preview-smoke@test", "DTSTART:20261210T100000Z",
        "DTEND:20261210T110000Z", "SUMMARY:" + title, "END:VEVENT", "END:VCALENDAR", "",
    ])

def sync(title, preview):
    return request(path + "&preview=" + str(preview).lower(), "POST", raw=ics(title))

assert sync("Initial", True)["created"] == 1
assert sync("Initial", False)["created"] == 1
assert sync("Updated", False)["updated"] == 1
assert sync("Updated", False)["unchanged"] == 1
events = request("/api/events?from=2026-12-09T00%3A00%3A00Z&to=2026-12-12T00%3A00%3A00Z")
matching = [e for e in events if e["calendarId"] == calendar_id]
assert len(matching) == 1 and matching[0]["title"] == "Updated"
assert matching[0]["outlookManaged"] is True
print("Disposable SQLite container: authentication, calendar creation, preview and idempotent Outlook upsert passed.")

# Shared calendars are tested through the real HTTP endpoints, not just EF service tests.
owner_token = token
second = {"email": "preview-reader@example.test", "password": "Preview-only-ci-Reader-123456!"}
request("/api/auth/register", "POST", second)
users = request("/api/admin/users")
recipient_id = next(u["id"] for u in users if u["email"] == second["email"])
request(f"/api/admin/users/{recipient_id}/activate", "POST")
reader_token = request("/api/auth/login", "POST", second)["accessToken"]
private = request("/api/calendars", "POST", {"name": "Private smoke test"})
private_id = private["id"]
event = request("/api/events", "POST", {"calendarId": private_id, "title": "Private smoke",
    "start": "2026-12-10T12:00:00Z", "end": "2026-12-10T13:00:00Z", "allDay": False})
shares = f"/api/calendars/{calendar_id}/shares"
event_path = f"/api/events/{matching[0]['id']}"
range_path = "/api/events?from=2026-12-09T00%3A00%3A00Z&to=2026-12-12T00%3A00%3A00Z"
def denied(path, method="GET", body=None):
    try:
        request(path, method, body)
    except urllib.error.HTTPError as error:
        assert error.code in (400, 403, 404), (path, error.code)
        return
    raise AssertionError(f"Access unexpectedly allowed: {method} {path}")

token = reader_token
denied(event_path)
token = owner_token
request(shares, "PUT", {"email": second["email"], "canEdit": False})
token = reader_token
assert any(c["id"] == calendar_id and c["accessRole"] == "reader" for c in request("/api/calendars"))
assert all(c["id"] != private_id for c in request("/api/calendars"))
assert any(e["id"] == matching[0]["id"] for e in request(range_path))
assert all(e["id"] != event["id"] for e in request(range_path))
draft = {"calendarId": calendar_id, "title": "Editor smoke", "start": "2026-12-10T14:00:00Z",
    "end": "2026-12-10T15:00:00Z", "allDay": False}
denied("/api/events", "POST", draft)
denied(shares)
token = owner_token
request(shares, "PUT", {"email": second["email"], "canEdit": True})
token = reader_token
assert any(c["id"] == calendar_id and c["accessRole"] == "editor" for c in request("/api/calendars"))
created = request("/api/events", "POST", draft)
assert created["calendarId"] == calendar_id
denied(f"/api/events/{created['id']}", "PUT", {**draft, "calendarId": private_id})
token = owner_token
assert request(f"/api/events/{created['id']}")["title"] == "Editor smoke"
request(shares + "/" + recipient_id, "DELETE")
token = reader_token
denied(event_path)
denied(f"/api/events/{created['id']}")
denied("/api/events", "POST", draft)
assert all(c["id"] != calendar_id for c in request("/api/calendars"))
token = owner_token
assert request(f"/api/events/{created['id']}")["title"] == "Editor smoke"
print("Disposable SQLite container: two accounts, private isolation, reader/editor access and revocation passed.")
