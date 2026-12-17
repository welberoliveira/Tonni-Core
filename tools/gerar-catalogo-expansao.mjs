import { readFile, writeFile } from "node:fs/promises";
import { createContext, runInContext } from "node:vm";
import { configureOfficeInvoices } from "./catalogo-emissao-profissional.mjs";
import { configureLegalAutomation } from "./catalogo-automacao-juridica.mjs";
import { configureOffice } from "./catalogo-escritorio-juridico.mjs";
import { configureLaw } from "./catalogo-advocacia.mjs";
import { configureCharging } from "./catalogo-recarga.mjs";
import { configureChargingOffice } from "./catalogo-central-recarga.mjs";
import { configureAccounting } from "./catalogo-contabilidade.mjs";
import { configureAccountingOffice } from "./catalogo-portal-contabil.mjs";
import { configureFleet } from "./catalogo-frota.mjs";
import { configureTransport } from "./catalogo-transporte.mjs";
import { configureFreightDocuments } from "./catalogo-documentos-transporte.mjs";
import { configureWorkOrders } from "./catalogo-ordens-logistica.mjs";
import { configureLogisticsTeam } from "./catalogo-equipe-logistica.mjs";
import { configureDeliveryTracking } from "./catalogo-rastreio-motoristas.mjs";
import { configureLogisticsOffice } from "./catalogo-portal-logistica.mjs";
import { configureWarehouse } from "./catalogo-armazem.mjs";

const source = new URL("../protótipo/js/novos/", import.meta.url);
const destination = new URL("../src/Tonni.Modules/ExpansionCatalog.json", import.meta.url);
const context = createContext({ window: {} });
for (const file of ["dominios.js", "oticas/configuracao.js", "oticas/cadastros.js"]) {
    runInContext(await readFile(new URL(file, source), "utf8"), context, { filename: file, timeout: 2000 });
}
const configured = context.window.TonniDominios;
configureLaw(configured.advocacia);
configureOffice(configured.advocacia);
configureLegalAutomation(configured.advocacia);
configureCharging(configured.recarga);
configureChargingOffice(configured.recarga);
configureFleet(configured.logistica);
const accountingPlan = configured.contabilidade.pages.contas;
accountingPlan.fields.find(field => field.id === "natureza").values.push("Custo");
accountingPlan.fields.push(
    { id: "tipoConta", label: "Tipo de conta", type: "select", values: ["Analítica", "Sintética"], required: true },
    { id: "contaSuperior", label: "Conta sintética superior", type: "reference", source: "contas", states: ["Sintética"] },
);
accountingPlan.columns.splice(-1, 0, "tipoConta", "contaSuperior");
for (const field of configured.contabilidade.pages.lancamentos.fields.filter(field => field.source === "contas")) {
    field.states = ["Ativo"];
}
configured.contabilidade.pages.fechamentos = {
    name: "Fechamento de competência", create: true, initial: "Rascunho", mutable: ["Rascunho"],
    fields: [
        { id: "nome", label: "Identificação do fechamento", type: "text", required: true },
        { id: "empresa", label: "Empresa cliente", type: "reference", source: "empresas", required: true },
        { id: "competencia", label: "Competência", type: "month", required: true },
    ],
};
configured.contabilidade.menu.push(["Fechamentos", ["fechamentos"]]);
configureAccounting(configured.contabilidade);
configureAccountingOffice(configured.contabilidade);
configureOfficeInvoices(configured.contabilidade,true);
configureOfficeInvoices(configured.advocacia,false);
const returns = configured.logistica.pages.devolucoes;
returns.fields.find(field => field.id === "quantidade").label = "Quantidade devolvida";
returns.fields.push({ id: "entrega", label: "Romaneio entregue", type: "reference", source: "entregas", states: ["Entregue"], required: true });
const receiptFields = configured.logistica.pages.recebimento.fields;
const reviewStates = ["Conferida", "Divergência"];
const reason = { id: "motivo", label: "Justificativa", type: "textarea", required: true };
configured.logistica.pages["conferencia-cega"] = {
    name: "Conferência cega", create: true, initial: "Rascunho", mutable: ["Rascunho"],
    fields: [
        { id: "nome", label: "Referência da entrada", type: "text", required: true },
        ...receiptFields.filter(field => ["data", "depositante", "documento", "arquivo"].includes(field.id)),
        { id: "totalItens", label: "Itens", type: "number", calculated: true },
        { id: "motivo", label: "Decisão da supervisão", type: "textarea", calculated: true },
    ],
    columns: ["nome", "data", "totalItens", "status"],
    actions: [
        { id: "liberar-contagem", name: "Liberar para contagem", states: ["Rascunho"], fields: [] },
        { id: "contar-entrada", name: "Registrar contagem", states: ["Aguardando contagem", "Recontagem"],
            fields: [{ id: "obs", label: "Observações da descarga", type: "textarea" }] },
        { id: "recontar-entrada", name: "Solicitar recontagem", states: reviewStates, fields: [reason] },
        { id: "aprovar-entrada", name: "Aprovar e lançar estoque", states: reviewStates,
            fields: [{ ...reason, label: "Justificativa para aceitar divergências", required: false }] },
        { id: "recusar-entrada", name: "Recusar entrada", states: ["Aguardando contagem", "Recontagem", ...reviewStates], fields: [reason] },
    ],
    grids: [{ id: "itensEntrada", title: "Produtos e lotes previstos", limit: 50, fields: [
        ...receiptFields.filter(field => ["nome", "lote", "quantidade", "custo", "fabricacao", "validade"].includes(field.id))
            .map(field => field.id === "quantidade" ? { ...field, label: "Quantidade prevista" } : field),
        { id: "local", label: "Localização após aprovação", type: "text" },
        { id: "palete", label: "Identificador do palete", type: "text" },
    ] }],
};
const receiptMenu = configured.logistica.menu.find(([, keys]) => keys.includes("recebimento"))[1];
receiptMenu.splice(receiptMenu.indexOf("recebimento") + 1, 0, "conferencia-cega");
const warehouseOrders = configured.logistica.pages.pedidos;
const countedQuantity = { id: "confirmadoOnda", label: "Quantidade conferida", type: "number", required: true, min: 0, step: 1 };
const discrepancyReason = { id: "motivo", label: "Motivo da divergência", type: "textarea" };
warehouseOrders.fields.push(
    { id: "conferenciaSaida", label: "Exigir conferência cega por outra pessoa", type: "checkbox" },
    { id: "onda", label: "Onda", type: "reference", source: "ondas", calculated: true },
    { ...countedQuantity, required: false, calculated: true },
);
warehouseOrders.columns.push("onda");
warehouseOrders.actions.push({ id: "conferir-onda", name: "Conferir pedido na onda", states: ["Em onda", "Conferido na onda"],
    fields: [countedQuantity, discrepancyReason] });
warehouseOrders.actions.push(
    { id: "enviar-conferencia", name: "Enviar à conferência de saída", states: ["Em onda"], fields: [] },
    { id: "reenviar-conferencia", name: "Corrigir separação e reenviar", states: ["Revisar separação"],
        fields: [{ ...reason, label: "Correção realizada" }] },
);
configured.logistica.pages["conferencia-saida"] = {
    name: "Conferência de saída", store: "pedidos", create: false,
    fields: [
        { id: "nome", label: "Pedido", type: "text", calculated: true },
        { id: "produtoSaida", label: "Produto", type: "text", calculated: true },
        { id: "data", label: "Data do pedido", type: "date", calculated: true },
    ],
    columns: ["nome", "data", "status"],
    actions: [{ id: "conferir-saida", name: "Conferir saída", states: ["Aguardando conferência"], fields: [
        { id: "loteLido", label: "Lote identificado no produto", type: "text", required: true },
        { id: "contado", label: "Quantidade contada", type: "number", required: true, min: 0, step: 1 },
        { id: "obs", label: "Observações", type: "textarea" }
    ] }],
};
configured.logistica.pages.ondas = {
    name: "Ondas de separação", create: true, initial: "Rascunho", mutable: ["Rascunho"],
    fields: [
        { id: "nome", label: "Referência da onda", type: "text", required: true },
        { id: "data", label: "Data programada", type: "date", required: true },
        { id: "obs", label: "Instruções de separação", type: "textarea" },
        { id: "totalPedidos", label: "Pedidos", type: "number", calculated: true },
        { id: "totalUnidades", label: "Unidades", type: "number", calculated: true },
        { id: "motivoCancelamento", label: "Motivo do cancelamento", type: "text", calculated: true },
    ],
    columns: ["nome", "data", "totalPedidos", "totalUnidades", "status"],
    actions: [
        { id: "liberar-onda", name: "Liberar onda e reservar estoque", states: ["Rascunho"], fields: [] },
        { id: "concluir-onda", name: "Concluir onda", states: ["Liberada"], fields: [] },
        { id: "cancelar-onda", name: "Cancelar onda e liberar reservas", states: ["Liberada"], fields: [
            { id: "motivo", label: "Motivo do cancelamento", type: "textarea", required: true },
        ] },
    ],
    grids: [{ id: "pedidosOnda", title: "Pedidos da onda", limit: 50, fields: [
        { id: "pedido", label: "Pedido", type: "reference", source: "pedidos", required: true, states: ["Aguardando separação"] },
    ] }],
};
const ordersMenu = configured.logistica.menu.find(([, keys]) => keys.includes("pedidos"))[1];
ordersMenu.splice(ordersMenu.indexOf("pedidos") + 1, 0, "ondas", "conferencia-saida");
const warehouseTransfers = configured.logistica.pages.transferencias;
warehouseTransfers.fields.push({ id: "origem", label: "Localização de origem", type: "text", calculated: true });
warehouseTransfers.columns.splice(1, 0, "origem");
const transferDestination = { id: "destino", label: "Filial de destino", type: "branch-destination", required: true };
const transferHistory = [
    { id: "unidadeOrigem", label: "Filial de origem", type: "text", calculated: true },
    { id: "despachadoEm", label: "Data da expedição", type: "date", calculated: true },
    { id: "confirmadoEm", label: "Data da conferência", type: "date", calculated: true },
    { id: "recebido", label: "Quantidade recebida", type: "number", calculated: true },
    { id: "divergencia", label: "Quantidade divergente", type: "number", calculated: true },
    { id: "motivo", label: "Motivo da divergência ou do retorno", type: "text", calculated: true },
];
const transferReason = { id: "motivo", label: "Motivo do retorno", type: "textarea", required: true };
const transferReturn = { id: "retornar-transf", name: "Registrar retorno à origem", states: ["Em trânsito"], fields: [transferReason] };
const opticalTransfer = configured.oticas.pages.transferencias;
opticalTransfer.fields.splice(opticalTransfer.fields.findIndex(field => field.id === "destino"), 1,
    { ...transferDestination, label: "Loja de destino" });
opticalTransfer.fields.push(...transferHistory,
    { id: "skuTransferido", label: "SKU despachado", type: "text", calculated: true },
    { id: "barraTransferida", label: "Código de barras despachado", type: "text", calculated: true });
opticalTransfer.columns.splice(2, 0, "unidadeOrigem");
const opticalReceipt = opticalTransfer.actions.find(action => action.id === "receber-transf");
opticalReceipt.states = ["Aguardando recebimento"];
opticalReceipt.fields.push({ id: "produtoDestino", label: "Produto cadastrado na loja de destino", type: "reference", source: "produtos" });
opticalTransfer.actions.push(transferReturn);

configured.logistica.pages["transferencias-filiais"] = {
    name: "Transferências entre filiais", create: true, initial: "Rascunho", mutable: ["Rascunho"],
    fields: [
        { id: "nome", label: "Referência da transferência", type: "text", required: true },
        ...warehouseTransfers.fields.filter(field => ["lote", "data"].includes(field.id)),
        transferDestination,
        { id: "quantidade", label: "Quantidade a transferir", type: "number", required: true, min: 1, step: 1 },
        { id: "obs", label: "Observações", type: "textarea" },
        ...transferHistory,
        { id: "depositanteOrigem", label: "Depositante de origem", type: "text", calculated: true },
        { id: "localDestino", label: "Localização recebida", type: "text", calculated: true },
    ],
    columns: ["nome", "lote", "unidadeOrigem", "destino", "quantidade", "recebido", "status"],
    actions: [
        { id: "despachar", name: "Despachar lote", states: ["Rascunho"], fields: [] },
        { id: "receber-transf", name: "Receber lote", states: ["Aguardando recebimento"], fields: [
            ...opticalReceipt.fields.filter(field => field.id !== "produtoDestino"),
            { id: "depositante", label: "Depositante cadastrado na filial de destino", type: "reference", source: "depositantes" },
            { id: "local", label: "Localização no destino", type: "text" },
        ] },
        transferReturn,
    ],
};
const supportMenu = configured.logistica.menu.find(([, keys]) => keys.includes("transferencias"))[1];
supportMenu.splice(supportMenu.indexOf("transferencias") + 1, 0, "transferencias-filiais");
configureWarehouse(configured.logistica);
configureTransport(configured.logistica);
configureFreightDocuments(configured.logistica);
configureLogisticsTeam(configured.logistica);
configureWorkOrders(configured.logistica);
configureLogisticsOffice(configured.logistica);
configureDeliveryTracking(configured.logistica);
configured.oticas.pages.movimentos.fields.push({ id: "produto", label: "Produto", type: "reference", source: "produtos", calculated: true });
configured.oticas.pages.produtos.fields.push({id:"minimo",label:"Estoque mínimo da loja",type:"number",min:0,step:1});
configured.oticas.pages["painel-loja"]={name:"Painel da ótica",fields:[]};
configured.oticas.pages["atendimento-dia"]={name:"Horários e fila",fields:[]};
configured.oticas.menu.find(([,keys])=>keys.includes("agenda"))[1].unshift("atendimento-dia");
configured.oticas.pages.agenda.actions.push({id:"registrar-chegada",name:"Registrar chegada",states:["Agendada","Confirmada"],fields:[]});
const counter=configured.oticas.pages["fila-balcao"];
counter.actions.push({id:"cancelar-fila",name:"Registrar desistência",states:["Na fila"],fields:[
    {id:"motivo",type:"text",label:"Motivo da desistência",required:true}
]});
counter.fields.push(...Object.entries({chegada:"Chegada",chamada:"Início do atendimento",encerrado:"Fim do atendimento",
    resultado:"Resultado",motivo:"Motivo do encerramento"}).map(([id,label])=>({id,label,type:"text",calculated:true})));
configured.oticas.pages.equipe.fields.find(field=>field.id==="pin").label="PIN da fila · 4 a 12 dígitos";
const opticalSteps=["Pedido feito","Lentes no laboratório","Montagem na loja","Pronto para retirar","Retirado"];
configured.oticas.pages.acompanhamento={
    name:"Acompanhe seus óculos",create:true,initial:"Ativo",
    fields:[
        {id:"nome",label:"Óculos · descrição pública",type:"text",required:true},
        {id:"cliente",label:"Cliente",type:"reference",source:"clientes",required:true},
        {id:"os",label:"Ordem de serviço",type:"reference",source:"ordens-servico"},
        {id:"status",label:"Status do link",type:"select",values:["Ativo","Desativado"],required:true},
        {id:"validade",label:"Link válido até",type:"date",required:true},
        {id:"modo",label:"Atualização da etapa",type:"select",values:["Manual","Pela ordem de serviço"],required:true},
        {id:"etapa",label:"Etapa mostrada ao cliente",type:"select",values:opticalSteps,required:true},
        {id:"previsao",label:"Previsão para retirar",type:"date"},
        {id:"saldo",label:"Falta pagar na retirada (R$)",type:"number",min:0,step:0.01},
        {id:"mostrarSaldo",label:"Publicar saldo na retirada",type:"checkbox"},
        {id:"mostrarNome",label:"Mostrar primeiro nome",type:"checkbox"},
        {id:"recado",label:"Recado público",type:"textarea"},
        {id:"obs",label:"Observações internas",type:"textarea"},
        {id:"codigo",label:"Código do pedido",type:"text",calculated:true},
        {id:"acessos",label:"Acessos",type:"number",calculated:true},
    ],
    columns:["nome","cliente","codigo","etapa","previsao","acessos","validade","status"],
    actions:[{id:"renovar-link",name:"Substituir link e QR",states:["Ativo"],fields:[
        {id:"validade",label:"Novo acesso válido até",type:"date",required:true}
    ]},{id:"desativar-link",name:"Desativar acesso",states:["Ativo"]}]
};
configured.oticas.menu.find(([,keys])=>keys.includes("ordens-servico"))[1].push("acompanhamento");
configured.oticas.menu[0][1].unshift("painel-loja");
configured.oticas.pages["primeiros-passos"]={
    name:"Minha ótica",create:true,initial:"Ativo",mutable:["Ativo"],
    fields:[
        {id:"nome",label:"Nome da ótica no painel",type:"text",required:true},
        {id:"responsavel",label:"Seu nome",type:"text",required:true},
        {id:"whatsapp",label:"WhatsApp com DDD",type:"text"},
        {id:"cep",label:"CEP",type:"text"},
        {id:"logradouro",label:"Logradouro",type:"text"},
        {id:"numero",label:"Número",type:"text"},
        {id:"bairro",label:"Bairro",type:"text"},
        {id:"cidade",label:"Cidade",type:"text"},
        {id:"uf",label:"UF",type:"text"},
        {id:"equipeTipo",label:"Quem atende na loja?",type:"select",values:["Só eu","Eu e minha equipe"]},
        {id:"prioridade",label:"O que quer acompanhar primeiro?",type:"select",values:["Estoque","Dinheiro","Trazer clientes de volta"]},
        ...Object.entries({
            oculos:"Trabalho com óculos de grau sob medida",exames:"Faço exames na loja",
            crediario:"Aceito crediário ou cheque",ocultarMarketing:"Ocultar Marketing no menu",
            ocultarCatalogos:"Ocultar Catálogos auxiliares no menu",ocultarTesouraria:"Ocultar Tesouraria e cobrança no menu",
            ocultarFinanceiro:"Ocultar indicadores financeiros",ocultarEstoque:"Ocultar indicadores de estoque",
            ocultarAtendimento:"Ocultar indicadores de atendimento e pós-venda"
        }).map(([id,label])=>({id,label,type:"checkbox"}))
    ],columns:["nome","responsavel","prioridade","equipeTipo"]
};
configured.oticas.pages["otica-exemplo"]={name:"Ótica de demonstração",fields:[]};
configured.oticas.menu[0][1].push("primeiros-passos","otica-exemplo");
configured.oticas.pages.vendas.fields.push(
    {id:"data",label:"Confirmação",type:"date",calculated:true},
    {id:"bruto",label:"Subtotal dos itens",type:"number",calculated:true},
    {id:"valor",label:"Venda líquida",type:"number",calculated:true},
    {id:"recebivel",label:"Após uso de crédito",type:"number",calculated:true}
);
configured.oticas.pages.cashback.fields.push({id:"saldo",label:"Crédito restante",type:"number",calculated:true});

for (const [slug,anchor] of [["advocacia","config-escritorio"],["oticas","integracoes"]]) {
    const product = configured[slug];
    product.pages["email-proprio"] = { name: "E-mail próprio", fields: [] };
    const group = product.menu.find(([,keys]) => keys.includes(anchor))[1];
    group.splice(group.indexOf(anchor) + 1, 0, "email-proprio");
}

configured.oticas.pages["regua-pix"]={name:"Régua de cobrança Pix",fields:[]};
configured.oticas.pages["menu-loja"]={name:"Menu da loja",fields:[]};
configured.oticas.menu.find(([,keys])=>keys.includes("receber"))[1].push("regua-pix");
configured.oticas.menu.find(([,keys])=>keys.includes("email-proprio"))[1].push("menu-loja");

function field(input) {
    const options = (input.values || []).map(value => Array.isArray(value)
        ? { value: String(value[0]), label: String(value[1]) }
        : { value: String(value), label: String(value) });
    return {
        key: input.id, label: input.label, kind: input.type,
        required: input.required || undefined, source: input.source,
        min: input.min, max: input.max, step: typeof input.step === "number" ? input.step : undefined,
        calculated: input.calculated || undefined,
        group: input.celula ? input.celula.replace("-", " · ").toUpperCase() : input.group,
        hideIf: input.hideIf, depends: input.depends, requirements: input.states,
        options: options.length ? options : undefined,
    };
}

const catalog = Object.entries(configured).map(([slug, domain]) => ({
    slug,
    groups: domain.menu.map(([label, keys]) => ({ label, keys })),
    resources: Object.entries(domain.pages).map(([key, page]) => ({
        key, kind: page.store || key, label: page.name,
        create: Boolean(page.create), publicReference: slug === "editais" && key !== "alertas",
        fields: page.fields.map(field),
        columns: page.columns,
        mutable: page.mutable,
        initial: page.initial,
        actions: page.actions?.map(action => ({
            key: action.id, label: action.name, states: action.states, fields: (action.fields || []).map(field),
        })),
        groups: (slug === "oticas" ? context.window.TonniOticas.grids?.[key] : page.grids ?? [])?.map(group => ({
            key: group.id, label: group.title, limit: group.limit, fields: group.fields.map(field),
        })),
    })),
}));

for (const product of catalog) for (const resource of product.resources) {
    for (const part of [resource, ...resource.groups ?? [], ...resource.actions ?? []]) {
        const keys = part.fields.map(field => field.key);
        if (new Set(keys).size !== keys.length)
            throw new Error(`Campos repetidos em ${product.slug}/${resource.key}/${part.key}`);
    }
}
const json = JSON.stringify(catalog, null, 2) + "\n";
if (process.argv.includes("--check")) {
    if ((await readFile(destination, "utf8")).replaceAll("\r\n", "\n") !== json)
        throw new Error("Atualize o catálogo a partir dos formulários de referência.");
} else await writeFile(destination, json, "utf8");
for (const item of catalog) console.log(item.slug + " " + item.resources.length);
