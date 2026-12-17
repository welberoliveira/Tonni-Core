import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readdir,readFile } from "node:fs/promises";
import { join } from "node:path";
import { expansionProducts } from "../infra/products.mjs";

async function pickup(slug,email,origin,except=null) {
    const directory=join(process.env.TONNI_TEST_SENDER_DIR,"email",slug);
    for (let tries=0;tries<100;tries++) {
        for(const name of (await readdir(directory).catch(()=>[])).filter(n=>n.endsWith(".eml"))){
            const mail=await readFile(join(directory,name),"utf8");
            if(!mail.split(/\r?\n/).some(line=>line.startsWith("To: ") && line.includes(email)))continue;
            const [headers,...parts]=mail.split(/\r?\n\r?\n/);
            const body=/Content-Transfer-Encoding: base64/i.test(headers)?Buffer.from(parts.join(""),"base64").toString("utf8"):
                parts.join("\n").replace(/=\r?\n/g,"").replace(/=([a-f\d]{2})/gi,(_,hex)=>String.fromCharCode(parseInt(hex,16)));
            const host=new URL(origin);
            const origins=[host.origin,host.protocol+"//localhost:"+host.port];
            const url=body.split(/\s+/).find(value=>origins.some(base=>value.startsWith(base+"/"+slug+"/experimentar?etapa=confirmar#")));
            if(url && url!==except) return url;
        }
        await new Promise(r=>setTimeout(r,350));
    }
    throw Error("A mensagem de ativação não chegou à caixa de teste local de "+slug);
}

export async function verifyTrial({origin,call,js,until,go,screenshot}) {
    assert.equal(new URL(origin).hostname,"127.0.0.1");
    const q=JSON.stringify;
    const mobile=width=>call("Emulation.setDeviceMetricsOverride",{width,height:width<600?940:1010,mobile:width<600,deviceScaleFactor:1});
    const fits=()=>js("document.documentElement.scrollWidth<=innerWidth+1");
    const click=selector=>js("document.querySelector("+q(selector)+").click()");
    const post=async (selector,values,condition,label)=>{
        await js("(()=>{document.documentElement.dataset.busy='1';const form=document.querySelector("+q(selector)+");"+
            "for(const [name,value] of Object.entries("+q(values)+")){const el=form.elements[name];if(el.type==='checkbox')el.checked=value;else el.value=value;}"+
            "form.requestSubmit(form.querySelector('button'));})()");
        await until("!document.documentElement.dataset.busy && document.readyState==='complete' && ("+condition+")",label);
    };
    const nav=async (url,untilScript,label)=>{
        await js("document.documentElement.dataset.busy='1'");
        await call("Page.navigate",{url});
        await until("!document.documentElement.dataset.busy && document.readyState==='complete' && ("+untilScript+")",label);
    };
    const step=stage=>"!!document.querySelector('[data-trial-step="+stage+"]')";
    await mobile(1460);
    for(const slug of expansionProducts) {
        await go("/"+slug+"/login");
        assert.equal(await js("!!document.querySelector('[data-trial-link]')"),["oticas","contabilidade"].includes(slug));
        await click("[data-explore-link]");
        await until("document.readyState==='complete' && !!document.querySelector('[data-explore="+slug+"]')","Abrir demonstração de "+slug);
        assert.ok(await fits(),slug+" no desktop");
        assert.ok((await js("document.querySelectorAll('.xp-group li').length"))>0,slug+" sem recursos");
        await click("[data-next]");
        assert.ok(await js("!document.querySelector('[data-panel=\"1\"]').hidden"));
        await click("[data-play]");
        await click("[data-play]");
        assert.equal(await js("document.querySelector('[data-play]').innerText"),"Reproduzir");
        if(slug==="logistica") await screenshot("acesso-tour-logistica");
        await mobile(390);
        assert.ok(await fits(),slug+" no celular");
        if(slug==="logistica"){
            await click("[data-start-tour]");
            await until("!!document.querySelector('[data-close-tip]')","Boas-vindas na transportadora");
            await click("[data-close-tip]");
            assert.ok(await js("document.querySelector('[data-welcome]').hidden"));
        }
        if(slug==="editais") assert.equal(await js("document.querySelector('[data-pncp-origin]').href"),"https://www.gov.br/pncp/pt-br");
        if(slug==="advocacia"){
            await click("details.xp-group:has(p) summary");
            assert.ok(await js("!!document.querySelector('details.xp-group[open] p')"));
        }
        if(slug==="videoconferencia"){
            const result="document.querySelector('[data-room-result]').textContent";
            const initial=await js(result);
            await click("[data-random]");
            await js("document.querySelector('[data-room-form]').elements.papel.value='Organizador'");
            await click("[data-room-form] [type=submit]");
            assert.match(await js(result),/^Sala (?:[1-9]|1[0-5]) · Convidado (\d{4}) · usuario-\1 · Organizador$/);
            await js("document.getElementById('sala').scrollIntoView()");
            assert.ok(await fits(),"Prévia de sala no celular");
            await screenshot("acesso-sala-celular");
            await click("[data-room-form] [type=reset]");
            assert.equal(await js(result),initial);
            await js("(()=>{const e=document.querySelector('[data-room-form]').elements;e.nome.value='<Ana>';e.identificador.value='ana-02';})()");
            await click("[data-room-form] [type=submit]");
            assert.equal(await js(result),"Sala 1 · <Ana> · ana-02 · Participante");
            assert.equal(await js("location.search"),"");
        }
        if(slug==="oticas") {
            await screenshot("acesso-tour-otica-celular");
            for(const value of ["nao-encontrar-099","laboratorio"]){
                await js("(()=>{const el=document.querySelector('[data-resource-search]');el.value="+q(value)+";el.dispatchEvent(new Event('input'));})()");
                assert.equal(await js("document.querySelector('[data-no-results]').hidden"),value==="laboratorio");
            }
            await click("[data-start-tour]");
            await until("document.querySelector('[data-tour]')?.dataset.auto==='sim'","Modo de demonstração");
            await click("[data-scene='0']");
            await click("[data-tour-language]");
            assert.equal(await js("document.querySelector('[data-panel]:not([hidden]) h2').textContent"),"Schedule a visit");
            assert.ok(await fits(),"Demonstração em inglês");
            await click("[data-tour-language]");
            assert.equal(await js("document.querySelector('[data-tour]').lang"),"pt-BR");
            await js("document.getElementById('planos').scrollIntoView()");
            await screenshot("acesso-planos-celular");
        }
        await mobile(1460);
    }
    console.log("Exemplos no Chrome · boas-vindas, dúvidas, tour bilíngue, link do PNCP e prévia de sala com dois perfis.");
    console.log("Apresentação no Chrome · sete módulos, exemplos, pesquisa sem acentos, planos e navegação a 390 px.");
    for(const slug of ["oticas","contabilidade"]){
        await call("Network.clearBrowserCookies");
        const email="avaliacao-"+randomUUID().slice(0,10)+"@example.test";
        const business=slug==="oticas"?"Ótica Estação":"Escritório Estação";
        const input={nome:"Carla Teste",empresa:business,email,aceito:true};
        await mobile(390);
        await go("/"+slug+"/experimentar?plano=Completo");
        assert.equal(await js("document.querySelector('[name=plano]').value"),"Completo");
        if(slug==="contabilidade"){
            await post("[data-trial-start]",{...input,documento:"11111111000111"},"document.querySelector('[role=alert]')?.innerText.includes('CNPJ')","Recusar documento inválido");
            input.documento="11.222.333/0001-81";
        }else {
            assert.ok(await fits());
            await screenshot("acesso-cadastro-celular");
        }
        await post("[data-trial-start]",input,step("enviado"),"Cadastro sem telefone");
        let link=await pickup(slug,email,origin);
        if(slug==="oticas"){
            await post("[data-resend]",{},step("enviado"),"Reenviar confirmação");
            link=await pickup(slug,email,origin,link);
            await screenshot("acesso-email-celular");
        }
        await nav(link,"!!document.querySelector('[data-link-review] button:not(:disabled)')","Ler convite em fragmento");
        assert.equal(await js("location.hash"),"");
        await post("[data-link-review]",{},step("revisar"),"Revisar solicitação");
        assert.ok(await js("document.body.innerText.includes("+q(business)+")"));
        const pwd=randomUUID();
        if(slug==="oticas"){
            await post("[data-trial-confirm]",{senha:pwd,confirmar:"diferente-"+pwd,aceito:true},"!!document.querySelector('[role=alert]')","Não aceitar senhas diferentes");
            assert.equal(await js("document.querySelector('[name=senha]').value"),"");
        }
        await post("[data-trial-confirm]",{senha:pwd,confirmar:pwd,aceito:true},step("ativado"),"Ativar conta isolada");
        if(slug==="oticas") await screenshot("acesso-ativado-celular");
        await go("/"+slug+"/login?voltar="+encodeURIComponent("/"+slug+"/assinatura"),"!!document.querySelector('[name=usuario]')");
        await post(".identity-card form",{usuario:email,senha:pwd},"!!document.querySelector('[data-subscription]')","Entrar com o e-mail verificado");
        assert.ok(await fits(),"Plano a 390 px");
        assert.equal(await js("document.querySelector('[data-subscription] .xp-over').textContent.split(' · ').at(-1)"),business,"Empresa da ficha de assinatura");
        assert.ok(await js("document.querySelector('[data-subscription-history]').textContent.includes('Aceite da avaliação')"),"Aceite na empresa ativa");
        if(slug==="contabilidade"){
            await post("[data-estimate]",{clientes:"11",plano:"Completo"},"document.querySelector('[data-estimated-total]')?.innerText.includes('220,00')","Segunda faixa de clientes");
            await mobile(1450);
            await screenshot("acesso-previsao");
        }
        await post("[data-payment]",{escolha:"Fatura"},"document.querySelector('[data-payment] select')?.value==='Fatura'","Salvar preferência");
        await post("[data-subscription-action]",{comando:"exportar",confirmar:true},"!!document.querySelector('[data-pending]')","Solicitar exportação");
        if(slug==="oticas") {
            await js("document.querySelector('[data-subscription-action]').scrollIntoView({block:'center'})");
            await screenshot("acesso-pedido-celular");
        }
        await post("[data-subscription-action]",{confirmar:true},"!document.querySelector('[data-pending]') && document.querySelector('[data-subscription-history]')?.innerText.includes('retirada')","Retirar a solicitação");
        await nav(origin+"/"+slug+"/","(location.pathname==="+q("/"+slug+"/gestao")+" || location.pathname==="+q("/"+slug+"/")+") && !!document.querySelector('.context-card')","Abrir painel da empresa");
        assert.equal(await js("document.querySelector('.context-card')?.textContent.includes("+q(business)+")"),true,"Empresa da área de trabalho");
        assert.ok(await js("!document.body.innerText.includes('Grupo Horizonte')"),"Área de trabalho isolada");
        await call("Network.clearBrowserCookies");
        console.log("Avaliação no Chrome · "+slug+" · e-mail em disco local, senha, acesso isolado, preferência, solicitação, retirada e histórico.");
    }
    await mobile(1440);
    for(const slug of ["logistica","advocacia"]){
        await call("Network.clearBrowserCookies");
        const senha=process.env.TONNI_DEMO_ADMIN_PASSWORD;
        assert.ok(senha,"Informe a senha fictícia da homologação local.");
        await go("/"+slug+"/login?voltar="+encodeURIComponent("/"+slug+"/assinatura"),"!!document.querySelector('[name=usuario]')");
        await post(".identity-card form",{usuario:"admin",senha},"!!document.querySelector('[data-subscription]')","Acesso à assinatura de "+slug);
        assert.ok(await js("!!document.querySelector('[data-subscription]')"));
    }
    console.log("Assinatura no Chrome · matriz de Logística e Advocacia, previsão para onze clientes em Contabilidade e histórico sem cobrança.");
}
