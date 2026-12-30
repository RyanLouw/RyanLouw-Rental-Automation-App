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

# Build a small synthetic text PDF: no actual customer or bank information.
def text_pdf(lines):
    content = "BT /F1 12 Tf 40 780 Td "
    for i, line in enumerate(lines):
        if i:
            content += "0 -20 Td "
        content += "(" + line.replace("\\","\\\\").replace("(","\\(").replace(")","\\)") + ") Tj "
    stream=(content+"ET").encode()
    objects=[b"<< /Type /Catalog /Pages 2 0 R >>",b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        b"<< /Length "+str(len(stream)).encode()+b" >>\nstream\n"+stream+b"\nendstream"]
    pdf=b"%PDF-1.4\n"
    offsets=[0]
    for i,obj in enumerate(objects,1):
        offsets.append(len(pdf)); pdf+=str(i).encode()+b" 0 obj\n"+obj+b"\nendobj\n"
    xref=len(pdf)
    pdf+=b"xref\n0 6\n0000000000 65535 f \n"+b"".join(f"{off:010d} 00000 n \n".encode() for off in offsets[1:])
    return pdf+b"trailer << /Size 6 /Root 1 0 R >>\nstartxref\n"+str(xref).encode()+b"\n%%EOF\n"

def upload(kind, pdf_bytes, page, template_id=0):
    t=FormToken();t.feed(page);assert t.token
    boundary="RentalSmokeBoundary123"
    fields={"__RequestVerificationToken":t.token,"kind":kind,"propertyId":"1","leaseId":"1","month":month,"templateId":str(template_id)}
    parts=[]
    for k,v in fields.items():
        parts.append(f"--{boundary}\r\nContent-Disposition: form-data; name=\"{k}\"\r\n\r\n{v}\r\n".encode())
    parts.append(f"--{boundary}\r\nContent-Disposition: form-data; name=\"pdfFile\"; filename=\"synthetic.pdf\"\r\nContent-Type: application/pdf\r\n\r\n".encode()+pdf_bytes+b"\r\n")
    parts.append(f"--{boundary}--\r\n".encode())
    request=Request(BASE+"/Imports/Preview",data=b"".join(parts),headers={"Content-Type":f"multipart/form-data; boundary={boundary}"})
    with client.open(request,timeout=30) as response:
        review=response.read().decode()
    assert "Review PDF import" in review,review[:800]
    return review

class ReviewFields(HTMLParser):
    def __init__(self,page):
        super().__init__();self.values={};self.feed(page)
    def handle_starttag(self,tag,attrs):
        a=dict(attrs);n=a.get("name","")
        if tag=="input" and (n in ("DocumentId","WarningFingerprint") or n.startswith("Rows[")) and a.get("type")!="checkbox":
            self.values[n]=a.get("value","")

def review_fields(review, types, reason):
    values=ReviewFields(review).values
    count=sum(k.endswith(".Key") and k.startswith("Rows[") for k in values)
    assert count==len(types), (types,values)
    for i,typ in enumerate(types):
        values[f"Rows[{i}].EntryType"]=typ
        values[f"Rows[{i}].Selected"]="true"
    values.update({"Reason":reason,"ConfirmReviewed":"true"})
    return values

home=get(f"/?leaseId=1&month={month}").decode()
assert all(x in home for x in ["capture-payment","capture-supplier","capture-service","capture-rent"])
bank=text_pdf([f"{month}-05 DEMO-ALOE 4500.00 Cr",f"{month}-06 DIFFERENT REF 16387.17 Cr"])
review=upload("Payment",bank,home)
assert "DIFFERENT REF" in review
fields=review_fields(review,["Payment","Payment"],"Smoke PDF payments")
bad_fields={**fields,"Rows[1].Amount":"16,387.17"}
bad=post("/Imports/Confirm",review,bad_fields)
assert "Enter a valid amount using a decimal point" in bad
saved=post("/Imports/Confirm",review,fields)
assert "Saved 2 reviewed payment row(s)" in saved
from html import unescape
import re
ledger_page = get("/Admin/Ledger?leaseId=1").decode()
ledger_json = re.search(r'<script id="ledger-data" type="application/json">(.*?)</script>', ledger_page, re.S)
assert ledger_json, "Ledger data unavailable"
imported = json.loads(unescape(ledger_json.group(1)))
assert any(e.get("reference") == "DIFFERENT REF" and e["amount"] == -16387.17 for e in imported), "Decimal cents were changed during binding"
assert any(e.get("reference") == "DEMO-ALOE" and e["amount"] == -4500 for e in imported), "Whole amount was changed during binding"
assert get("/Imports/Download?id="+fields["DocumentId"])==bank
again=post("/Imports/Confirm",review,fields)
assert "already been imported" in again
invoice=text_pdf(["Water 350.00","Electricity 450.00","Levy 1000.00","Property Rates Residential REBATE 100.00"])
review=upload("Service",invoice,home)
assert "Water" in review
fields=review_fields(review,["Service","Service"],"Smoke PDF services")
saved=post("/Imports/Confirm",review,fields)
assert "Saved 2 reviewed service row(s)" in saved
review=upload("Tax",invoice,home)
fields=review_fields(review,["Expense","Income"],"Smoke PDF owner expenses")
saved=post("/Imports/Confirm",review,fields)
assert "Saved 2 reviewed tax row(s)" in saved and "Levy" in saved and "REBATE" in saved
taxpage=get(f"/Tax?propertyId=1&from={month}&to={month}").decode()
assert "Property tax records" in taxpage and "Levy" in taxpage
assert "Levy" not in get(f"/Statements?leaseId=1&month={month}").decode()
taxpdf=get(f"/Tax/Download?propertyId=1&from={month}&to={month}")
assert taxpdf.startswith(b"%PDF-")
taxpage=post("/Tax/Add",taxpage,{"PropertyId":1,"Date":date,"Description":"Manual owner expense","EntryType":"Expense","Amount":"200","Reason":"Smoke manual tax","from":month,"to":month})
assert "Tax record saved" in taxpage and "Manual owner expense" in taxpage
audit=get("/Admin/Audit").decode()
assert "Smoke PDF owner expenses" in audit and "Smoke PDF payments" in audit and "Smoke manual tax" in audit
print("PDF review/import, different references, deduplication, separate service and tax records, original PDF and tax report passed.")

storage=get("/Admin/Integrations").decode()
assert "External uploads are disabled" in storage and "LocalStored" in storage
assert storage.count("LocalStored")==2, "Bank and shared service/tax PDF should have one archive each"
assert "Bank statements" in storage and "Supplier invoices" in storage
statement=get(f"/Statements?leaseId=1&month={month}").decode()
statement=post("/Statements/Archive",statement,{"leaseId":1,"month":month,"includeNextRent":"true"})
assert "PDF archived locally" in statement
taxpage=post("/Tax/Archive",taxpage,{"propertyId":1,"from":month,"to":month})
assert "PDF archived locally" in taxpage
storage=get("/Admin/Integrations").decode()
assert storage.count("LocalStored")==4 and "DRAFT.pdf" in storage and "Tax-Report-" in storage
assert "Document storage" in storage
print("Local archive, PDF deduplication, explicit statement/tax archives and credential-free demo passed.")

# Configure and test a property-specific municipality template. A high water
# charge must be acknowledged; owner and tenant rows post together.
rules_page=get("/Admin/SupplierTemplates?propertyId=1").decode()
assert "Supplier PDF rules" in rules_page
assert "Off — 0 months" in rules_page and "+ Tenant charge" in rules_page and "+ Owner tax expense" in rules_page
assert "Negative / Cr means credit" not in rules_page and 'name="Rules[0].AutoCredit"' not in rules_page
assert 'name="Rules[0].MatchText"' in rules_page and 'name="Rules[1].MatchText"' not in rules_page
template_fields={"Id":"0","PropertyId":"1","Version":"0","Name":"Smoke municipality","SupplierType":"Municipality","Active":"true","Reason":"Smoke template create",
  "Rules[0].Description":"Water usage","Rules[0].MatchText":"Water consumption","Rules[0].EntryType":"Service","Rules[0].AmountPosition":"1",
  "Rules[0].Required":"true","Rules[0].Minimum":"100.00","Rules[0].Maximum":"2000.00","Rules[0].DeviationPercent":"50","Rules[0].HistoryMonths":"0",
  "Rules[1].Description":"Municipal rates","Rules[1].MatchText":"Municipal rates","Rules[1].EntryType":"Expense","Rules[1].AmountPosition":"-1",
  "Rules[1].HistoryMonths":"0"}
sample={**template_fields,"SampleText":"Water consumption 4000.00 4600.00\nMunicipal rates 750.00","testMonth":month}
tested=post("/Admin/SupplierTemplates/Test",rules_page,sample)
assert "Test results" in tested and "exceeds the maximum" in tested and "No custom templates yet" in tested, tested[:2000]
assert "insufficient comparable history" not in tested
saved_template=post("/Admin/SupplierTemplates/Save",rules_page,template_fields)
assert "Supplier template saved" in saved_template and "Smoke municipality" in saved_template, saved_template[:2000]
template_id=re.search(r'name="Id" value="(\d+)"',saved_template).group(1)
assert template_id!="0"
home=get(f"/?leaseId=1&month={month}").decode()
assert "Smoke municipality" in home
mixed_pdf=text_pdf(["Water consumption 4000.00 4600.00","Municipal rates 750.00"])
review=upload("Supplier",mixed_pdf,home,template_id)
assert "Review Services &amp; tax import" in review and "exceeds the maximum" in review
fields=review_fields(review,["Service","Expense"],"Smoke combined supplier")
blocked=post("/Imports/Confirm",review,fields)
assert "acknowledge the current validation warnings" in blocked
# Editing an amount invalidates the old review fingerprint. Recheck and explicitly approve.
edited={**fields,"Rows[0].Amount":"4100.00","ConfirmWarnings":"true"}
blocked=post("/Imports/Confirm",blocked,edited)
assert "acknowledge the current validation warnings" in blocked
checked=post("/Imports/Check",blocked,edited)
checked_fields=review_fields(checked,["Service","Expense"],"Smoke combined supplier")
checked_fields["ConfirmWarnings"]="true"
saved=post("/Imports/Confirm",checked,checked_fields)
assert "Saved 1 tenant charge(s) and 1 tax expense/credit(s)" in saved
assert "Water usage" in get(f"/Statements?leaseId=1&month={month}").decode()
tax_view=get(f"/Tax?propertyId=1&from={month}&to={month}").decode()
assert "Municipal rates" in tax_view and "Water usage" not in tax_view
assert get("/Imports/Download?id="+checked_fields["DocumentId"])==mixed_pdf
storage=get("/Admin/Integrations").decode()
assert storage.count("LocalStored")==5
assert "Smoke combined supplier" in get("/Admin/Audit").decode()
duplicate=upload("Supplier",invoice,home)
assert "Already imported" in duplicate
print("Custom property template, test extraction, warning acknowledgement, recheck, unified posting, legacy deduplication and single original archive passed.")

# Dated statement: show only the newest invoice month, match exact charge names,
# read the debit rather than cumulative, and allow adding a rule without JS.
corp_page=get("/Admin/SupplierTemplates?propertyId=1&id=0").decode()
corp_fields={"Id":"0","PropertyId":"1","Version":"0","Name":"Smoke body corporate","SupplierType":"Body corporate","Active":"true","Reason":"Smoke body corporate rules",
    "Rules[0].Description":"Levies","Rules[0].MatchText":"Levies","Rules[0].EntryType":"Expense","Rules[0].AmountPosition":"-1","Rules[0].HistoryMonths":"0"}
draft=post("/Admin/SupplierTemplates/AddRule",corp_page,{**corp_fields,"addRule":"Service"})
assert 'name="Rules[1].MatchText"' in draft and 'name="Rules[0].MatchText" value="Levies"' in draft
assert "Smoke body corporate" in draft and "Supplier template saved" not in draft
corp_lines=["Date Source Description Debit Credit Cumulative",
    "2026-11-01 Balance b/f 1000.00 0 1 000.00",
    "2026-12-01 Invoice DEMO201 (Line 1) Levies December 2026 1900.00 0 2 900.00",
    "2027-01-01 Invoice DEMO202 (Line 1) Levies January 2027 2163.19 0 5 063.19",
    "2027-01-01 Invoice DEMO202 (Line 2) CSOS Levies 33.26 0 5 096.45",
    "2027-01-01 Invoice DEMO202 (Line 3) Water 1081.11 0 6 177.56",
    "2027-01-02 Bank Payment thank you 0 500.00 5 677.56","Total Due R 5677.56"]
corp_sample={**corp_fields,"SampleText":"\n".join(corp_lines),"testMonth":month}
corp_test=post("/Admin/SupplierTemplates/Test",corp_page,corp_sample)
assert "Test results — 1 line(s)" in corp_test and "Invoice month: 2027-01" in corp_test and "2 other invoice charge(s)" in corp_test, corp_test[:3000]
added=post("/Admin/SupplierTemplates/AddRule",corp_test,{**corp_sample,"addRule":"Service|Water"})
assert 'name="Rules[1].MatchText" value="Water"' in added
corp_saved=post("/Admin/SupplierTemplates/Save",corp_page,corp_fields)
assert "Supplier template saved" in corp_saved
corp_template_id=re.search(r'name="Id" value="(\d+)"',corp_saved).group(1)
corp_review=upload("Supplier",text_pdf(corp_lines),home,corp_template_id)
assert "Invoice month:" in corp_review and "2027-01" in corp_review
corp_selection=review_fields(corp_review,["Expense"],"Smoke invoice debit only")
assert corp_selection["Rows[0].Amount"]=="2163.19",corp_selection
corp_saved=post("/Imports/Confirm",corp_review,corp_selection)
assert "Saved 0 tenant charge(s) and 1 tax expense/credit(s)" in corp_saved
corp_duplicate=upload("Supplier",text_pdf(["Reissued statement"]+corp_lines),home,corp_template_id)
assert "Already imported" in corp_duplicate
duplicate_fields=review_fields(corp_duplicate,["Expense"],"Repeated invoice")
blocked_duplicate=post("/Imports/Confirm",corp_duplicate,duplicate_fields)
assert "already been imported" in blocked_duplicate
print("Dated invoice month, exact names, Debit/Credit column, Add Rule fallback, suggestions and cross-PDF duplicate protection passed.")

# Multi-file setup: a different property starts with no suppliers. Classify
# municipality and body corporate PDFs in one screen without posting charges.
class BatchFields(HTMLParser):
    def __init__(self,page):
        super().__init__();self.values={};self.select=None;self.feed(page)
    def handle_starttag(self,tag,attrs):
        a=dict(attrs);n=a.get("name","")
        if tag=="input" and (n.startswith("Files[") or n in ("setup","WarningFingerprint","Reason")):
            if a.get("type")!="checkbox" or "checked" in a:self.values[n]=a.get("value","")
        if tag=="select" and n.startswith("Files["):self.select=n
        if tag=="option" and self.select and "selected" in a:
            self.values[self.select]=a.get("value","")
            if "value" not in a:self.option_text=True
            else:self.option_text=False
    def handle_data(self,d):
        if self.select and getattr(self,"option_text",False):
            self.values[self.select]=d.strip();self.option_text=False
    def handle_endtag(self,tag):
        if tag=="select":self.select=None

def supplier_batch_upload(page,pdfs,setup=False):
    token=FormToken();token.feed(page)
    boundary="BatchRentalSmokeBoundary"
    fields={"__RequestVerificationToken":token.token,"propertyId":"2","leaseId":"2","month":month,"setup":str(setup).lower()}
    parts=[f"--{boundary}\r\nContent-Disposition: form-data; name=\"{k}\"\r\n\r\n{v}\r\n".encode() for k,v in fields.items()]
    for name,lines in pdfs:
        parts.append(f"--{boundary}\r\nContent-Disposition: form-data; name=\"pdfFiles\"; filename=\"{name}\"\r\nContent-Type: application/pdf\r\n\r\n".encode()+text_pdf(lines)+b"\r\n")
    parts.append(f"--{boundary}--\r\n".encode())
    req=Request(BASE+"/SupplierBatch/Upload",data=b"".join(parts),headers={"Content-Type":f"multipart/form-data; boundary={boundary}"})
    with client.open(req,timeout=30) as response:return response.read().decode()

batch_home=get(f"/?leaseId=2&month={month}").decode()
assert 'name="pdfFiles"' in batch_home and 'multiple' in batch_home
supplier_setup=get("/Admin/SupplierTemplates?propertyId=2").decode()
assert "Set up from supplier PDFs" in supplier_setup and "No custom templates yet" in supplier_setup
municipal=["Example Municipality","Batch water 501.00 601.00","Batch rates 721.00","Batch optional fee 51.00","Total Due 1373.00"]
corporate=["Example Body Corporate","Date Source Description Debit Credit Cumulative",
    "2027-01-01 Invoice BATCH001 (Line 1) Batch levies 882.00 0 4 882.00",
    "2027-01-01 Invoice BATCH001 (Line 2) Batch electricity 283.00 0 5 165.00",
    "Total Due R 5165.00"]
batch=supplier_batch_upload(supplier_setup,[("municipal.pdf",municipal),("corporate.pdf",corporate)],True)
assert "municipal.pdf" in batch and "corporate.pdf" in batch and "Classify supplier charges" in batch, batch[:3000]
fields=BatchFields(batch).values
assert fields["Files[0].Rows[0].EntryType"]=="Unclassified" and fields["Files[1].Rows[0].Amount"]=="882.00"
for idx,types in enumerate([["Service","Expense","Ignore"],["Expense","Service"]]):
    for j,typ in enumerate(types):fields[f"Files[{idx}].Rows[{j}].EntryType"]=typ
fields["Files[0].Rows[0].AmountPosition"]="1";fields["Files[0].Rows[0].Amount"]="501.00"
fields.update({"command":"saveTemplates","ConfirmReviewed":"true","Reason":"Smoke multi supplier setup"})
saved=post("/SupplierBatch/Review",batch,fields)
assert "Saved 0 reviewed charge(s) across the PDFs and 2 supplier template(s)" in saved, saved[:3000]
assert "Batch water" not in get(f"/Statements?leaseId=2&month={month}").decode()
assert "Batch rates" not in get(f"/Tax?propertyId=2&from={month}&to={month}").decode()

# Re-upload different bills; both unique supplier types are suggested and
# the saved classifications and chosen amount column are automatically reused.
municipal_next=["Example Municipality","Batch water 511.00 611.00","Batch rates 722.00","Batch optional fee 52.00","Total Due 1385.00"]
corporate_next=["Example Body Corporate","Date Source Description Debit Credit Cumulative",
    "2027-02-01 Invoice BATCH002 (Line 1) Batch levies 883.00 0 4 883.00",
    "2027-02-01 Invoice BATCH002 (Line 2) Batch electricity 284.00 0 5 167.00"]
batch=supplier_batch_upload(batch_home,[("municipal-next.pdf",municipal_next),("corporate-next.pdf",corporate_next)])
fields=BatchFields(batch).values
assert fields["Files[0].Rows[0].EntryType"]=="Service" and fields["Files[0].Rows[0].Amount"]=="511.00", fields
assert fields["Files[0].Rows[2].EntryType"]=="Ignore" and fields["Files[1].Rows[0].EntryType"]=="Expense",fields
assert fields["Files[0].TemplateId"]!="0" and fields["Files[1].TemplateId"]!="0"
fields.update({"command":"check","Reason":"Smoke multi supplier post"})
checked=post("/SupplierBatch/Review",batch,fields)
fields=BatchFields(checked).values
fields.update({"command":"post","ConfirmReviewed":"true","ConfirmWarnings":"true","Reason":"Smoke multi supplier post"})
saved=post("/SupplierBatch/Review",checked,fields)
assert "Saved 4 reviewed charge(s) across the PDFs and 0 supplier template(s)" in saved,saved[:3000]
assert "Batch water" in get(f"/Statements?leaseId=2&month={month}").decode()
owner_page=get(f"/Tax?propertyId=2&from={month}&to={month}").decode()
assert "Batch rates" in owner_page and "Batch levies" in owner_page and "Batch optional fee" not in owner_page
print("Multi-file supplier learning, separate templates, setup-only save, remembered ignore and amount position, automatic reuse and atomic multi-PDF post passed.")

# Monthly checklist: manual reconciliation, explicit skip, audited decisions,
# independent month/property scope and changed-data invalidation.
def checklist_row(page,step):
    match=re.search(r'data-checklist-step="'+step+r'" data-checklist-status="([^"]+)"',page)
    assert match, (step,page[:2000])
    end=page.find('data-checklist-step="',match.end())
    part=page[match.start():end if end!=-1 else page.find("Checklist actions never post",match.end())]
    return match.group(1),{k:(v if v is not None else "") for k,v in Fields(part).values.items()}

def checklist_update(page,step,decision,reason=""):
    _,fields=checklist_row(page,step)
    return post("/Home/UpdateChecklist",page,{**fields,"Decision":decision,"Reason":reason})

monthly_home=get(f"/?leaseId=1&month={month}").decode()
assert "Monthly processing" in monthly_home and "Demo Aloe" in monthly_home and "Demo Ridge" in monthly_home
assert checklist_row(monthly_home,"Payments")[0]=="NeedsReview"
assert 'value="Reviewed"' not in monthly_home[monthly_home.index('data-checklist-step="Email"'):monthly_home.index("Checklist actions never post")]
old_fields=checklist_row(monthly_home,"Payments")[1]
monthly_home=checklist_update(monthly_home,"Payments","Reviewed","Smoke reconciled all payments")
assert "Monthly checklist updated" in monthly_home and checklist_row(monthly_home,"Payments")[0]=="Reviewed"
stale=post("/Home/UpdateChecklist",monthly_home,{**old_fields,"Decision":"Reviewed","Reason":"Stale review"})
assert "changed" in stale and checklist_row(stale,"Payments")[0]=="Reviewed"
monthly_home=checklist_update(stale,"Services","Reviewed","Smoke services reconciled")
assert checklist_row(monthly_home,"Services")[0]=="Reviewed"
monthly_home=checklist_update(monthly_home,"OwnerExpenses","Reviewed","Smoke owner expenses reconciled")
assert checklist_row(monthly_home,"OwnerExpenses")[0]=="Reviewed"
assert checklist_row(monthly_home,"Rent")[0]=="Pending"
missing_reason=checklist_update(monthly_home,"Rent","NotApplicable")
assert "Enter a reason" in missing_reason and checklist_row(missing_reason,"Rent")[0]=="Pending"
monthly_home=checklist_update(missing_reason,"Rent","NotApplicable","Smoke rent waived")
assert checklist_row(monthly_home,"Rent")[0]=="NotApplicable"
monthly_home=checklist_update(monthly_home,"Fees","Reviewed","Smoke interest and late fees checked")
assert checklist_row(monthly_home,"Fees")[0]=="Reviewed"
monthly_home=checklist_update(monthly_home,"Statement","Reviewed","Smoke reviewed current draft")
assert checklist_row(monthly_home,"Statement")[0]=="Reviewed"
monthly_home=checklist_update(monthly_home,"Email","Reviewed","Smoke confirmed external email")
assert checklist_row(monthly_home,"Email")[0]=="Reviewed"
assert "1 / 2 properties complete" in monthly_home
assert "Smoke confirmed external email" in get("/Admin/Audit").decode()
# A new payment invalidates the relevant review and downstream statement/email.
changed=post("/Home/Capture",monthly_home,{"LeaseId":1,"Month":month,"EntryType":"Payment","Date":date,
    "Description":"Late smoke payment","Amount":"27.50","Reason":"Smoke ledger changed after review"})
for step in ("Payments","Fees","Statement","Email"):
    assert checklist_row(changed,step)[0]=="Changed",(step,checklist_row(changed,step)[0])
assert checklist_row(changed,"OwnerExpenses")[0]=="Reviewed"
other_month="2026-01" if month!="2026-01" else "2026-02"
other=get(f"/?leaseId=1&month={other_month}").decode()
assert checklist_row(other,"Payments")[0]!="Reviewed"
different_property=get(f"/?leaseId=2&month={month}").decode()
assert checklist_row(different_property,"OwnerExpenses")[0]!="Reviewed"
# An active property with no rental contract can complete its owner-only checklist.
properties=get("/Admin/Properties").decode()
vacant=post("/Admin/Properties/Save",properties,{"Name":"Smoke vacant property","AddressLine1":"Demo address","Reason":"Smoke create vacant property"})
vacant_id=identity(vacant)["Id"]
vacant_dashboard=get(f"/?propertyId={vacant_id}&month={month}").decode()
assert "No rental contract selected" in vacant_dashboard and 'data-checklist-step="Payments"' not in vacant_dashboard
vacant_dashboard=checklist_update(vacant_dashboard,"OwnerExpenses","NotApplicable","Smoke no owner expenses")
assert checklist_row(vacant_dashboard,"OwnerExpenses")[0]=="NotApplicable",vacant_dashboard[:7000]
assert 'data-rent-history-status="Vacancy unconfirmed"' in vacant_dashboard
vacancy_match=re.search(r'<tr data-rent-history-month="'+month+r'" data-rent-history-scope="0".*?</tr>',vacant_dashboard,re.S)
assert vacancy_match,"Vacancy review row missing"
vacancy_fields={k:(v if v is not None else "") for k,v in Fields(vacancy_match.group(0)).values.items()}
vacant_dashboard=post("/Home/UpdateRentHistory",vacant_dashboard,{**vacancy_fields,"Approved":"true","Reason":"Smoke confirmed vacancy"})
assert 'data-rent-history-status="Vacancy confirmed"' in vacant_dashboard
assert "Smoke confirmed vacancy" in get("/Admin/Audit").decode()

print("Monthly property overview, unaffiliated owner-only property, audited review/skip, stale submit, separate periods and changed payment invalidation passed.")
