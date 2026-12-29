document.addEventListener("DOMContentLoaded", () => {
    const rules = document.getElementById("supplier-rules");
    if (!rules) return;
    function showHistory(rule) {
        const history=rule.querySelector("[data-history]");
        const deviation=rule.querySelector("[data-deviation]");
        deviation.hidden=Number(history.value)===0;
    }
    function renumber() {
        [...rules.querySelectorAll("[data-rule]")].forEach((rule,index) => {
            rule.querySelector("[data-rule-number]").textContent = index+1;
            rule.querySelectorAll("[name]").forEach(input => input.name=input.name.replace(/^Rules\[\d+\]/, `Rules[${index}]`));
            showHistory(rule);
        });
    }
    document.querySelectorAll("[data-add-type]").forEach(button=>{
        button.addEventListener("click",()=>{
            if (rules.children.length>=60) return;
            const row=document.getElementById("supplier-rule-template").content.cloneNode(true);
            row.querySelector('select[name$=".EntryType"]').value=button.dataset.addType;
            rules.append(row);
            renumber();
            rules.lastElementChild.querySelector('input[name$=".MatchText"]').focus();
        });
    });
    rules.addEventListener("change",event=>{
        if(event.target.matches("[data-history]"))showHistory(event.target.closest("[data-rule]"));
    });
    rules.addEventListener("click",event=>{
        const button=event.target.closest("button");
        if(!button)return;
        const rule=button.closest("[data-rule]");
        if(!rule)return;
        if(button.hasAttribute("data-rule-remove")&&rules.children.length>1)rule.remove();
        if(button.hasAttribute("data-rule-up")&&rule.previousElementSibling)rules.insertBefore(rule,rule.previousElementSibling);
        if(button.hasAttribute("data-rule-down")&&rule.nextElementSibling)rules.insertBefore(rule.nextElementSibling,rule);
        renumber();
    });
    renumber();
});
