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
        button.addEventListener("click",event=>{
            if (rules.children.length>=60) {event.preventDefault();return;}
            const template=document.getElementById("supplier-rule-template");
            if(!template?.content)return; // normal form submit adds the draft rule on the server
            const row=template.content.cloneNode(true);
            const destination=row.querySelector('select[name$=".EntryType"]');
            if(!destination)return;
            destination.value=button.dataset.addType;
            rules.append(row);
            renumber();
            event.preventDefault();
            rules.lastElementChild.querySelector('input[name$=".MatchText"]')?.focus();        });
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
