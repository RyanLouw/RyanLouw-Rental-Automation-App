(() => {
  "use strict";
  const editor = document.getElementById("ledger-editor");
  if (!editor) return;
  const byId = id => document.getElementById(id);
  const opening = Math.round(Number(editor.dataset.opening) * 100);
  const leaseId = Number(editor.dataset.leaseId);
  const original = JSON.parse(byId("ledger-data").textContent);
  let rows = original.map(r => ({ ...r, key: String(r.id), deleted: false }));
  let nextKey = 0;
  let saving = false;
  const baseline = new Map(original.map(r => [r.id, r]));
  const body = byId("ledger-body");
  const search = byId("ledger-search"), from = byId("filter-from"), to = byId("filter-to");
  const status = byId("save-status"), save = byId("save-ledger"), discard = byId("discard-changes"), reason = byId("change-reason");
  const storageKey = "rental-v2-ledger-" + leaseId;
  const fmt = new Intl.NumberFormat("en-ZA", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const availableTypes = ["Payment", "Service", "Rent", "Interest", "Late Fee", "Credit", "Adjustment", "Other"];
  const cents = r => {
    const value = Number(r.amount);
    if (!Number.isFinite(value)) return 0;
    let n = Math.round(value * 100);
    const type = r.entryType.toLowerCase();
    if (["payment", "credit"].includes(type)) n = -Math.abs(n);
    if (["rent", "service", "interest", "late fee"].includes(type)) n = Math.abs(n);
    return n;
  };
  const sortRows = () => [...rows].sort((a,b) => a.date.localeCompare(b.date) || (a.id ?? Number.MAX_SAFE_INTEGER) - (b.id ?? Number.MAX_SAFE_INTEGER));
  const matches = row => (!from.value || row.date >= from.value) && (!to.value || row.date <= to.value) &&
    [row.id, row.date, row.entryType, row.description, row.reference].some(v => String(v ?? "").toLowerCase().includes(search.value.trim().toLowerCase()));

  function change(row) {
    const old = baseline.get(row.id);
    if (row.deleted) return old ? { action: 3, id: row.id, version: row.version, date: row.date, entryType: row.entryType, description: row.description, amount: 0, reference: null } : null;
    if (old && row.date === old.date && row.entryType === old.entryType && row.description === old.description &&
      Number(row.amount) === Number(old.amount) && (row.reference ?? "") === (old.reference ?? "")) return null;
    return { action: old ? 2 : 1, id: row.id ?? null, version: row.version ?? 0,
      date: row.date, entryType: row.entryType, description: row.description, amount: cents(row)/100, reference: row.reference || null };
  }
  const changes = () => rows.map(change).filter(Boolean);

  function updateSummary() {
    let balance = opening;
    for (const row of sortRows()) {
      if (!row.deleted) balance += cents(row);
      const cell = [...body.rows].find(tr => tr.dataset.key === row.key)?.querySelector(".running-balance");
      if (cell) cell.textContent = row.deleted ? "—" : fmt.format(balance/100);
    }
    byId("ledger-total").textContent = "R " + fmt.format(balance/100);
    const count = changes().length;
    byId("pending-count").textContent = count ? count + " unsaved change(s)" : "No unsaved changes";
    byId("balance-label").textContent = count ? "Preview ledger total" : "Current ledger total";
    save.disabled = saving || !count;
    discard.disabled = saving || !count;
  }

  function input(row, field, type, label, maxLength = null) {
    const node = document.createElement("input");
    node.type = type;
    node.value = row[field] ?? "";
    node.setAttribute("aria-label", label);
    if (maxLength) node.maxLength = maxLength;
    if (type === "number") node.step = ".01";
    node.disabled = row.deleted;
    node.addEventListener("input", () => { row[field] = node.value; updateSummary(); });
    return node;
  }

  function cell(tr, child, className = "") {
    const td = document.createElement("td");
    if (className) td.className = className;
    if (child instanceof Node) td.append(child); else td.textContent = child;
    tr.append(td);
    return td;
  }

  function render() {
    body.replaceChildren();
    const displayed = sortRows().filter(matches);
    for (const row of displayed) {
      const tr = document.createElement("tr"); tr.dataset.key = row.key;
      if (row.deleted) tr.classList.add("pending-delete");
      if (change(row)) tr.classList.add("pending-edit");
      cell(tr, input(row, "date", "date", "Transaction date"));
      cell(tr, row.id ?? "New", "muted");
      const type = document.createElement("select");
      for (const name of [...new Set([...availableTypes, row.entryType])]) {
        const option = document.createElement("option"); option.value = name; option.textContent = name; type.append(option);
      }
      type.value = row.entryType; type.disabled = row.deleted; type.setAttribute("aria-label", "Transaction type");
      type.addEventListener("change", () => { row.entryType = type.value; updateSummary(); });
      cell(tr, type);
      cell(tr, input(row, "description", "text", "Description", 300));
      cell(tr, input(row, "reference", "text", "Reference or note", 200));
      cell(tr, input(row, "amount", "number", "Amount in rand"), "num amount-cell");
      cell(tr, "", "num running-balance");
      const button = document.createElement("button");
      button.type = "button"; button.className = "secondary small-button";
      button.textContent = row.deleted ? "Undo" : "Delete";
      button.addEventListener("click", () => {
        if (row.id == null) rows = rows.filter(r => r !== row);
        else row.deleted = !row.deleted;
        render();
      });
      cell(tr, button);
      body.append(tr);
    }
    byId("row-count").textContent = "(" + displayed.length + " of " + rows.length + ")";
    updateSummary();
  }

  function add(type) {
    const date = new Date();
    const local = new Intl.DateTimeFormat("en-CA",{timeZone:"Africa/Johannesburg",year:"numeric",month:"2-digit",day:"2-digit"}).formatToParts(date);
    const get = kind => local.find(x=>x.type===kind).value;
    const row = { id: null, key: "new-" + (++nextKey), version: 0, date: get("year")+"-"+get("month")+"-"+get("day"),
      entryType: type, description: type === "Payment" ? "Payment received" : type === "Rent" ? "Rent" : "",
      reference: "", amount: "", deleted: false };
    if (type === "Rent") {
      const month = new URL(location.href).searchParams.get("month");
      const basis = month && /^\d{4}-\d{2}$/.test(month) ? month+"-01" : row.date.slice(0,7)+"-01";
      const [y,m] = basis.split("-").map(Number);
      const next = new Date(Date.UTC(y,m,1));
      row.date = next.toISOString().slice(0,10);
    }
    rows.push(row);
    search.value = from.value = to.value = "";
    render();
    const tr = [...body.rows].find(r=>r.dataset.key===row.key);
    tr?.scrollIntoView({ block: "nearest" });
    tr?.querySelector(type === "Payment" || type === "Rent" ? 'input[type=number]' : 'input[aria-label=Description]')?.focus();
  }

  function storePosition(message) {
    try { sessionStorage.setItem(storageKey, JSON.stringify({ search: search.value, from: from.value, to: to.value, scroll: window.scrollY, message })); } catch {}
  }

  async function saveBatch() {
    if (saving) return;
    const pending = changes();
    if (!pending.length) return;
    if (!reason.value.trim()) { status.textContent = "Enter a reason for the changes."; reason.focus(); return; }
    if (rows.some(r => !r.deleted && change(r) && (!r.date || !r.description.trim() || String(r.amount).trim()==="" || !Number.isFinite(Number(r.amount)) ||
      Math.abs(Number(r.amount)*100 - Math.round(Number(r.amount)*100)) > 1e-6))) {
      status.textContent = "Complete every changed row with a date, description and valid amount (up to two decimals)."; return;
    }
    saving = true; updateSummary(); status.textContent = "Saving…";
    editor.querySelectorAll("input,select,button").forEach(control => control.disabled = true);
    try {
      const response = await fetch(editor.dataset.saveUrl, { method: "POST", headers: {
        "Content-Type": "application/json", "RequestVerificationToken": editor.querySelector('input[name="__RequestVerificationToken"]').value
      }, body: JSON.stringify({ leaseId, reason: reason.value, changes: pending }) });
      const result = await response.json();
      if (!response.ok || !result.success) { status.textContent = result.message || "Could not save changes."; return; }
      rows = result.entries.map(r=>({ ...r, key:String(r.id), deleted:false }));
      baseline.clear(); rows.forEach(r=>baseline.set(r.id,{...r}));
      storePosition(result.message);
      saving = false;
      location.reload();
    } catch { status.textContent = "The save could not be confirmed. Reload and check audit history before retrying."; }
    finally {
      saving = false;
      editor.querySelectorAll("input,select,button").forEach(control => control.disabled = false);
      render();
    }
  }

  byId("add-payment").onclick = () => add("Payment");
  byId("add-service").onclick = () => add("Service");
  byId("add-rent").onclick = () => add("Rent");
  byId("add-other").onclick = () => add("Adjustment");
  save.onclick = saveBatch;
  discard.onclick = () => { if (confirm("Discard all unsaved changes?")) { rows=original.map(r=>({...r,key:String(r.id),deleted:false})); reason.value=""; status.textContent=""; render(); } };
  [search,from,to].forEach(node => node.addEventListener("input",render));
  byId("clear-filters").onclick = () => { search.value=from.value=to.value=""; render(); };
  window.addEventListener("beforeunload", event => { if (saving || changes().length) { event.preventDefault(); event.returnValue=""; } });
  let prior;
  try { prior = JSON.parse(sessionStorage.getItem(storageKey)); sessionStorage.removeItem(storageKey); } catch {}
  if (prior) { search.value=prior.search; from.value=prior.from; to.value=prior.to; status.textContent=prior.message; }
  render();
  if (prior) requestAnimationFrame(()=>window.scrollTo(0,prior.scroll));
  const url = new URL(location.href);
  const initial = url.searchParams.get("add");
  if (initial && availableTypes.includes(initial)) { url.searchParams.delete("add"); history.replaceState(null,"",url); add(initial); }
})();
