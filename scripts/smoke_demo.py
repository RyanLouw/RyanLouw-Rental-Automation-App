"""Local-development-only HTTP smoke test; no production data or external services."""
from html.parser import HTMLParser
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
print("Demo login, ledger, statement preview and PDF generation passed.")
