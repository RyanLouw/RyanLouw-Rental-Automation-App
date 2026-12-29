document.addEventListener("DOMContentLoaded", () => {
    const rules = document.getElementById("supplier-rules");
    if (!rules) return;
    function renumber() {
        [...rules.querySelectorAll("[data-rule]")].forEach((rule,index) => {
            rule.querySelector("[data-rule-number]").textContent = index+1;
            rule.querySelectorAll("[name]").forEach(input => input.name=input.name.replace(/^Rules\[\d+\]/, `Rules[${index}]`));
        });
    }
    document.getElementById("supplier-add-rule").addEventListener("click", () => {
        if (rules.children.length>=60) return;
        rules.append(document.getElementById("supplier-rule-template").content.cloneNode(true));
        renumber();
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
