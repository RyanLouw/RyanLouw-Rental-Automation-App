document.addEventListener("DOMContentLoaded",()=>{
    const form=document.getElementById("supplier-batch-form");
    if(!form)return;
    const fmt=new Intl.NumberFormat("en-ZA",{style:"currency",currency:"ZAR"});
    function update(){
        let tenant=0,owner=0;
        for(const file of form.querySelectorAll("[data-supplier-file]")){
            if(file.querySelector("[data-skip-file]").checked)continue;
            for(const row of file.querySelectorAll("[data-charge-row]")){
                const type=row.querySelector("[data-charge-type]").value;
                row.classList.toggle("owner-row",type==="Expense"||type==="Income");
                row.classList.toggle("unclassified-row",type==="Unclassified");
                if(row.dataset.duplicate==="true")continue;
                const amount=Number(row.querySelector("[data-charge-amount]").value)||0;
                if(type==="Service")tenant+=amount;
                if(type==="Credit")tenant-=amount;
                if(type==="Expense")owner+=amount;
                if(type==="Income")owner-=amount;
            }
        }
        document.getElementById("batch-tenant-total").textContent=fmt.format(tenant);
        document.getElementById("batch-owner-total").textContent=fmt.format(owner);
    }
    form.addEventListener("change",event=>{
        if(!event.target.closest("[data-supplier-file]"))return;
        if(event.target.matches("[data-amount-position]")){
            const amount=event.target.closest("tr").querySelector("[data-charge-amount]");
            amount.value=event.target.selectedOptions[0].dataset.value;
        }
        update();
        document.getElementById("batch-stale").hidden=false;
        const warnings=form.querySelector("[name=ConfirmWarnings]");
        if(warnings)warnings.checked=false;
        form.querySelector("[name=ConfirmReviewed]").checked=false;
    });
    form.addEventListener("input",event=>{if(event.target.closest("[data-supplier-file]"))update();});
    update();
});
