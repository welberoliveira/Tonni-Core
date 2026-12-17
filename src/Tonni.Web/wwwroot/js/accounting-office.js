"use strict";
const importFile=document.querySelector("form[data-expansion-form] input[name='f.arquivo']");
if(importFile && location.pathname.includes("/gestao/importar-carteira/")) {
    importFile.accept=".csv,text/csv";
    if(!importFile.required)importFile.disabled=true;
}
for(const picker of document.querySelectorAll("[data-office-picker]")) {
    const form=picker.closest("form");
    const company=form.elements["f.empresa"];
    const grid=form.querySelector('[data-os-group="titulos"]');
    const rows=grid.querySelector("[data-grid-rows]");
    const add=grid.querySelector("[data-add-row]");
    const items=JSON.parse(picker.dataset.officePicker);
    const index=new Map(items.map(x=>[x.Id,x]));
    const filters=Object.fromEntries(Array.from(picker.querySelectorAll("[data-filter]"),el=>[el.dataset.filter,el]));
    const cents=value=>Math.round(Number(value)*100);
    const money=n=>(n/100).toLocaleString("pt-BR",{style:"currency",currency:"BRL"});
    const search=s=>s.normalize("NFD").replace(/[\u0300-\u036f]/g,"").toLowerCase().trim();
    const field=(r,key)=>r.querySelector('[name$=".'+key+'"]');
    function selected() {
        return new Map(Array.from(rows.children,row=>[field(row,"titulo").value,row]));
    }
    function refresh() {
        let due=0,credit=0;
        const seen=new Set();
        for(const row of rows.children) {
            const control=field(row,"titulo");
            const item=index.get(control.value);
            control.setCustomValidity("");
            if(!item) continue;
            if(seen.has(item.Id) || item.Company!==company.value)control.setCustomValidity("Confira a empresa e selecione cada título apenas uma vez.");
            seen.add(item.Id);
            const amount=field(row,"valor");
            amount.max=item.Balance;
            const n=cents(amount.value);
            if(item.Kind==="A pagar")due+=n;
            else credit+=n;
        }
        picker.querySelector("[data-totals]").textContent=!company.value?"Selecione uma empresa.":
            "A receber "+money(credit)+" · A pagar "+money(due)+" · Diferença "+money(credit-due);
        for(const input of picker.querySelectorAll("[data-title]")){
            input.checked=seen.has(input.dataset.title);
            input.disabled=!input.checked && add.disabled;
        }
    }
    function render(reload=false) {
        const active=items.filter(x=>x.Company===company.value);
        if(reload){
            for(const [key,group] of [["client","A receber"],["supplier","A pagar"],["source",null]]){
                const select=filters[key];
                select.length=1;
                const values=active.filter(x=>!group||x.Kind===group).map(x=>group?x.Party:x.Source);
                for(const name of [...new Set(values)].sort())select.add(new Option(name,name));
            }
        }
        const term=search(filters.q.value);
        for(const box of picker.querySelectorAll("[data-titles]")){
            box.replaceChildren();
            const kind=box.dataset.titles;
            const party=kind==="A pagar"?filters.supplier.value:filters.client.value;
            for(const t of active){
                const day=t[filters.period.value];
                if(t.Kind!==kind || party && party!==t.Party || filters.source.value && filters.source.value!==t.Source ||
                    filters.from.value && day<filters.from.value || filters.to.value && day>filters.to.value ||
                    !search([t.Document,t.Party,t.Name].join(" ")).includes(term))continue;
                const label=document.createElement("label");
                const check=document.createElement("input");
                check.type="checkbox";
                check.dataset.title=t.Id;
                check.addEventListener("change",()=>{
                    if(check.checked && !selected().has(t.Id)){
                        if(add.disabled)return;
                        add.click();
                        const row=rows.lastElementChild;
                        field(row,"titulo").value=t.Id;
                        field(row,"valor").value=t.Balance;
                        check.focus({preventScroll:true});
                    }else if(!check.checked)selected().get(t.Id)?.querySelector("[data-remove-row]").click();
                    refresh();
                });
                const span=document.createElement("span");
                span.textContent=t.Name+" · "+t.Party+" · "+t.Due.split("-").reverse().join("/")+" · "+money(cents(t.Balance));
                label.append(check,span);
                box.append(label);
            }
            if(!box.children.length)box.textContent=company.value?"Nenhum título para estes filtros.":"Escolha a empresa acima.";
        }
        refresh();
    }
    for(const filter of Object.values(filters))filter.addEventListener("input",()=>render());
    function clear() { for(const remove of rows.querySelectorAll("[data-remove-row]"))remove.click();refresh(); }
    company.addEventListener("change",()=>{clear();render(true);});
    picker.querySelector("[data-clear-selection]").addEventListener("click",clear);
    picker.querySelector("[data-clear-filters]").addEventListener("click",()=>{
        for(const el of Object.values(filters))el.value="";
        filters.period.value="Due";
        render();
    });
    rows.addEventListener("input",refresh);
    rows.addEventListener("change",refresh);
    new MutationObserver(refresh).observe(rows,{childList:true});
    render(true);
}
