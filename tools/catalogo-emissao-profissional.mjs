// Notas preparadas pelo escritório. O retorno da autoridade emissora é registrado à parte.
export function configureOfficeInvoices(domain, accounting) {
    const field=(id,label,type="text",required=false,extra={})=>({id,label,type,required,...extra});
    const text=(id,label,required=false)=>field(id,label,"text",required);
    const ref=(id,label,source)=>field(id,label,"reference",true,{source});
    const select=(id,label,values,required=true)=>field(id,label,"select",required,{values});
    const calc=(id,label)=>field(id,label,"text",false,{calculated:true});
    const money=(id,label,required=false)=>field(id,label,"number",required,{min:required?0.01:0,max:999999999.99,step:0.01});
    const company=accounting?[ref("empresa","Empresa da carteira","empresas")]:[];
    domain.menu.push(["Emissão e notas",["central-emissao","notas-escritorio","emitentes-notas"]]);
    domain.pages["central-emissao"]={name:accounting?"Caixa fiscal e emissão rápida":"Painel de notas",fields:[]};
    domain.pages["emitentes-notas"]={
        name:"Configuração fiscal",create:true,initial:"Ativo",mutable:["Ativo"],
        columns:["nome","cnpj","ambiente","modo"],
        fields:[...company,text("nome","Razão social",true),text("cnpj","CNPJ do emitente",true),
            select("ambiente","Ambiente",["Homologação","Produção"]),
            select("modo","Modo de emissão",["Homologação","MEI","Gateway","Direto (A1)"]),
            select("regime","Regime",["MEI","Simples Nacional","Regime normal"]),
            text("municipal","Inscrição municipal"),text("municipio","Município (código IBGE)",true),
            text("endereco","Endereço fiscal"),text("cep","CEP"),text("ie","Inscrição estadual"),
            text("serie","Série da NF-e"),text("item","Item da lista de serviços (LC 116)"),
            text("codigoServico","Código nacional do serviço (6 dígitos)"),
            field("iss","Alíquota ISS (%)","number",false,{min:0,max:100,step:0.01}),
            field("gateway","URL base do gateway","url"),field("prefeitura","Portal de NFS-e da prefeitura","url"),
            field("contador","E-mail do contador","email"),field("remetente","E-mail para respostas","email"),
            field("clienteEmail","Preparar NFS-e para o cliente","checkbox"),
            field("mensal","Preparar envio mensal ao contador","checkbox")]
    };
    const reason=field("motivo","Motivo","textarea",true);
    const issued=text("numero","Número do documento emitido",true);
    const receipt=text("protocolo","Protocolo ou referência do emissor",true);
    domain.pages["notas-escritorio"]={
        name:"Notas fiscais e faturas",create:true,initial:"Pendente",mutable:["Pendente","Erro"],
        columns:["nome","destinatario","tipo","numero","valor","situacao"],
        fields:[...company,ref("emitente","Emitente e estabelecimento","emitentes-notas"),
            select("tipo","Tipo de documento",["NFS-e","NF-e","NFC-e","Fatura"]),
            text("nome","Referência da nota",true),field("data","Data da operação","date",true),
            ref("cliente","Cliente ou destinatário",accounting?"terceiros":"clientes"),
            field("descricao","Discriminação dos serviços ou da operação","textarea"),
            money("valor","Valor líquido (R$)",true),money("desconto","Desconto (R$)"),
            select("modalidade","Modalidade do frete",["Sem transporte","Emitente","Destinatário","Terceiros","Próprio do emitente","Próprio do destinatário"],false),
            money("frete","Frete (R$)"),field("obs","Informações complementares","textarea"),
            calc("destinatario","Destinatário na nota"),calc("documentoCliente","CPF ou CNPJ do destinatário"),
            calc("emissor","Razão social na conferência"),calc("cnpjEmissor","CNPJ na conferência"),
            calc("ambiente","Ambiente"),calc("serie","Série"),calc("situacao","Situação"),
            calc("numero","Número"),calc("protocolo","Retorno informado"),calc("emitidaEm","Data da emissão"),
            calc("cancelamento","Protocolo de cancelamento"),calc("motivo","Motivo ou erro informado"),
            calc("xmlId","Identificador do XML conferido"),calc("xmlHash","SHA-256 do XML")],
        grids:[{id:"itensNota",title:"Produtos da nota",limit:50,fields:[
            text("codigo","Código",true),text("produto","Descrição",true),
            field("quantidade","Quantidade","number",true,{min:0.0001,max:999999,step:0.0001}),
            money("unitario","Valor unitário (R$)",true)]}],
        actions:[
            {id:"conferir-nota",name:"Conferir prévia",states:["Pendente","Erro"],fields:[]},
            {id:"revisar-nota",name:"Voltar ao rascunho",states:["Conferida","XML conferido"],fields:[]},
            {id:"retorno-nota",name:"Registrar emissão externa",states:["Conferida","XML conferido"],
                fields:[issued,receipt,field("emitidaEm","Data da emissão","date",true)]},
            {id:"erro-nota",name:"Registrar erro do emissor",states:["Conferida","XML conferido"],fields:[reason]},
            {id:"cancelamento-nota",name:"Registrar cancelamento externo",states:["Emitida"],fields:[
                text("cancelamento","Protocolo de cancelamento",true),reason]}
        ]
    };
}
