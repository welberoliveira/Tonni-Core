// O catálogo roda depois das rotinas de rede e carteira para reutilizar os destinos existentes.
export function configureChargingOffice({pages,menu}) {
    const item=(id,label,type="text",extra={})=>({id,label,type,...extra});
    const req=(id,label,type)=>item(id,label,type,{required:true});
    const calc=(id,label)=>item(id,label,"text",{calculated:true});
    const select=(id,label,values)=>item(id,label,"select",{required:true,values});
    const number=(id,label,min=0,max=9999,step=1)=>item(id,label,"number",{min,max,step,required:true});
    const action=(id,name,states,fields=[])=>({id,name,states,fields});
    const form=(name,fields,columns,extra={})=>({name,fields,columns:["nome",...columns,"status"],create:true,...extra});
    const status=select("status","Situação",["Ativo","Inativo"]);
    const created=calc("criadoEm","Cadastro");
    const order=number("ordem","Ordem");
    const notes=req("texto","Conteúdo","textarea");
    const why=req("motivo","Justificativa","textarea");
    const draft={initial:"Rascunho",mutable:["Rascunho"]};
    const link=(id,label,source)=>item(id,label,"reference",{source,states:["Ativo"]});
    const boolean=(id,label)=>item(id,label,"checkbox");
    pages.comunicados=form("Comunicados",[req("nome","Título"),select("tipo","Tipo",["Informação","Promoção","Manutenção","Alerta"]),
        select("idioma","Idioma",["Português","Inglês","Espanhol"]),notes,item("arquivo","Capa do comunicado","file"),
        link("dicionario","Dicionário de assuntos","dicionarios-rede"),item("assunto","Código do assunto"),calc("rotulo","Assunto"),
        created,calc("publicadoEm","Publicação"),calc("leituras","Visualizações confirmadas")],
        ["tipo","idioma","rotulo","leituras","publicadoEm","criadoEm"],{...draft,actions:[
            action("publicar-comunicado","Publicar no mural da filial",["Rascunho"]),
            action("ler-comunicado","Confirmar leitura",["Publicado"]),
            action("retirar-comunicado","Retirar do mural para revisão",["Publicado"],[why])
        ]});
    pages["retornos-rede"]=form("Atendimento e feedback",[req("nome","Assunto"),select("tipo","Tipo",["Problema","Sugestão","Elogio","Dúvida"]),
        req("contato","Contato para retorno"),notes,link("estacao","Estação","estacoes"),created,calc("respondidoEm","Resposta em"),
        calc("resposta","Resposta do atendimento"),calc("motivo","Motivo da reabertura"),calc("protocolo","Protocolo"),calc("historicoRetorno","Histórico de respostas")],
        ["protocolo","tipo","contato","criadoEm","respondidoEm","resposta"],{...draft,actions:[
            action("enviar-retorno","Enviar ao atendimento",["Rascunho"]),
            action("responder-retorno","Responder ao solicitante",["Enviado","Reaberto"],[req("resposta","Resposta","textarea")]),
            action("reabrir-retorno","Reabrir atendimento",["Respondido"],[why])
        ]});
    pages["versoes-rede"]=form("Versões do aplicativo",[req("nome","Nome do aplicativo"),select("tipo","Plataforma",["Android","iOS","Web"]),
        req("versao","Versão"),req("texto","Notas da versão","textarea"),created,calc("publicadoEm","Publicação")],
        ["tipo","versao","criadoEm","publicadoEm"],{...draft,actions:[
            action("publicar-versao","Marcar como vigente",["Rascunho"]),
            action("retirar-versao","Retirar de circulação",["Vigente"],[why])
        ]});
    pages["parametros-rede"]=form("Parâmetros de operação",[req("nome","Operador"),req("codigo","Código do operador"),item("responsavel","Pessoa de contato"),
        item("telefone","Telefone","tel"),item("email","E-mail do operador","email"),item("endereco","Endereço"),
        calc("localidade","País, moeda e fuso"),number("fator","Emissões de referência (kg CO₂/kWh)",0,100,0.0001),
        number("minutos","Alerta sem atualização de estado (min)",1,9999),number("taxa","Adicional por kWh (R$)",0,9999,0.0001),
        boolean("somarTaxa","Incluir o adicional no preço contratado de novas sessões"),
        boolean("permitirDebito","Permitir saldo negativo na carga manual por e-mail"),status,created],
        ["codigo","minutos","taxa","fator"]);
    pages["meios-rede"]=form("Meios e valores de pré-pagamento",[req("nome","Nome do canal"),
        select("tipo","Meio",["Pix","Alipay","WeChat Pay","PayPal","Stripe","v5Pay"]),item("aplicacao","ID público da aplicação"),
        item("assinatura","Alias da chave de assinatura no cofre"),item("verificacao","Alias da chave de verificação no cofre"),
        item("gateway","Endereço do provedor","url"),order,status,created],
        ["tipo","ordem","criadoEm"],{grids:[{id:"opcoesRecarga",title:"Valores oferecidos",limit:25,
            fields:[number("valor","Pré-pagamento (R$)",0.01,999999.99,0.01),status]}]});
    pages["dicionarios-rede"]=form("Dicionários da rede",[req("nome","Nome do dicionário"),req("tipo","Identificador do tipo"),
        item("obs","Observações","textarea"),status,created,calc("quantidade","Itens ativos")],["tipo","quantidade","criadoEm"],{
        grids:[{id:"termosRede",title:"Itens do dicionário",limit:50,fields:[req("codigo","Código"),req("rotulo","Descrição"),order,status]}]});
    pages["configuracoes-rede"]={name:"Configurações da rede",fields:[]};
    pages["guia-rede"]={name:"Guia de operação",fields:[]};
    pages["guia-ocpp"]={name:"Guia do dispositivo OCPP",fields:[]};
    menu.push(["Comunicação",["comunicados","retornos-rede","versoes-rede"]],
        ["Administração da rede",["configuracoes-rede","parametros-rede","meios-rede","dicionarios-rede","menu-rede"]],
        ["Guias de recarga",["guia-rede","guia-ocpp"]]);
    // Os destinos são sempre internos e autorizados pelo Core. O acesso às preferências permanece fixo.
    const destinations=menu.flatMap(([label,keys])=>[
        ...(keys.includes("menu-rede")?[]:[["grupo/"+label,"Grupo · "+label]]),
        ...keys.filter(k=>k!=="menu-rede").map(k=>[k,pages[k].name])
    ]);
    pages["menu-rede"]=form("Personalizar menu",[req("nome","Nome no menu"),select("perfil","Perfil",["Todos","Administração","Operação"]),
        select("tipo","Tipo",["Diretório","Página","Atalho"]),select("destino","Componente",destinations),
        order,status,calc("permissao","Permissão da página"),created],["tipo","destino","perfil","ordem","permissao"]);
    pages.carteira.fields.push(link("canalRede","Opção de pré-pagamento","meios-rede"),item("referenciaExterna","Comprovante externo"));
    pages.carteira.fields.find(f=>f.id==="tipo").values.push("Pré-pagamento confirmado");
    pages.sessoes.fields.find(f=>f.id==="pagamento").values.push("Manual em dinheiro","Manual por e-mail");
    pages.sessoes.fields.push(item("emailCarga","E-mail da carteira (carga manual)","email"),
        calc("precoBase","Tarifa de origem (R$/kWh)"),calc("taxaRede","Adicional por kWh (R$)"),calc("adicional","Adicional incluído (R$)"),
        calc("fator","Fator de referência (kg CO₂/kWh)"),calc("carbono","Emissões de referência (kg CO₂)"),calc("resultadoManual","Resultado da carga manual"));
}
