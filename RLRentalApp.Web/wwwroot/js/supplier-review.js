document.addEventListener("DOMContentLoaded", () => {
  const tbody=document.getElementById("import-rows"), summary=document.getElementById("supplier-summary");
  if(!tbody||!summary)return;
  const money=new Intl.NumberFormat("en-ZA",{style:"currency",currency:"ZAR"});
  function update(){
    let tenant=0,owner=0;
    for(const row of tbody.rows){
      const type=row.querySelector("select")?.value;
      row.classList.toggle("owner-row",type==="Expense"||type==="Income");
      row.classList.toggle("unclassified-row",type==="Unclassified");
      if(!row.querySelector("input[type=checkbox]")?.checked)continue;
      const amount=Number(row.querySelector("input[type=number]")?.value)||0;
      if(type==="Service")tenant+=amount;
      if(type==="Credit")tenant-=amount;
      if(type==="Expense")owner+=amount;
      if(type==="Income")owner-=amount;
    }
    document.getElementById("tenant-sum").textContent=money.format(tenant);
    document.getElementById("owner-sum").textContent=money.format(owner);
  }
  function changed(){
    update();
    document.getElementById("supplier-check-stale").hidden=false;
    const ack=document.querySelector("[name=ConfirmWarnings]");
    if(ack)ack.checked=false;
    const reviewed=document.querySelector("[name=ConfirmReviewed]");
    if(reviewed)reviewed.checked=false;
  }
  tbody.addEventListener("input",changed);
  tbody.addEventListener("change",changed);
  document.getElementById("add-import-row")?.addEventListener("click",changed);
  update();
});
