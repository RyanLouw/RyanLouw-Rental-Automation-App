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
    dashboard = response.read().decode()
assert "Demo Tenant A" in dashboard and "Rental Dashboard" in dashboard, "Login or dashboard failed"
assert "Administration" in get("/Admin").decode()
ledger = get("/Admin/Ledger?leaseId=1").decode()
assert "Tenant ledger" in ledger and "Demo Tenant A" in ledger
assert 'data-save-url="/Admin/Ledger/Save"' in ledger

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
    request = Request(BASE + "/Admin/Ledger/Save", data=payload, headers={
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
updated_ledger = get("/Admin/Ledger?leaseId=1").decode()
assert "Smoke correction and deletion" in updated_ledger and "Smoke test tenant ledger" in updated_ledger, "Audit missing"
updated_statement = get(f"/Statements/Index?leaseId=1&month={month}").decode()
assert "Smoke corrected water" in updated_statement and "Smoke manual payment" not in updated_statement
print("Demo login, editable ledger, atomic batch, soft deletion, concurrency, audit, statement preview and branded PDF passed.")

# Test the monthly dashboard capture workflow and the full admin lifecycle.
def post(path, page, fields):
    parser = FormToken()
    parser.feed(page)
    assert parser.token, path
    payload = urlencode({**fields, "__RequestVerificationToken": parser.token}).encode()
    with client.open(Request(BASE + path, data=payload), timeout=20) as response:
        return response.read().decode()

capture = get(f"/Home/Capture?leaseId=1&month={month}&type=Payment").decode()
home = post("/Home/Capture", capture, {"LeaseId": 1, "Month": month, "EntryType": "Payment",
    "Date": date, "Description": "Dashboard capture payment", "Amount": 50, "Reference": "ALT-REF",
    "Reason": "Dashboard capture audit"})
assert "Rental Dashboard" in home and "Dashboard capture payment" in home
assert "Dashboard capture audit" in get("/Admin/Ledger?leaseId=1").decode()

class Fields(HTMLParser):
    def __init__(self, page):
        super().__init__()
        self.values = {}
        self.feed(page)
    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == "input" and attrs.get("type") == "hidden":
            self.values.setdefault(attrs.get("name"), attrs.get("value"))

def identity(page):
    fields = Fields(page).values
    assert int(fields["Id"]) > 0, fields
    return {"Id": fields["Id"], "Version": fields["Version"]}

props = get("/Admin/Properties").decode()
props = post("/Admin/Properties/Save", props, {"Name":"Smoke property","AddressLine1":"Demo street","Reason":"Smoke create property"})
assert "Property saved." in props and "Smoke property" in props
prop = identity(props)
props = post("/Admin/Properties/Save", props, {**prop,"Name":"Smoke property updated","Reason":"Smoke update property"})
assert "Property saved." in props and "Smoke property updated" in props
prop = identity(props)

tenants = get("/Admin/Tenants").decode()
tenants = post("/Admin/Tenants/Save", tenants, {"FullName":"Smoke tenant","Email":"smoke@example.invalid","DepositHeld":"100","Reason":"Smoke create tenant"})
assert "Tenant saved." in tenants and "Smoke tenant" in tenants
tenant = identity(tenants)
contracts = get("/Admin/Leases").decode()
lease_fields = {"PropertyId":prop["Id"],"TenantId":tenant["Id"],"StartDate":"2020-01-01","EndDate":"2020-12-31","MonthlyRent":"5000","Reason":"Smoke start lease"}
contract = post("/Admin/Leases/Start", contracts, lease_fields)
assert "Lease started." in contract and "Rent rate history" in contract
lease = identity(contract)
overlap = post("/Admin/Leases/Start", contracts, lease_fields)
assert "already has a lease covering those dates" in overlap
contract = post("/Admin/Leases/Renew", contract,{**lease,"EndDate":"2021-12-31","Reason":"Smoke renew lease"})
assert "Lease renewed" in contract
lease = identity(contract)
contract = post("/Admin/Leases/AddRate", contract, {"LeaseId":lease["Id"],"EffectiveFrom":"2020-02-01","MonthlyRent":"5500","Reason":"Smoke new rent"})
assert "New rental rate saved" in contract
contract = post("/Admin/Leases/End", contract,{**lease,"EndDate":"2020-06-30","Reason":"Smoke end lease"})
assert "Lease end date saved" in contract
tenants = post("/Admin/Tenants/Archive", tenants,{**tenant,"Archive":"true","Reason":"Smoke archive tenant"})
assert "Tenant archived" in tenants
props = post("/Admin/Properties/Archive", props,{**prop,"Archive":"true","Reason":"Smoke archive property"})
assert "Property archived" in props
assert "Smoke tenant" in get(f"/Admin/Ledger?leaseId={lease['Id']}").decode()
audit = get("/Admin/Audit").decode()
assert all(reason in audit for reason in ["Smoke create property","Smoke update property","Smoke create tenant","Smoke start lease","Smoke renew lease","Smoke new rent","Smoke end lease","Smoke archive tenant","Smoke archive property","Dashboard capture audit"])
assert "Billing settings" in get("/Admin/Settings").decode()
print("Separate dashboard/admin, manual capture, property/tenant management, lease start/overlap/renew/rate/end, archive and both audit histories passed.")
