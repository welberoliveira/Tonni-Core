// A prévia auxilia o preenchimento. Vínculos e eventos fiscais são conferidos novamente no servidor.
(() => {
    document.querySelectorAll("[data-fd-print]").forEach(button=>button.addEventListener("click",()=>window.print()));
    const auto=document.querySelector("[data-fd-pause]");
    if(auto?.dataset.fdPause==="0"){
        let dirty=false;
        const filter=document.querySelector("[data-fd-filters]");
        filter?.addEventListener("input",()=>dirty=true);
        filter?.addEventListener("change",()=>dirty=true);
        setInterval(()=>{
            if(!dirty && !document.hidden && document.hasFocus() && document.activeElement===document.body &&
                !window.getSelection()?.toString() && !document.querySelector("dialog[open]"))location.reload();
        },30000);
    }
    const assist=document.querySelector("[data-fd-editor]");
    if(!assist)return;
    const form=assist.closest("form");
    const {profiles,trucks,drivers,issuers,invoices}=JSON.parse(assist.querySelector("[data-fd-choices]").textContent);
    const field=name=>form.elements.namedItem("f."+name);
    const read=name=>field(name)?.value||"";
    const set=(name,value)=>{if(field(name))field(name).value=value??""};
    const choices=(items,name)=>items.find(item=>item.id===read(name))?.fields;
    const profile=()=>choices(profiles,"perfilFiscal");
    const output=assist.querySelector("[data-fd-profile]");
    const query=assist.querySelector("[data-fd-query]");
    const result=assist.querySelector("[data-fd-result]");
    const info=assist.querySelector("[data-fd-info]");
    const fmt=new Intl.NumberFormat("pt-BR",{style:"currency",currency:"BRL"});
    const price=assist.querySelector("[data-fd-price]");
    const toll=name=>Math.round((Number(read(name))||0)*100);
    const preview=()=>{
        if(!price)return;
        price.textContent="Serviços · "+fmt.format((toll("frete")+toll("pedagio")+toll("outros"))/100);
        const tax=toll("base")*toll("aliquota")/10000;
        assist.querySelector("[data-fd-tax]").textContent=read("base") && read("aliquota")
            ?"Base × alíquota · "+fmt.format(Math.round(tax)/100):"";
    };
    const showInvoices=()=>{
        if(!query)return;
        const term=query.value.trim().toLocaleLowerCase("pt-BR");
        const env=profile()?.ambiente;
        const freight=!!field("operacao") && read("operacao")!=="Carga própria";
        const matches=invoices.filter(item=>(!env||item.environment===env) &&
            [item.key,item.issuer,item.recipient].some(value=>value.toLocaleLowerCase("pt-BR").includes(term)));
        result.replaceChildren(new Option("Selecione uma nota",""));
        for(const row of matches.slice(0,80))result.add(new Option(Number(row.key.slice(25,34))+" · "+row.issuer+" · "+row.environment,row.key));
        result.disabled=query.disabled=assist.querySelector("[data-fd-add]").disabled=freight;
        info.textContent=freight?"Adicione os CT-es em Documentos transportados.":matches.length>80
            ?"Exibindo 80 de "+matches.length+" notas. Refine a busca.":matches.length+" nota(s) na seleção.";
    };
    const cfop=(replace=false)=>{
        if(!profile() || !field("cfop") || !read("ufOrigem") || !read("ufDestino"))return;
        if(replace || !read("cfop") || field("cfop").dataset.auto===read("cfop")){
            set("cfop",profile()[read("ufOrigem")===read("ufDestino")?"cfopLocal":"cfopFora"]);
            field("cfop").dataset.auto=read("cfop");
        }
    };
    const apply=()=>{
        const data=profile();
        if(!data)return;
        for(const key of ["modal","rntrc","natureza","servico","cst","aliquota","obs","operacao","unidade"])set(key,data[key]);
        cfop(true);
        showInvoices();
        preview();
    };
    const showProfile=()=>{
        if(!output)return;
        const data=profile();
        output.textContent=data?data.ambiente+" · Série "+data.serie+" · Número anterior "+data.ultimo:"Selecione o estabelecimento e a série.";
        showInvoices();
    };
    field("cadastro")?.addEventListener("change",()=>{
        const selected=choices(issuers,"cadastro");
        if(selected){set("nome",selected.razao);set("cnpj",selected.cnpj)}
    });
    field("perfilFiscal")?.addEventListener("change",()=>{
        showProfile();
        if(assist.dataset.fdNew==="1" && !form.dataset.fdEdited)apply();
    });
    assist.querySelector("[data-fd-apply]")?.addEventListener("click",apply);
    field("veiculo")?.addEventListener("change",()=>set("placa",choices(trucks,"veiculo")?.placa));
    field("condutor")?.addEventListener("change",()=>{
        const driver=choices(drivers,"condutor");
        set("motorista",driver?.nome);set("cpf",driver?.cpf);
    });
    for(const name of ["ufOrigem","ufDestino"])field(name)?.addEventListener("change",()=>cfop());
    field("operacao")?.addEventListener("change",showInvoices);
    query?.addEventListener("input",showInvoices);
    query?.addEventListener("keydown",event=>{if(event.key==="Enter"){event.preventDefault();result.focus()}});
    assist.querySelector("[data-fd-add]")?.addEventListener("click",()=>{
        const note=invoices.find(i=>i.key===result.value);
        if(!note){info.textContent="Selecione uma NF-e da lista.";return}
        const grid=form.querySelector('[data-os-group="documentosCarga"]');
        const fields=()=>[...grid.querySelectorAll('[data-grid-row] [name$=".chaveDocumento"]')];
        if(fields().some(input=>input.value===note.key)){info.textContent="Esta nota já está na carga.";return}
        const empty=()=>fields().find(input=>!input.value && !input.closest("fieldset").querySelector("select")?.value);
        if(!empty())grid.querySelector("[data-add-row]").click();
        const target=empty();
        if(!target){info.textContent="A carga já atingiu o limite de linhas.";return}
        target.value=note.key;
        grid.open=true;
        if(!read("destinatario") && note.customer)set("destinatario",note.customer);
        if(!read("remetente") && note.sender)set("remetente",note.sender);
        info.textContent="Nota vinculada. Confira os participantes e a carga antes de salvar.";
    });
    form.addEventListener("input",event=>{
        if(["modal","rntrc","natureza","servico","cst","aliquota","obs","operacao","unidade","cfop"].some(key=>field(key)===event.target))
            form.dataset.fdEdited="1";
        preview();
    });
    showProfile();
    if(assist.dataset.fdNew==="1")apply();
    preview();
})();
