// Extensões nativas do Core a partir dos cadastros do protótipo.
export function configureLaw({ pages, menu }) {
    const text = (id, label, required = false, type = "text") => ({ id, label, type, required });
    const date = (id, label, required = true) => text(id, label, required, "date");
    const ref = (id, label, source) => ({ ...text(id, label, false, "reference"), source });
    const select = (id, label, values, required = false) => ({ ...text(id, label, required, "select"), values });
    const number = (id, label, min, max, step = 1, required = true) =>
        ({ ...text(id, label, required, "number"), min, max, step });
    const money = (id, label, min = 0.01, required = true) => number(id, label, min, 999999999.99, 0.01, required);
    const read = (id, label, type = "text") => ({ ...text(id, label, false, type), calculated: true });
    const action = (id, name, states, ...fields) => ({ id, name, states, fields });
    const page = (name, initial, fields, columns, actions = []) => ({
        name, create: true, initial, fields, columns: ["nome", ...columns, "status"], actions
    });
    const client = ref("cliente", "Cliente", "clientes");
    const supplier = ref("fornecedor", "Fornecedor", "fornecedores");
    const process = ref("processo", "Processo", "processos");
    const notes = text("obs", "Observações", false, "textarea");
    const reason = text("motivo", "Motivo", true, "textarea");
    const name = text("nome", "Descrição", true);
    const amount = money("valor", "Valor (R$)");
    const due = date("data", "Vencimento");
    const why = read("motivo", "Motivo");
    const methods = ["Pix", "Boleto", "Cartão", "Cartão recorrente", "Dinheiro", "Débito automático", "Transferência"];
    const method = select("meio", "Forma de pagamento", methods);
    const scheduleType = select("tipo", "Tipo de compromisso", ["Prazo processual", "Audiência", "Perícia",
        "Sustentação oral", "Reunião com o cliente", "Protocolo administrativo", "Diligência"]);
    const assignee = text("responsavel", "Responsável", true);
    const time = text("hora", "Hora", false, "time");
    const place = text("local", "Local ou endereço da audiência");
    const deadline = date("data", "Data fatal ou do compromisso");
    const scheduleDetails = [scheduleType, text("providencia", "Providência"), time, place, assignee,
        select("origem", "Como chegou a intimação", ["DJEN", "Domicílio Judicial Eletrônico", "Pessoal / oficial de justiça", "Em audiência", "Outro"]),
        date("disponibilizacao", "Disponibilização no diário", false), number("dias", "Prazo em dias", 1, 9999, 1, false),
        select("contagem", "Contagem", ["Dias úteis", "Dias corridos"]), text("conferente", "Conferido por"), notes];
    pages.agenda = page("Prazos e audiências", "Pendente", [
        text("nome", "Compromisso ou prazo", true), client, process, deadline,
        date("publicado", "Publicação ou intimação", false), ...scheduleDetails, why
    ], ["tipo", "data", "hora", "responsavel"], [
        action("concluir-prazo", "Concluir compromisso", ["Pendente", "Ativo"]),
        action("cancelar-prazo", "Cancelar compromisso", ["Pendente", "Ativo"], reason)
    ]);
    pages.publicacoes.actions.find(item => item.id === "prazo").fields = [deadline, ...scheduleDetails];
    pages["ordens-atendimento"] = page("Agenda e ordens de serviço", "Agendada", [
        text("nome", "Título ou serviço", true), client, date("data", "Data do atendimento"), { ...time, required: true },
        text("local", "Endereço do atendimento"), text("responsavel", "Responsável"), money("valor", "Valor (R$)", 0, false),
        notes, text("foto", "Foto ou documento", false, "file"), why
    ], ["cliente", "data", "hora", "responsavel"], [
        action("iniciar-atendimento", "Iniciar atendimento", ["Agendada"]),
        action("concluir-atendimento", "Concluir atendimento", ["Em execução"]),
        action("cancelar-atendimento", "Cancelar atendimento", ["Agendada", "Em execução"], reason)
    ]);
    pages["painel-prazos"] = { name: "Calendário e vencimentos", fields: [] };
    pages.fornecedores = page("Fornecedores e parceiros", "Ativo", [
        text("nome", "Nome ou razão social", true), text("documento", "CNPJ ou CPF"), text("telefone", "WhatsApp", false, "tel"),
        text("segmento", "Segmento"), text("cidade", "Cidade")
    ], ["documento", "telefone", "segmento", "cidade"]);
    const settled = read("liquidado", "Valor liquidado (R$)", "number");
    const balance = read("saldo", "Saldo a liquidar (R$)", "number");
    const settlement = [date("liquidacao", "Data da baixa"), money("baixa", "Valor da baixa (R$)"), { ...method, required: true }, notes];
    const draft = ["Ativo", "Aberto"];
    pages.honorarios = page("Honorários e parcelas", "Aberto", [
        text("nome", "Honorário", true), client, process, money("valor", "Valor total do contrato (R$)"),
        number("parcelas", "Número de parcelas", 1, 120), date("data", "Primeiro vencimento"),
        select("periodicidade", "Periodicidade", ["Mensal", "Trimestral", "Semestral", "Anual"]),
        select("tipo", "Tipo de honorário", ["Parcela de honorário fixo", "Mensalidade de assessoria", "Honorário de êxito",
            "Reembolso de custas", "Honorário de sucumbência"]), method, text("contrato", "Número do contrato"),
        text("responsavel", "Advogado responsável"), notes,
        settled, balance, read("repasses", "Repasses comprometidos (R$)", "number"), why
    ], ["data", "valor", "parcelas", "saldo"], [
        action("gerar-parcelas", "Gerar contas a receber", draft),
        action("receber-honorario", "Receber o contrato integral", draft, date("liquidacao", "Data do recebimento", false), method),
        action("gerar-repasse", "Programar repasse", ["Parcial", "Recebido"], { ...supplier, required: true }, amount, due, notes),
        action("cancelar-honorario", "Cancelar contrato e parcelas", [...draft, "Parcelado"], reason)
    ]);
    for (const [key, label] of [["receber", "Contas a receber"], ["pagar", "Contas a pagar"], ["cobrancas", "Cobranças"]]) {
        const expense = key === "pagar";
        pages[key] = page(label, "Aberto", [
            key === "cobrancas" ? { ...name, label: "Referência" } : name, expense ? supplier : client, amount, due,
            key === "cobrancas" ? select("meio", "Meio de cobrança", ["Pix", "Boleto", "Cartão"], true) : method,
            notes, read("origemNome", "Contrato de origem"), read("parcela", "Parcela"), settled, balance, why
        ], [expense ? "fornecedor" : "cliente", "data", "valor", "saldo"], [
            action("liquidar", expense ? "Registrar pagamento" : "Registrar recebimento", ["Aberto", "Parcial"], ...settlement),
            action("cancelar-titulo", expense ? "Cancelar pagamento previsto" : "Cancelar título", ["Aberto"], reason)
        ]);
    }
    pages.caixa = page("Controle de caixa", "Rascunho", [
        name, date("data", "Data"), select("tipo", "Tipo", ["Entrada", "Saída", "Sangria"], true), amount, method,
        client, supplier, notes, read("origemNome", "Origem"), why
    ], ["data", "tipo", "valor", "meio"], [
        action("confirmar", "Confirmar movimento", ["Rascunho"]),
        action("estornar", "Estornar movimento", ["Confirmado"], date("data", "Data do estorno"), reason)
    ]);
    pages["extrato-financeiro"] = { name: "Extrato do caixa", fields: [] };
    pages.financeiro = { name: "Financeiro do escritório", fields: [] };
    pages["custo-hora"] = page("Custo da hora do escritório", "Simulado", [
        text("nome", "Cenário", true), number("advogados", "Profissionais", 1, 30), number("horasDia", "Horas por dia", 2, 8),
        number("dias", "Dias por mês", 18, 23), number("horasCaso", "Horas do caso", 1, 300),
        number("inad", "Inadimplência (%)", 0, 30, 1), money("equipe", "Equipe (R$)", 0),
        money("aluguel", "Aluguel (R$)", 0), money("sistemas", "Sistemas (R$)", 0), money("retirada", "Retirada (R$)", 0),
        money("tabela", "Hora de referência (R$)", 0), number("imposto", "Impostos (%)", 0, 99.99, 0.01),
        number("margem", "Margem desejada (%)", 0, 99.99, 0.01),
        read("custoMes", "Custo mensal (R$)", "number"), read("custoHora", "Custo por hora (R$)", "number"),
        read("horaAlvo", "Hora para a margem desejada (R$)", "number"), read("totalCaso", "Estimativa do caso (R$)", "number"),
        read("totalTabela", "Caso pela referência (R$)", "number")
    ], ["custoMes", "custoHora", "horaAlvo", "totalCaso"]);
    menu[0][1].unshift("painel-prazos");
    menu[0][1].push("ordens-atendimento");
    menu[1] = ["Documentos", ["documentos", "historico"]];
    menu.splice(2, 0, ["Financeiro", ["financeiro", "honorarios", "receber", "cobrancas", "fornecedores", "pagar",
        "caixa", "extrato-financeiro", "custo-hora"]]);
}
