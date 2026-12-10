"""Smoke test a newly created, disposable 24seven Docker container only."""
import json
import urllib.request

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
