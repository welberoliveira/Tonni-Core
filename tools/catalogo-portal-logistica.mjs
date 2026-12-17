export function configureLogisticsOffice({pages,menu}) {
    const field=(id,label,type="text",options={})=>({id,label,type,...options});
    const req=(id,label,type)=>field(id,label,type,{required:true});
    const pick=(id,label,values)=>field(id,label,"select",{values,required:true});
    const limit=(id,label,max)=>field(id,label,"number",{min:0,max,step:1,required:true});
    const status=pick("status","Situação",["Ativo","Inativo"]);
    const form=(name,fields,columns,actions)=>({name,fields,columns,create:true,actions});
    pages["portal-depositante"]=form("Portal do depositante",[
        req("nome","Identificação do acesso"),field("depositante","Depositante","reference",{source:"depositantes",required:true}),
        req("validade","Válido até","date"),status,
        field("financeiro","Mostrar cobranças e preços de armazenagem","checkbox"),
        field("codigo","Código do acesso","text",{calculated:true}),
        field("acessos","Consultas","number",{calculated:true}),
        field("ultimaConsulta","Última consulta","text",{calculated:true})
    ],["depositante","validade","codigo","acessos"],[
        {id:"renovar-portal",name:"Substituir link",states:["Ativo"]},
        {id:"revogar-portal",name:"Desativar acesso",states:["Ativo"],fields:[req("motivo","Motivo","textarea")]}
    ]);
    const output=(id,label,type="text",source)=>field(id,label,type,{source,calculated:true});
    pages["solicitacoes-portal"]={name:"Solicitações dos depositantes",fields:[
        output("nome","Referência"),output("depositante","Depositante","reference","depositantes"),
        output("lote","Lote","reference","estoque"),output("quantidade","Quantidade","number"),output("data","Data pedida","date"),
        output("destinatario","Destinatário"),output("origem","Código do acesso"),output("pedido","Pedido gerado","reference","pedidos"),
        output("motivo","Motivo da recusa")],columns:["depositante","data","quantidade","destinatario"],
        actions:[{id:"aprovar-solicitacao",name:"Aprovar e gerar pedido",states:["Pendente"]},
            {id:"recusar-solicitacao",name:"Recusar solicitação",states:["Pendente"],fields:[req("motivo","Motivo","textarea")]}]};
    pages["preferencias-frota"]=form("Unidades e lembretes",[
        req("nome","Nome da configuração"),status,
        pick("unidade","Volume de combustível líquido",["Litro (L)","Galão americano","Galão imperial"]),
        pick("media","Consumo",["km por unidade","Unidades por 100 km"]),
        limit("dias","Avisar com antecedência (dias)",365),limit("distancia","Avisar com antecedência (km)",100000),
        field("formatos","Formatos de exibição","text",{calculated:true})
    ],["unidade","media","dias","distancia"]);
    pages["cadastro-fiscal"]=form("Dados fiscais da filial",[
        req("nome","Nome fantasia"),req("razao","Razão social"),req("cnpj","CNPJ","tel"),status,
        field("municipal","Inscrição municipal"),field("estadual","Inscrição estadual"),
        pick("regime","Regime tributário",["Simples Nacional","Lucro Presumido","Lucro Real","MEI"]),
        field("site","Site","url"),field("cep","CEP","tel"),field("logradouro","Logradouro"),field("numero","Número"),
        field("complemento","Complemento"),field("bairro","Bairro"),field("municipio","Município"),
        field("uf","UF","select",{values:"AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".split(" ")}),
        field("contato","Contato financeiro"),field("email","E-mail financeiro","email"),field("telefone","Telefone financeiro","tel")
    ],["razao","cnpj","regime","contato"]);
    pages["auditoria-logistica"]={name:"Auditoria de registros",fields:[]};
    pages["arquivos-logistica"]={name:"Arquivos e armazenamento",fields:[]};
    pages["guia-armazem"]={name:"Guia do armazém",fields:[]};
    menu.push(["Atendimento e administração",["portal-depositante","solicitacoes-portal","preferencias-frota","cadastro-fiscal",
        "arquivos-logistica","auditoria-logistica","guia-armazem"]]);
}
