// Cadastros comuns ao recebimento, à armazenagem e à expedição.
export function configureWarehouse({pages,menu}) {
    const text=(id,label,required=false,type="text")=>({id,label,type,required});
    const number=(id,label,min=0,step=1,max)=>({id,label,type:"number",min,step,max});
    const select=(id,label,values)=>({id,label,type:"select",values});
    const reference=(id,label,source,required=false)=>({id,label,type:"reference",source,states:["Ativo"],required});
    const status=()=>select("status","Situação",["Ativo","Inativo"]);
    const register=(name,fields,columns)=>({name,create:true,fields:[...fields,status()],columns});
    pages.produtos=register("Produtos",[
        text("sku","SKU",true),text("nome","Descrição",true),text("ean","EAN / GTIN"),text("unidade","Unidade",true),
        text("ncm","NCM"),number("minimo","Estoque mínimo",0,.001),number("maximo","Estoque máximo",0,.001),
        text("controlaValidade","Exigir validade no recebimento",false,"checkbox"),
        select("ordem","Ordem de saída",[["FIFO","FIFO · entrada mais antiga"],["FEFO","FEFO · vencimento mais próximo"]]),
        number("vidaUtil","Vida útil total (dias)",1),number("vidaMinima","Vida útil mínima na saída (%)",0,.01,100),
        number("unidadesCaixa","Unidades por caixa",1),number("caixasPalete","Caixas por palete",1),
        number("peso","Peso bruto unitário (kg)",0,.001),number("cubagem","Cubagem unitária (m³)",0,.000001),
        select("curva","Curva ABC",["A","B","C"])
    ],["sku","ean","unidade","ncm","minimo","ordem"]);
    function partner(carrier) {
        return register(carrier?"Transportadoras":"Fornecedores",[
            text("documento","CNPJ ou CPF",carrier),text("nome","Razão social",true),text("fantasia","Nome fantasia"),
            text("ie","Inscrição estadual"),...(carrier?[text("rntrc","RNTRC / ANTT")]:[]),
            text("logradouro","Endereço",carrier),text("numero","Número"),text("complemento","Complemento"),text("bairro","Bairro"),
            text("cidade","Município",carrier),text("uf","UF",carrier),...(carrier?[text("ibge","Código IBGE do município")]:[]),
            text("cep","CEP"),text("telefone","Telefone",false,"tel"),text("email","E-mail",false,"email"),text("contato","Nome do contato")
        ],["documento","fantasia",...(carrier?["ie","rntrc"]:[]),"cidade","uf","telefone","email"]);
    }
    pages.fornecedores=partner(false);
    pages.transportadoras=partner(true);
    pages.armazens=register("Armazéns",[text("codigo","Código",true),text("nome","Nome",true),
        text("descricao","Descrição",false,"textarea"),number("capacidade","Capacidade em paletes",0,1,10000)],["codigo","capacidade"]);
    pages.enderecos=register("Endereços do galpão",[reference("armazem","Armazém","armazens",true),text("nome","Código do endereço",true),
        text("zona","Zona"),text("rua","Rua"),text("modulo","Módulo"),text("nivel","Nível"),text("posicao","Posição"),
        number("capacidade","Capacidade em paletes",0,1,10000),text("obs","Observações",false,"textarea")],
        ["armazem","zona","rua","modulo","nivel","posicao","capacidade"]);
    pages["mapa-armazem"]={name:"Ocupação do armazém",fields:[]};
    pages["importar-planilha"]={name:"Importar planilhas",fields:[]};
    menu.splice(1,0,["Cadastros do armazém",["produtos","fornecedores","transportadoras","armazens","enderecos","mapa-armazem","importar-planilha"]]);
    pages["importacoes-nfe"]={
        name:"Importações de NF-e",create:false,
        fields:[["nome","Chave da NF-e"],["arquivo","Arquivo"],["envio","Data de envio"],
            ["emitente","Emitente"],["destinatario","CNPJ do destinatário"],["total","Valor da nota"],
            ["ambiente","Ambiente informado"],["protocolo","Protocolo"],["itens","Itens"]]
            .map(([id,label])=>({id,label,type:"text",calculated:true})),
        columns:["arquivo","nome","envio","emitente"]
    };
    const receiving=menu.find(([,keys])=>keys.includes("recebimento"))[1];
    receiving.splice(receiving.indexOf("recebimento")+1,0,"importacoes-nfe");
    pages["ler-etiquetas"]={name:"Ler etiquetas",fields:[]};
    pages["rastreio-documentos"]={name:"Rastreio por NF e CT-e",fields:[]};
    receiving.push("ler-etiquetas","rastreio-documentos");
    const receipt=pages.recebimento.fields;
    const product=receipt.find(f=>f.id==="nome");
    product.required=false;
    product.label="Produto avulso (se não selecionar um SKU)";
    receipt.splice(receipt.indexOf(product),0,reference("produto","Produto cadastrado","produtos"));
    receipt.splice(receipt.findIndex(f=>f.id==="local"),0,
        {...reference("enderecoEstoque","Endereço cadastrado","enderecos"),hideIf:"depois"});
    receipt.push(reference("fornecedor","Fornecedor","fornecedores"),reference("transportadora","Transportadora","transportadoras"));
    pages.transferencias.fields.push(reference("enderecoEstoque","Endereço de destino","enderecos"));
    const manual=pages.transferencias.fields.find(f=>f.id==="nome");
    manual.required=false;
    manual.label="Destino avulso (se não selecionar endereço)";
    pages.estoque.actions.find(a=>a.id==="alocar").fields=[
        reference("enderecoEstoque","Endereço cadastrado","enderecos"),text("local","Localização avulsa")
    ];
    pages.docas.fields.push(reference("transportadora","Transportadora","transportadoras"));
    pages.pedidos.actions.find(a=>a.id==="romaneio").fields.push(reference("transportadora","Transportadora","transportadoras"));
    pages.entregas.fields.push({...reference("transportadora","Transportadora","transportadoras"),calculated:true});
    pages.pedidos.fields.push({id:"origemImportacao",label:"Arquivo de origem",type:"text",calculated:true});
}
