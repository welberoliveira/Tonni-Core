export function configureAccounting({pages, menu}) {
    const text = (id, label, required = false) => ({id,label,type:"text",required});
    const choice = (id, label, values) => ({id,label,type:"select",values,required:true});
    const day = (id, label, required = true) => ({id,label,type:"date",required});
    const value = (id,label,required = true) => ({id,label,type:"number",required,step:0.01,min:required ? 0.01 : undefined});
    const ref = (id,label,source,required = true) => ({id,label,source,type:"reference",required});
    const firm = ref("empresa","Empresa cliente","empresas");
    const bank = {...ref("contaBancaria","Conta bancária","contas-bancarias"),depends:"empresa"};
    const notes = {id:"obs",label:"Observações",type:"textarea"};
    const reason = {id:"motivo",label:"Motivo",type:"textarea",required:true};
    const calculated = field => ({...field,calculated:true,required:false});
    const account = (id,label,required = true) => ({...ref(id,label,"contas",required),states:["Ativo"]});
    const action = (id,name,states,fields = []) => ({id,name,states,fields});
    const page = (name,fields,columns,extra = {}) => ({name,fields,columns,create:true,...extra});
    pages.centros.fields.push(firm,{...ref("centroPai","Centro pai","centros",false),depends:"empresa"},
        {id:"nivel",label:"Nível na hierarquia",type:"number",min:1,max:5,step:1});
    pages.centros.columns = ["codigo","nome","empresa","centroPai","nivel"];
    const journal = pages.lancamentos;
    const oldCenter = journal.fields.find(field => field.id === "centro");
    oldCenter.calculated = true;
    oldCenter.label = "Centro no lançamento original";
    journal.fields.splice(journal.fields.indexOf(oldCenter),0,{...ref("centroCusto","Centro de custo","centros",false),depends:"empresa"});
    journal.fields.push(calculated(value("totalPartidas","Total de cada lado (R$)")));
    journal.columns = ["nome","empresa","data","competencia","documento","totalPartidas","status"];
    journal.grids = [{id:"partidas",title:"Partidas adicionais",limit:48,fields:[
        choice("tipo","Tipo",["Débito","Crédito"]),account("conta","Conta analítica"),value("valor","Valor (R$)")
    ]}];
    pages.terceiros = page("Clientes e fornecedores",[
        text("nome","Nome ou razão social",true),text("fantasia","Nome fantasia"),text("documento","CPF ou CNPJ"),
        choice("tipo","Tipo",["Fornecedor","Cliente","Ambos"]),choice("pessoa","Pessoa",["Jurídica","Física"]),
        {...firm,required:false},text("inscricao","Inscrição estadual"),text("telefone","Telefone"),text("celular","Celular"),
        {id:"email",label:"E-mail",type:"email"},text("cep","CEP"),text("uf","UF"),text("cidade","Cidade"),
        text("logradouro","Logradouro"),text("numero","Número"),text("complemento","Complemento"),text("bairro","Bairro"),notes
    ],["nome","documento","tipo","telefone","cidade","uf","empresa"]);
    pages["contas-bancarias"] = page("Contas bancárias",[
        firm,choice("tipo","Tipo",["Corrente","Poupança","Investimento","Caixa"]),text("codigo","Código do banco"),
        text("nome","Nome do banco ou caixa",true),text("agencia","Agência"),text("numero","Conta"),
        value("inicial","Saldo inicial (R$)",false)
    ],["nome","agencia","numero","tipo","empresa","inicial"]);
    pages.financeiro.fields.push(ref("terceiro","Cliente ou fornecedor","terceiros",false),
        calculated(day("liquidacao","Liquidação")),calculated(ref("conciliacao","Movimento conciliado","conciliacao")));
    pages.financeiro.initial = "Em aberto";
    pages.financeiro.actions.push(action("reabrir-titulo","Desfazer liquidação",["Liquidado"],[reason]));
    pages.conciliacao.fields = [firm,bank,day("data","Data do extrato"),choice("tipo","Movimento",["Crédito","Débito"]),
        text("nome","Descrição",true),value("valor","Valor (R$)"),text("identificador","Identificador no banco"),
        {id:"arquivo",label:"Comprovante",type:"file"},calculated(ref("titulo","Título conciliado","financeiro")),
        calculated(ref("importacao","Extrato de origem","importacoes")),calculated(text("banco","Banco do cadastro anterior")),
        calculated(text("motivo","Motivo da última revisão"))];
    pages.conciliacao.initial = "Pendente";
    pages.conciliacao.columns = ["nome","empresa","contaBancaria","tipo","data","valor","status"];
    pages.conciliacao.actions.push(action("desconciliar","Desfazer conciliação",["Conciliado"],[reason]));
    pages.importacoes = page("Importar extrato",[
        firm,bank,text("nome","Identificação do extrato",true),{id:"arquivo",label:"Extrato CSV ou TXT",type:"file",required:true},
        calculated(value("linhas","Movimentos")),calculated(value("entradas","Créditos")),calculated(value("saidas","Débitos")),
        calculated(text("motivo","Motivo do cancelamento"))
    ],["nome","contaBancaria","linhas","entradas","saidas","status"],{
        initial:"Em revisão",mutable:["Em revisão"],actions:[
            action("importar","Confirmar importação",["Em revisão"]),
            action("cancelar-importacao","Cancelar importação",["Importado"],[reason])
        ]
    });
    pages.provisoes = page("Provisões",[
        firm,choice("tipo","Tipo",["Férias","13º Salário","Devedores Duvidosos","Contingências","Trabalhistas","Tributárias","Outras"]),
        text("nome","Descrição",true),value("valor","Valor estimado (R$)"),day("data","Data base"),day("vencimento","Vencimento",false),
        account("debito","Conta de despesa ou custo",false),notes,calculated(account("credito","Conta de contrapartida")),
        calculated(ref("lancamento","Lançamento gerado","lancamentos"))
    ],["nome","empresa","tipo","data","valor","debito","status"],{
        initial:"Estimada",mutable:["Estimada"],actions:[
            action("provisionar","Contabilizar provisão",["Estimada"],[account("credito","Conta de passivo")])
        ]
    });
    pages.impostos = page("Apuração de impostos",[
        firm,{id:"competencia",label:"Mês de referência",type:"month",required:true},text("nome","Identificação do imposto",true),
        value("base","Base de cálculo (R$)"),{...value("aliquota","Alíquota informada (%)"),min:0,max:100,step:0.0001},
        {...value("deducao","Deduções (R$)",false),min:0},day("vencimento","Vencimento"),notes,
        calculated(value("valor","Valor calculado (R$)")),calculated(ref("obrigacao","Obrigação gerada","obrigacoes"))
    ],["nome","empresa","competencia","vencimento","valor","status"],{
        initial:"Rascunho",mutable:["Rascunho"],actions:[action("apurar","Confirmar cálculo e criar obrigação",["Rascunho"])]
    });
    pages.obrigacoes.fields.push(calculated(ref("imposto","Apuração de origem","impostos")),calculated(value("valor","Valor apurado (R$)")));
    for (const [key,name] of Object.entries({"painel-contabil":"Painel do escritório",balanco:"Balanço patrimonial",encerramento:"Encerramento do exercício",
        "relatorio-impostos":"Relatório de impostos","relatorios-contabeis":"Relatórios contábeis"})) {
        pages[key] = {name,fields:[],create:false};
    }
    menu[0][1].splice(1,0,"terceiros","centros");
    menu[0][1].unshift("painel-contabil");
    menu[1][1].unshift("relatorios-contabeis");
    menu[1][1].push("balanco","relatorio-impostos");
    menu[2] = ["Fiscal e pessoal",["fiscal","impostos","obrigacoes","documentos","folha","patrimonio","sped"]];
    menu.splice(1,0,["Financeiro",["financeiro","contas-bancarias","conciliacao","importacoes","provisoes"]]);
    menu.find(([,keys]) => keys.includes("fechamentos"))[1].push("encerramento");
}
