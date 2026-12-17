"use strict";

(() => {
    const area=document.querySelector("[data-office-invoices]");
    if(area){
        area.querySelector("[data-office-print]")?.addEventListener("click",()=>window.print());
        area.querySelector("[data-show-certificate]")?.addEventListener("change",e=>{
            area.querySelector("[name=senhaCertificado]").type=e.target.checked?"text":"password";
        });
        const search=area.querySelector("[data-invoice-search]");
        const owner=search?.elements.namedItem("empresa");
        if(owner){
            const issuer=search.elements.namedItem("emitente");
            function limit(){
                for(const option of issuer.options){
                    option.disabled=option.hidden=!!(option.value && owner.value && option.dataset.owner!==owner.value);
                    if(option.selected && option.disabled)issuer.value="";
                }
            }
            owner.addEventListener("change",limit);
            limit();
        }
    }
    const wizard=document.querySelector("[data-notes-wizard]");
    if(!wizard)return;
    const form=wizard.closest("form");
    const choices=JSON.parse(wizard.querySelector("[data-office-choices]").textContent);
    const el=name=>form.elements.namedItem("f."+name);
    const value=name=>el(name)?.value.trim()||"";
    const find=(items,id)=>items.find(item=>item.id===id);
    const findCompany=()=>find(choices.companies,value("empresa"));
    if(wizard.dataset.notesWizard==="emitente"){
        el("empresa")?.addEventListener("change",()=>{
            const company=findCompany();
            if(!company)return;
            for(const [key,suggestion] of Object.entries({nome:company.name,cnpj:company.document,municipal:company.municipal,
                regime:company.regime})){
                const control=el(key);
                if(!control.options || [...control.options].some(o=>o.value===suggestion))control.value=suggestion??"";
            }
        });
        return;
    }

    const search=wizard.querySelector("[data-find-customer]");
    const link=wizard.querySelector("[data-edit-issuer]");
    const base=link.getAttribute("href");
    const products=form.querySelector('[data-os-group="itensNota"]');
    const summary=wizard.querySelector("[data-invoice-preview]");
    const cash=new Intl.NumberFormat("pt-BR",{style:"currency",currency:"BRL"});
    const normal=value=>(value||"").normalize("NFD").replace(/[\u0300-\u036f]/g,"").toLowerCase().replace(/[.\s\/-]/g,"");
    const customers=new Map(choices.customers.map(item=>[item.id,item]));
    const profiles=new Map(choices.issuers.map(item=>[item.id,item]));
    const steps=wizard.querySelector("[data-steps]");
    const checks=["Emitente","Destinatário","Operação","Valor"].map((name,i)=>{
        const button=document.createElement("button");
        button.type="button";
        button.textContent=(i+1)+" · "+name;
        button.addEventListener("click",()=>el(["emitente","cliente","descricao","valor"][i])?.focus());
        steps.append(button);
        return button;
    });
    function filter(select,items,term=""){
        let count=0;
        for(const option of select.options){
            if(!option.value)continue;
            const entry=items.get(option.value);
            const outside=!entry || (value("empresa")!=="" && entry.owner!==value("empresa"));
            if(outside && option.selected)select.value="";
            const hidden=outside || !!(term && !option.selected && !normal(entry.name+" "+entry.document).includes(term));
            option.disabled=option.hidden=hidden;
            if(!hidden)count++;
        }
        return count;
    }
    let lastMode=null;
    function update(){
        filter(el("emitente"),profiles);
        const found=filter(el("cliente"),customers,normal(search.value));
        wizard.querySelector("[data-customer-result]").textContent=found===0?"Nenhum destinatário encontrado.":found+" na lista de destinatários";
        const issuer=profiles.get(value("emitente"));
        const client=customers.get(value("cliente"));
        link.hidden=!issuer;
        if(issuer)link.href=base+"/"+issuer.id;
        const goods=["NF-e","NFC-e"].includes(value("tipo"));
        for(const key of ["modalidade","frete"]){
            const control=el(key);
            control.disabled=control.closest("label").hidden=!goods;
        }
        if(goods!==lastMode)products.open=goods;
        lastMode=goods;
        products.hidden=!goods;
        products.querySelectorAll("[data-grid-row] input").forEach(input=>input.disabled=!goods);
        const net=Number(value("valor"));
        const discount=Number(value("desconto"));
        const lines=[...products.querySelectorAll("[data-grid-row]")];
        const gross=lines.reduce((sum,row)=>{
            const number=key=>Number(row.querySelector('[name$=".'+key+'"]').value);
            return sum+Math.round(number("quantidade")*number("unitario")*100);
        },0);
        const expected=(gross+Math.round(Number(value("frete"))*100)-Math.round(discount*100))/100;
        const validAmount=net>0 && (!goods || Math.round(net*100)===Math.round(expected*100));
        const complete=[!!issuer,!!client?.document,!!(value("data") && value("nome") &&
            (goods?lines.length && value("modalidade"):value("descricao"))),validAmount];
        checks.forEach((step,i)=>{
            step.dataset.ok=String(complete[i]);
            step.setAttribute("aria-label",step.textContent+(complete[i]?" preenchido":" pendente"));
        });
        summary.textContent=complete.filter(Boolean).length+"/4 etapas preenchidas · "+(issuer?.environment||"Selecione o estabelecimento")+
            " · "+(goods?"Produtos "+cash.format(gross/100)+" · Líquido calculado "+cash.format(expected):
                "Bruto "+cash.format(net+discount)+" · Líquido "+cash.format(net))+
            (goods && !validAmount?" · Revise o valor da nota.":"");
    }
    search.addEventListener("input",()=>{
        if(search.value && el("cliente").value)el("cliente").value="";
    });
    form.addEventListener("change",update);
    form.addEventListener("input",update);
    new MutationObserver(update).observe(products.querySelector("[data-grid-rows]"),{childList:true});
    update();
})();
