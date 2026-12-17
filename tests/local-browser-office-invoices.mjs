import assert from "node:assert/strict";
import {openExpansionPage} from "./local-browser-expansion.mjs";
import {officeDocument} from "./local-http-office-invoices.mjs";

export async function verifyOfficeInvoices(browser) {
    const {js,until,screenshot}=browser;
    for(const product of ["contabilidade","advocacia"]){
        const {session,root,size,q,fits,click,set,id,navigate,inspect,send,create,action}=await openExpansionPage(browser,product);
        const books=product==="contabilidade";
        const who=books?"contabil":"juridico";
        const form="[data-expansion-form]";
        const wizard="[data-notes-wizard]";
        const board=root+"/central-emissao";
        const mark="Nota "+Date.now().toString(36);
        const cnpj=officeDocument();
        const day="2026-10-10";
        const issue="emitentes-notas", notes="notas-escritorio";
        const text=s=>"document.body.innerText.includes("+q(s)+")";
        const change=async(name,value)=>{
            const control=form+' [name="f.'+name+'"]';
            await set(control,value);
            await js("document.querySelector("+q(control)+").dispatchEvent(new Event('change',{bubbles:true}))");
        };
        await size(1366,942);
        const company=books?id(await create("empresas",{nome:"Empresa "+mark,cnpj,regime:"Simples Nacional",municipal:"12345"})):"";
        const source=books?{empresa:company}:{};
        const customerName="Pessoa "+mark;
        const customer=id(await create(books?"terceiros":"clientes",{...source,nome:customerName,documento:"52998224725",
            email:"destino@example.test",...(books?{tipo:"Ambos",pessoa:"Física",uf:"MG"}:{telefone:"0000-0000"})}));
        if(books){
            await navigate(board+"?empresa="+company);
            await click('[href*="emitentes-notas/novo?empresa="]');
            await until("!!document.querySelector("+q(wizard)+") && document.readyState==='complete'","Emitente pela carteira");
            assert.equal(await js("document.querySelector('[name=\"f.cnpj\"]').value"),cnpj);
        }else await navigate(root+"/"+issue+"/novo");
        await click('[name="f.clienteEmail"]');
        await click('[name="f.mensal"]');
        const profile=await send(form,{...source,nome:"Prestador "+mark,cnpj,regime:"Simples Nacional",municipio:"3106200",municipal:"12345",
            item:"14.01",codigoServico:"140101",iss:"2.5",ie:"0623079040081",serie:"1",modo:"Homologação",ambiente:"Homologação",
            contador:"contabil@example.test",remetente:"consulta@example.test"},"Ativo");
        const issuer=id(profile);
        assert.ok(await js("!!document.querySelector('[name=senhaCertificado][type=password]')"));
        await click(".oi-verify summary");
        await click("[data-show-certificate]");
        assert.ok(await js("!!document.querySelector('[name=senhaCertificado][type=text]')"));
        await click("[data-show-certificate]");
        if(!books)await screenshot("notas-configuracao");
        await navigate(board+"?emitente="+issuer);
        await click('[data-quick-note] a[href*="tipo=NFS-e"]');
        await until("document.readyState==='complete' && !!document.querySelector('[data-notes-wizard]')","NFS-e rápida");
        assert.equal(await js("document.querySelector('[name=\"f.emitente\"]').value"),issuer);
        if(books)assert.equal(await js("document.querySelector('[name=\"f.empresa\"]').value"),company);
        await set("[data-find-customer]",mark);
        await js("document.querySelector('[data-find-customer]').dispatchEvent(new Event('input',{bubbles:true}))");
        await change("cliente",customer);
        await change("data",day);
        await change("nome",mark);
        await change("descricao","Conferência de serviços");
        await change("valor","157.50");
        assert.ok(await js(text("4/4 etapas preenchidas")));
        assert.ok(await js("document.querySelector('[data-os-group=itensNota]').hidden"));
        if(books){
            await size(390,844);
            assert.ok(await fits(),"Assistente de notas em 390 px");
            await screenshot("notas-rapida-celular");
        }
        const note=await send(form,{},"Pendente");
        await action("conferir-nota",{},"Conferida");
        assert.equal((await inspect(note)).record.state,"Conferida");
        assert.ok(await js(text("Conferir XML de homologação")));
        await action("erro-nota",{motivo:"Ajustar discriminação"},"Erro");
        await navigate(note+"/editar");
        await send(form,{descricao:"Conferência revisada"},"Pendente");
        await action("conferir-nota",{},"Conferida");
        await action("retorno-nota",{numero:"951",emitidaEm:day,protocolo:"Teste de retorno externo"},"Emitida");
        const issued=await inspect(note);
        assert.equal(issued.fields.numero,"951");
        assert.equal(issued.fields.descricao,"Conferência revisada");
        assert.equal(issued.fields.situacao,"Emitida");
        for(const [dest,mail] of [["cliente","destino"],["contador","contabil"]]){
            const draft=await session.request(note+"?handler=MensagemNota&destino="+dest);
            assert.equal(draft.status,200);
            assert.ok(draft.html.includes("X-Unsent: 1") && draft.html.includes("To: "+mail+"@example.test"));
        }
        if(!books){
            await size(390,844);
            assert.ok(await fits(),"Retorno jurídico no celular");
            await screenshot("notas-retorno-celular");
        }
        await size(1366,942);
        const filter=board+"?mes=2026-10&emitente="+issuer+"&ambiente=Homologa%C3%A7%C3%A3o";
        await navigate(filter);
        assert.equal(await js("document.querySelectorAll('[data-note-row]').length"),1);
        assert.ok(await js(text("157,50")));
        await screenshot("notas-painel-"+who);
        const email=await session.request(filter+"&saida=contador");
        assert.equal(email.status,200);
        assert.ok(email.html.includes("To: contabil@example.test") && email.html.includes("notas.csv"));
        const csv=await session.request(filter+"&saida=csv");
        assert.ok(csv.html.includes(mark) && csv.html.includes("951") && csv.html.includes("157,50"));
        await navigate(note);
        await action("cancelamento-nota",{cancelamento:"Cancelamento fictício",motivo:"Devolução informada"},"Cancelada");
        await navigate(filter+"&situacao=Cancelada");
        assert.ok(await js(text(mark)+" && !document.querySelector('[data-invoice-totals]').textContent.includes('157,50')"));
        if(books){
            await click('[data-quick-note] a[href*="tipo=NF-e"]');
            await until("!!document.querySelector('[data-notes-wizard]') && !document.querySelector('[data-os-group=itensNota]').hidden","NF-e");
            await change("cliente",customer);
            await change("modalidade","Emitente");
            await click("[data-os-group=itensNota] [data-add-row]");
            for(const [name,value] of Object.entries({codigo:"P01",produto:"Produto fictício",quantidade:"2",unitario:"40"}))
                await set('[name="g.itensNota.0.'+name+'"]',value);
            await change("frete","5");
            await change("desconto","2.5");
            await change("valor","82.50");
            await change("nome","Mercadorias "+mark);
            await change("data",day);
            assert.ok(await js(text("82,50")));
            await js("document.querySelector('[data-os-group=itensNota]').scrollIntoView({block:'center'})");
            await screenshot("notas-produtos");
            const productNote=await send(form,{},"Pendente");
            await action("conferir-nota",{},"Conferida");
            assert.equal((await inspect(productNote)).fields.frete,"5");
        }
        console.log("Notas no Chrome · "+product+" · cadastro, emissão rápida, erro, correção, retorno externo, rascunhos de e-mail, CSV e cancelamento.");
    }
    console.log("Produtos no Chrome · empresa, destinatário, composição, frete e desconto com total de 82,50.");
}
