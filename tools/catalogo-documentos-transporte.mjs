// Controle local. O protocolo informado pelo operador não equivale ao envio à SEFAZ.
export function configureFreightDocuments({menu,pages}) {
    const field=(id,label,type="text",required=false,extra={})=>({id,label,type,required,...extra});
    const req=(id,label)=>field(id,label,"text",true);
    const ref=(id,label,source,required=true)=>field(id,label,"reference",required,{source});
    const option=(id,label,values,required=true)=>field(id,label,"select",required,{values});
    const num=(id,label,min=0,max=999999999,step=1,required=true)=>field(id,label,"number",required,{min,max,step});
    const cash=(id,label,required=false)=>num(id,label+" (R$)",0,999999999.99,0.01,required);
    const calc=(id,label)=>field(id,label,"text",false,{calculated:true});
    const date=(id,label)=>field(id,label,"date",true);
    const action=(id,name,states,fields=[])=>({id,name,states,fields});
    const services=["Normal","Subcontratação","Redespacho","Redespacho intermediário","Vinculado a multimodal"];
    const modes=["Rodoviário","Aéreo","Aquaviário","Ferroviário"];
    const cteModes=[...modes,"Dutoviário","Multimodal"];
    const shipModes=["Frete para terceiros","Carga própria","Frete com CT-e globalizado"];
    const tax=[option("cst","CST ICMS",["00","20","40","41","51","60","90","SN"]),num("aliquota","Alíquota ICMS (%)",0,100,0.01,false)];
    const uf="AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".split(" ");
    const journey=["Origem","Destino"].flatMap(side=>[
        option("uf"+side,"UF de "+side.toLowerCase(),uf),
        req("ibge"+side,"Código IBGE de "+side.toLowerCase()),
        req("municipio"+side,"Município de "+side.toLowerCase())]);
    const config=[ref("cadastro","Cadastro fiscal da filial","cadastro-fiscal",false),req("nome","Nome do estabelecimento"),req("cnpj","CNPJ do emitente"),
        option("ambiente","Ambiente",["Homologação","Produção"]),num("serie","Série",0,999),
        num("ultimo","Último número já emitido",0,999999999),field("rntrc","RNTRC da empresa")];
    const columns=["nome","cnpj","ambiente","serie","ultimo"];
    const setup=(name,fields)=>({name,columns,create:true,initial:"Ativo",mutable:["Ativo"],fields:[...config,...fields]});
    menu.push(["Documentos do transporte",["painel-cte","conhecimentos","faixas-cte","perfil-cte","painel-mdfe","manifestos","perfil-mdfe"]]);
    pages["painel-cte"]={name:"Painel de CT-e",fields:[]};
    pages["painel-mdfe"]={name:"Painel de MDF-e",fields:[]};
    pages["perfil-cte"]=setup("Parâmetros de CT-e",[
        ...tax,req("cfopLocal","CFOP estadual"),req("cfopFora","CFOP interestadual"),req("natureza","Natureza da operação"),
        option("modal","Modal padrão",cteModes),option("servico","Tipo de serviço",services),
        field("obs","Texto padrão do DACTE","textarea")]);
    pages["perfil-mdfe"]=setup("Parâmetros de MDF-e",[
        option("operacao","Transporte habitual",shipModes),
        option("transportador","Tipo de transportador",["Não se aplica","ETC","TAC","CTC"]),
        option("modal","Modal padrão",modes),option("unidade","Unidade de peso",["kg","t"]),
        field("obs","Informações complementares do manifesto","textarea")]);
    const context=[calc("cnpjEmissor","CNPJ do emitente"),calc("ambiente","Ambiente"),calc("serie","Série")];
    const response=[req("protocolo","Protocolo externo"),date("retornoEm","Data do retorno")];
    const reason=field("motivo","Motivo","textarea",true);
    const draft=["Rascunho","Rejeitado"];
    const profile=mdfe=>ref("perfilFiscal",mdfe?"Estabelecimento e série do MDF-e":"Estabelecimento e série do CT-e",mdfe?"perfil-mdfe":"perfil-cte");
    pages["faixas-cte"]={name:"Inutilização de números de CT-e",create:true,initial:"Rascunho",mutable:["Rascunho"],
        columns:["nome","ambiente","serie","inicio","fim","protocolo"],
        fields:[req("nome","Referência"),profile(false),num("ano","Ano",2000,2099),num("inicio","Número inicial",1),
            num("fim","Número final",1),field("justificativa","Justificativa (15 a 255 caracteres)","textarea",true),
            ...context,calc("protocolo","Protocolo informado"),calc("retornoEm","Data do retorno")],
        actions:[action("inutilizacao-externa","Registrar inutilização externa",["Rascunho"],response)]};
    const document=(name,mdfe,details,grid)=>({
        name,create:true,initial:"Rascunho",mutable:draft,columns:["nome","data","ambiente","serie","numero","situacao"],
        fields:[req("nome","Referência"),profile(mdfe),ref("entrega","Romaneio vinculado","entregas",false),date("data","Data da operação"),...details,...journey,
            ref("veiculo","Veículo da frota","frota",false),field("placa","Placa"),option("ufVeiculo","UF do veículo",uf,false),
            field("rntrc","RNTRC"),ref("condutor","Condutor da frota","motoristas",false),
            field("motorista","Nome do motorista"),field("cpf","CPF do motorista"),
            cash("carga","Valor da carga",true),num("peso","Peso bruto",0.0001,999999999,0.0001),
            field("obs","Informações complementares","textarea"),...context,calc("situacao","Situação"),
            calc("numero","Número"),calc("chave","Chave de acesso"),calc("protocolo","Protocolo informado"),
            calc("retornoEm","Data do retorno"),calc("evento","Protocolo do evento"),calc("eventoEm","Data do evento"),calc("motivo","Justificativa ou rejeição")],
        grids:[{id:"documentosCarga",title:"Documentos transportados",limit:50,fields:grid}],
        actions:[action("revisar-transporte","Conferir prévia",draft),
            action("reabrir-transporte","Voltar ao rascunho",["Conferido"]),
            action("rejeicao-transporte","Registrar rejeição externa",["Conferido"],[reason]),
            action("autorizar-transporte","Registrar autorização externa",["Conferido"],[req("chave","Chave de acesso"),...response]),
            action("cancelar-transporte","Registrar cancelamento externo",["Autorizado"],[req("evento","Protocolo de cancelamento"),date("eventoEm","Data do cancelamento"),reason]),
            ...(mdfe?[action("encerrar-manifesto","Registrar encerramento externo",["Autorizado"],[req("evento","Protocolo de encerramento"),date("eventoEm","Data do encerramento")])]:[])]
    });
    pages.conhecimentos=document("Conhecimentos de transporte",false,[
        option("modelo","Modelo",["57"]),option("tipo","Tipo de CT-e",["Normal","Complementar","Anulação","Substituto"]),
        option("servico","Tipo de serviço",services),option("modal","Modal",cteModes),
        option("tomador","Tomador",["Remetente","Expedidor","Recebedor","Destinatário","Outros"]),
        ref("remetente","Remetente","depositantes"),ref("destinatario","Destinatário","depositantes"),
        ref("expedidor","Expedidor","depositantes",false),ref("recebedor","Recebedor","depositantes",false),
        field("outroTomador","Outro tomador"),req("cfop","CFOP"),req("natureza","Natureza da operação"),
        req("produto","Produto predominante"),num("volumes","Volumes",1),cash("frete","Frete",true),
        cash("pedagio","Pedágio"),cash("outros","Outros"),calc("totalFrete","Total dos serviços"),
        ...tax,cash("base","Base do ICMS"),cash("icms","ICMS informado")],
        [req("chaveDocumento","Chave da NF-e"),field("descricao","Descrição")]);
    pages.manifestos=document("Manifestos de carga",true,[
        option("operacao","Transporte",shipModes),option("modal","Modal",modes),option("unidade","Peso informado em",["kg","t"])],
        [{...ref("conhecimento","CT-e autorizado","conhecimentos",false),states:["Autorizado"]},field("chaveDocumento","Chave de NF-e para carga própria")]);
}
