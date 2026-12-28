"""Local-development-only HTTP smoke test; no production data or external services."""
from html.parser import HTMLParser
import json
from urllib.error import HTTPError
from http.cookiejar import CookieJar
from urllib.parse import urlencode
from urllib.request import build_opener, HTTPCookieProcessor, Request
from datetime import datetime, timezone

BASE = "http://127.0.0.1:5178"
client = build_opener(HTTPCookieProcessor(CookieJar()))


class FormToken(HTMLParser):
    token = None

    def handle_starttag(self, tag, attrs):
        values = dict(attrs)
        if tag == "input" and values.get("name") == "__RequestVerificationToken":
            self.token = values.get("value")


def get(path):
    with client.open(BASE + path, timeout=20) as response:
        return response.read()


login = FormToken()
login.feed(get("/Account/Login").decode())
assert login.token, "Expected login antiforgery token"
body = urlencode({
    "Email": "demo@rental.local",
    "Password": "DemoRental!2027",
    "__RequestVerificationToken": login.token,
}).encode()
with client.open(Request(BASE + "/Account/Login", data=body), timeout=20) as response:
    ledger = response.read().decode()
assert "Demo Tenant A" in ledger and "Tenant ledger" in ledger, "Login or ledger failed"

# Fresh CI database uses the current UTC month when seeding.
month = datetime.now(timezone.utc).strftime("%Y-%m")
statement = get(f"/Statements/Index?leaseId=1&month={month}").decode()
assert "Balance brought forward" in statement and "Interest preview" in statement

pdf = get(f"/Statements/Download?leaseId=1&month={month}")
assert pdf.startswith(b"%PDF-") and len(pdf) > 1000, "Expected a generated PDF"
assert get("/Logo.jpg").startswith(b"\xff\xd8"), "Original JPEG logo missing"
assert b"/Subtype /Image" in pdf, "Statement PDF did not embed an image"
token = FormToken()
token.feed(ledger)
assert token.token, "Ledger save token missing"

def save(changes, reason="Smoke test tenant ledger"):
    payload = json.dumps({"leaseId": 1, "reason": reason, "changes": changes}).encode()
    request = Request(BASE + "/Ledger/Save", data=payload, headers={
        "Content-Type": "application/json", "RequestVerificationToken": token.token
    })
    try:
        with client.open(request, timeout=20) as response:
            return response.status, json.load(response)
    except HTTPError as error:
        return error.code, json.load(error)

date = month + "-20"
def add(entry_type, description, amount):
    return {"action": 1, "id": None, "version": 0, "date": date,
            "entryType": entry_type, "description": description, "amount": amount, "reference": "SMOKE-REF"}

status, result = save([add("Payment", "Smoke manual payment", 125), add("Service", "Smoke water adjustment", 25)])
assert status == 200 and result["saved"] == 2, result
payment = next(x for x in result["entries"] if x["description"] == "Smoke manual payment")
service = next(x for x in result["entries"] if x["description"] == "Smoke water adjustment")
assert payment["amount"] == -125 and service["amount"] == 25
updated_statement = get(f"/Statements/Index?leaseId=1&month={month}").decode()
assert "Smoke manual payment" in updated_statement and "Smoke water adjustment" in updated_statement
edit = {"action": 2, "id": service["id"], "version": service["version"], "date": date,
        "entryType": "Service", "description": "Smoke corrected water", "amount": 30, "reference": "SMOKE-REF"}
delete = {"action": 3, "id": payment["id"], "version": payment["version"], "date": date,
          "entryType": "Payment", "description": "", "amount": 0}
status, result = save([edit, delete], "Smoke correction and deletion")
assert status == 200 and result["saved"] == 2, result
assert not any(x["id"] == payment["id"] for x in result["entries"]), "Soft-deleted payment still displayed"
assert any(x["id"] == service["id"] and x["amount"] == 30 for x in result["entries"])
status, _ = save([edit], "Stale edit")
assert status == 409, "Stale edit should be rejected"
updated_ledger = get("/Ledger?leaseId=1").decode()
assert "Smoke correction and deletion" in updated_ledger and "Smoke test tenant ledger" in updated_ledger, "Audit missing"
updated_statement = get(f"/Statements/Index?leaseId=1&month={month}").decode()
assert "Smoke corrected water" in updated_statement and "Smoke manual payment" not in updated_statement
print("Demo login, editable ledger, atomic batch, soft deletion, concurrency, audit, statement preview and branded PDF passed.")
