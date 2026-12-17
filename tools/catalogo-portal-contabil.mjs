export function configureAccountingOffice({pages,menu}) {
    const field=(id,label,type="text",options={})=>({id,label,type,...options});
    const required=(id,label,type)=>field(id,label,type,{required:true});
    const ref=(id,label,source,options={})=>field(id,label,"reference",{source,...options});
    const select=(id,label,values,required=true)=>field(id,label,"select",{values,required});
    const computed=(id,label,type)=>field(id,label,type,{calculated:true});
    const action=(id,name,states,fields=[])=>({id,name,states,fields});
    const sheet=(name,fields,columns,actions=[])=>({name,fields,columns,create:true,actions});
    const draft=(...args)=>({...sheet(...args),initial:"Rascunho",mutable:["Rascunho"]});
    const firm=ref("empresa","Empresa cliente","empresas",{required:true});
    const name=required("nome","Identificação");
    const reason=required("motivo","Motivo","textarea");
    const status=select("status","Situação",["Ativo","Inativo"]);
    const note=field("obs","Observação","textarea");
    const date=required("data","Data","date");
    const amount=(id,label)=>field(id,label,"number",{min:0.01,step:0.01,required:true});
    const account=(id,label)=>ref(id,label,"contas",{states:["Ativo"]});
    const reasonLog=computed("motivo","Motivo","textarea");
    const report=(name)=>({name,fields:[],create:false});
    pages["central-escritorio"]=report("Central do escritório");
    pages["notas-diario"]=report("Importar das notas fiscais");
    pages["saude-fiscal"]=report("Saúde fiscal da carteira");
    pages["prontidao-fiscal"]=report("Pendências para emissão");
    pages.empresas.fields.push(field("municipal","Inscrição municipal"),field("cep","CEP"),field("logradouro","Logradouro"),
        field("numero","Número"),field("bairro","Bairro"),field("cidade","Município"),field("uf","UF"),
        select("certificadoA1","Certificado A1 informado",["Ativo","Inativo","Ausente"],false),
        field("validadeA1","Validade informada do A1","date"));
    pages.fiscal.fields.push(computed("chaveNfe","Chave da NF-e"),computed("protocoloNfe","Protocolo do XML"),
        {...ref("lancamentoFiscal","Lançamento no Diário","lancamentos"),calculated:true});
    pages.lancamentos.fields.push({...ref("notaFiscal","Nota fiscal de origem","fiscal"),calculated:true});
    pages["guia-contabil"]=report("Guia do escritório");
    pages["copias-contabeis"]=report("Cópias de segurança");
    pages["convites-contabeis"]=draft("Convites e vínculos",[
        name,firm,select("destino","Convidar",["Empresa cliente","Contador"]),
        required("email","E-mail de quem recebe","email"),field("whatsapp","WhatsApp","tel"),
        field("escritorio","CNPJ do escritório","tel"),required("validade","Válido até","date"),
        field("consulta","Consultar notas, obrigações e relatório","checkbox"),
        field("xmls","Contador pode baixar XMLs por competência","checkbox"),
        field("nfe","Solicitar NF-e","checkbox"),field("nfce","Solicitar NFC-e","checkbox"),
        field("nfse","Solicitar NFS-e","checkbox"),field("cancelar","Solicitar cancelamento","checkbox"),
        field("editar","Solicitar alteração cadastral","checkbox"),
        computed("cnpj","CNPJ do cliente"),computed("enviado","Disponibilizado em"),computed("aceito","Aceito em"),
        computed("lote","Origem da importação"),reasonLog
    ],["empresa","cnpj","destino","email","enviado","validade"],[
        action("emitir-convite","Gerar link do convite",["Rascunho"]),
        action("renovar-convite","Substituir link",["Aguardando aceite","Aceito"],[required("validade","Nova validade","date")]),
        action("revogar-convite","Cancelar convite ou revogar acesso",["Aguardando aceite","Aceito"],[reason])
    ]);
    pages["importar-carteira"]=draft("Importar clientes e convites",[
        name,required("validade","Válidos até","date"),required("arquivo","Carteira em CSV","file"),
        computed("linhas","Empresas","number"),computed("previa","Prévia da carteira","textarea"),
        computed("gerados","Convites gerados","number")
    ],["validade","linhas","gerados"],[action("gerar-convites","Importar e gerar convites",["Rascunho"])]);
    pages["mensagens-contabeis"]=draft("Mensagens do escritório",[
        firm,ref("convite","Vínculo aceito","convites-contabeis",{required:true,depends:"empresa",states:["Aceito"]}),
        required("nome","Assunto"),required("texto","Mensagem","textarea"),
        computed("origem","Remetente"),computed("enviado","Enviada em"),computed("leitura","Lida em"),
        computed("resposta","Resposta","textarea"),computed("respondida","Respondida em")
    ],["empresa","origem","enviado","leitura","respondida"],[
        action("publicar-mensagem","Disponibilizar no portal",["Rascunho"]),
        action("ler-mensagem","Marcar como lida",["Não lida"]),
        action("responder-mensagem","Responder",["Não lida","Lida"],[required("resposta","Resposta","textarea")])
    ]);
    pages["preferencias-contabeis"]=sheet("Preferências do escritório",[
        name,status,select("dataPadrao","Formato de data",["DD/MM/AAAA","AAAA-MM-DD","MM/DD/AAAA"]),
        select("casas","Casas decimais",["2","3","4"]),select("regime","Regime padrão",["Simples Nacional","Lucro Presumido","Lucro Real"]),
        select("itens","Itens por página",["10","25","50","100"])
    ],["dataPadrao","casas","regime","itens"]);
    pages["catalogo-contabil"]=sheet("Produtos e serviços",[
        firm,required("nome","Descrição"),required("codigo","Código"),select("tipo","Tipo",["Produto","Serviço"]),
        required("categoria","Categoria"),select("perfil","Perfil",["Produtor rural","Prestação de serviços","Comércio","Indústria","Outro"]),
        field("ncm","NCM"),field("servico","Código do serviço"),amount("preco","Preço unitário (R$)"),
        account("debito","Conta de débito"),account("credito","Conta de crédito"),
        select("status","Situação",["Aguardando revisão","Validado","Inativo"]),note,
        ref("ultimoLancamento","Último lançamento","lancamentos",{calculated:true})
    ],["tipo","codigo","empresa","categoria","perfil","ncm","servico","preco"],[
        action("copiar-item","Adicionar a outra empresa",["Validado"],[firm]),
        action("lancar-item","Gerar lançamento",["Validado"],[date,required("documento","Documento"),
            field("quantidade","Quantidade","number",{min:0.001,max:999999,step:0.001,required:true})])
    ]);
    pages.financeiro.fields.push(select("origem","Origem do título",["Financeiro","Adiantamento","Contrato","Nota de saída","Nota de entrada","Contabilidade"],false),
        field("emissao","Data do lançamento","date"),computed("compensado","Total compensado (R$)","number"),computed("saldo","Saldo a liquidar (R$)","number"),
        computed("valorLiquidado","Liquidado no banco (R$)","number"));
    pages.encontros={...draft("Encontro de contas",[
        firm,required("nome","Referência"),required("data","Data do encontro","date"),
        account("debito","Debitar obrigações"),account("credito","Creditar direitos"),note,
        computed("total","Valor compensado (R$)","number"),computed("responsavel","Responsável"),computed("estornadoPor","Estornado por"),computed("estornadoEm","Estorno","date"),
        ref("lancamento","Lançamento vinculado","lancamentos",{calculated:true}),reasonLog
    ],["empresa","data","total","responsavel"],[
        action("compensar","Efetivar encontro de contas",["Rascunho"]),
        action("desfazer-encontro","Estornar encontro",["Compensado"],[required("data","Data do estorno","date"),reason])
    ]),grids:[{id:"titulos",title:"Créditos e obrigações",limit:50,fields:[
        ref("titulo","Título a pagar ou a receber","financeiro",{required:true,states:["Em aberto","Parcial"]}),amount("valor","Compensar (R$)")
    ]}]};
    menu.find(([,keys])=>keys.includes("fiscal"))[1].unshift("saude-fiscal","prontidao-fiscal","notas-diario");
    menu[0][1].splice(2,0,"catalogo-contabil");
    menu[1][1].splice(1,0,"encontros");
    menu.push(["Escritório e clientes",["central-escritorio","convites-contabeis","importar-carteira","mensagens-contabeis",
        "preferencias-contabeis","copias-contabeis","guia-contabil"]]);
}
