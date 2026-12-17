using System.Globalization;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

public sealed record RentalHelpTopic(string Key, string Category, string Title, string SearchTerms, string[] Steps,
    string Path, string Action, Func<Access, bool>? CanRead = null);

public sealed record RentalHelpResults(string Search, string? Category, IReadOnlyList<string> Categories, IReadOnlyList<RentalHelpTopic> Topics);

internal static class RentalWorkflowHelp
{
    private const string Equipment = "Acervo e clientes";
    private const string Rental = "Locações e contratos";
    private const string Logistics = "Entregas e devoluções";
    private const string Money = "Financeiro e relatórios";
    private const string Documents = "Lembretes e documentos";
    private const string Settings = "Plano e canais";
    private static readonly CompareInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;

    private static bool Admin(Access access) => access.Unit.Administrator;
    private static bool Finance(Access access) => access.Unit.Can(Permission.Finance);
    internal static bool CanOpenRental(Access access) => Admin(access) && Finance(access);
    private static bool Clients(Access access) => access.CanAccessClients("locacao", manage: true);

    private static readonly RentalHelpTopic[] Topics =
    [
        new("equipamento", Equipment, "Cadastrar um equipamento", "acervo patrimônio estoque categoria preço tarifa diária semana quinzena mês",
            ["Em Acervo de equipamentos, abra Novo equipamento e informe o nome, a categoria e o patrimônio.",
                "Para cadastrar várias unidades, informe os demais patrimônios no mesmo formulário.",
                "Em Tabela de preços por período, escolha o equipamento e registre as tarifas e a vigência."],
            "/cadastros", "Abrir acervo", CanOpenRental),
        new("cliente", Equipment, "Cadastrar cliente e contatos", "cpf cnpj telefone nota fiscal emissão endereço whatsapp",
            ["Na carteira de Clientes, escolha Cadastrar cliente e informe nome, documento e endereço da filial.",
                "Na ficha, abra Contatos da filial para registrar o telefone ou WhatsApp do contato responsável.",
                "Marque Nota fiscal solicitada na abertura da locação ou no orçamento correspondente."],
            "/clientes/novo", "Cadastrar cliente", Clients),
        new("manutencao", Equipment, "Encaminhar equipamento à manutenção", "estoque acervo conserto avaria bloquear liberar disponibilidade",
            ["Em Manutenção de equipamentos, cadastre a entrada com patrimônio, motivo, responsável e previsão, se conhecida.",
                "Confira no calendário o bloqueio e as reservas afetadas desde a entrada.",
                "Depois do serviço, confira a Prévia de liberação e registre o resultado para devolver a unidade ao acervo."],
            "/manutencao", "Abrir manutenções", Admin),

        new("abrir-locacao", Rental, "Abrir uma locação", "nova criar equipamento cliente período valor frete disponibilidade",
            ["Informe o cliente, a obra, os equipamentos do acervo e as datas de início e devolução.",
                "Confira os valores, o desconto, o frete, o vencimento e os dados de aceite.",
                "Abra a prévia de disponibilidade e confirme a abertura. Consulte a situação da entrega na ficha da locação."],
            RentalOperationsDirectory.Path + "/nova", "Abrir nova locação", CanOpenRental),
        new("converter-orcamento", Rental, "Converter orçamento aprovado em reserva", "proposta orçamento cliente aprovar locação disponibilidade",
            ["Crie um orçamento com o cliente, o período, os equipamentos e o frete, quando aplicável.",
                "Após obter o aceite, registre a aprovação e confira a Prévia de conversão em reserva.",
                "Confirme a reserva e abra a operação vinculada para registrar o contrato depois das aprovações internas aplicáveis."],
            "/orcamentos", "Abrir orçamentos", CanOpenRental),
        new("prorrogar", Rental, "Prorrogar o contrato", "renovar estender novo período data prazo disponibilidade",
            ["Localize o contrato em Prorrogações e cancelamentos.",
                "Crie a alteração com o novo prazo, o valor acordado para o período adicional e o motivo.",
                "Confira os conflitos e confirme a alteração na ficha. A reserva e o calendário passam a usar a nova data."],
            "/prorrogacoes", "Abrir prorrogações", CanOpenRental),
        new("pdfs", Rental, "Obter contrato e recibos em PDF", "documento imprimir assinatura cobrança comprovante retirada devolução",
            ["Abra a locação e consulte o documento da etapa de contrato registrada.",
                "Na devolução registrada, use o recibo das unidades recebidas.",
                "Com permissão Financeiro, abra a cobrança e consulte o recibo de cada baixa."],
            RentalOperationsDirectory.Path, "Abrir carteira de locações"),
        new("cancelar", Rental, "Cancelar antes da saída", "cancelamento reserva contrato liberar equipamento retirar",
            ["Se a locação ainda não tem contrato, abra a reserva e confira a Prévia de cancelamento.",
                "Se o contrato está registrado, crie uma alteração de cancelamento antes de confirmar qualquer saída.",
                "Informe o motivo e confirme na ficha. As unidades ficam disponíveis e a decisão fica no histórico."],
            "/prorrogacoes", "Abrir alterações de contrato", Admin),

        new("agendar-entrega", Logistics, "Agendar e confirmar entrega", "obra expedição retirada agenda endereço responsável comprovante",
            ["Abra a agenda e escolha uma locação com contrato registrado. Informe endereço, data, horário e responsável.",
                "Após entregar, abra Retiradas e saídas e localize a operação. Confira a data, quem recebeu e os equipamentos.",
                "Confira a prévia de saída, anexe o comprovante quando aplicável e confirme a entrega."],
            "/entregas", "Abrir agenda de entregas", Admin),
        new("devolver", Logistics, "Registrar a devolução de equipamentos", "coleta retorno recebimento vistoria fechamento estoque",
            ["Encontre a locação por cliente, código ou patrimônio em Devoluções de equipamentos.",
                "Selecione as unidades recebidas, informe a data, confira a prévia e confirme o recebimento.",
                "Use Vistoriar unidades devolvidas para liberar ou encaminhar à manutenção cada equipamento."],
            RentalDeliveries.ReturnPath, "Abrir devoluções"),
        new("devolucao-parcial", Logistics, "Receber somente parte dos equipamentos", "parcial saldo restante unidades vistoria devolução fracionada",
            ["Abra a locação na lista de devoluções e selecione somente as unidades que chegaram.",
                "Confira a prévia parcial e grave o recebimento. Vistorie os equipamentos recebidos.",
                "Volte à mesma locação para registrar a chegada das unidades restantes, que continuam no saldo em aberto."],
            RentalDeliveries.ReturnPath, "Abrir devoluções"),
        new("devolucao-antecipada", Logistics, "Registrar devolução antes do prazo", "antecipar devolução antecipada crédito recalcular data acerto",
            ["Informe a data real do recebimento. A prévia compara essa data à devolução prevista no contrato.",
                "Depois da vistoria, o Financeiro pode conferir o ajuste de devolução no acerto.",
                "Se houver crédito acordado, registre o valor e a justificativa no ajuste e confira o total antes de concluir."],
            RentalDeliveries.ReturnPath, "Abrir devoluções"),

        new("registrar-baixa", Money, "Registrar baixa de um recebimento", "pagamento quitado parcelas recebível pix dinheiro data comprovante",
            ["Em Parcelas e recebimentos, encontre a conta a receber pelo cliente, contrato ou protocolo.",
                "Escolha a parcela, informe data, valor, meio de pagamento e conta de caixa.",
                "Confira a prévia e confirme a baixa. O saldo é atualizado e o recibo aparece na ficha."],
            "/contas-a-receber", "Abrir parcelas e recebimentos", CanOpenRental),
        new("recebimento-parcial", Money, "Receber uma cobrança em partes", "pagamento parcial fracionar saldo pendente parcelamento parcelas",
            ["Se o cliente vai pagar uma parte agora, selecione a parcela e lance apenas o valor que entrou.",
                "O restante permanece no saldo da parcela. Registre cada novo recebimento até a quitação.",
                "Antes da primeira baixa, use Parcelar cobrança para dividir o total em vencimentos diferentes, se essa for a condição acordada."],
            "/contas-a-receber", "Abrir parcelas e recebimentos", CanOpenRental),
        new("vencimento", Money, "Ajustar a data de vencimento", "mudar alterar prazo pagamento parcela data final locação prorrogação",
            ["Para alterar a data de devolução do contrato, use Prorrogações e cancelamentos.",
                "Para ajustar o vencimento financeiro, abra a cobrança antes da primeira baixa e use Parcelar cobrança.",
                "Confira se as parcelas continuam somando o valor da cobrança antes de salvar."],
            "/contas-a-receber", "Abrir parcelas e recebimentos", CanOpenRental),
        new("desconto", Money, "Aplicar desconto ou ajuste de valor", "reduzir cobrança desconto reais percentual acerto crédito valor a receber",
            ["No orçamento ou na abertura da locação, informe o desconto em reais ou em percentual.",
                "Na devolução, o Financeiro pode registrar um crédito ou acréscimo justificado em Ajuste de devolução.",
                "Confira a Prévia do acerto antes de criar a conta a receber com o valor final."],
            RentalOperationsDirectory.Path, "Abrir carteira de locações", CanOpenRental),
        new("estorno", Money, "Estornar uma baixa registrada", "desfazer pagamento engano estorno recibo saldo",
            ["Na ficha da cobrança, abra o histórico da parcela e localize a baixa.",
                "Escolha Registrar estorno, informe o motivo e confirme.",
                "Confira o saldo reaberto e o recibo original identificado como estornado."],
            "/contas-a-receber", "Abrir parcelas e recebimentos", CanOpenRental),
        new("despesa", Money, "Lançar despesa ou conta a pagar", "gasto custo fornecedor saída caixa cartão despesa",
            ["Para uma despesa já paga, abra Despesas, caixa e resultado e escolha Novo lançamento.",
                "Informe a despesa, o valor, a data e, quando aplicável, o fornecedor, a categoria e a conta de caixa. Confira a prévia.",
                "Para uma obrigação a vencer, cadastre uma Conta a pagar com as parcelas e registre cada pagamento na data em que ocorrer."],
            "/financeiro", "Abrir despesas e caixa", CanOpenRental),
        new("fechamento-dia", Money, "Conferir o fechamento do dia", "diário caixa extrato saldo entradas saídas recebimentos",
            ["Abra Despesas, caixa e resultado e selecione Fechamento de hoje.",
                "Confira entradas, saídas e os registros de confirmação, devolução e cancelamento da filial.",
                "Para outro dia, ajuste o período. Os arquivos CSV e PDF seguem o recorte consultado."],
            "/financeiro", "Abrir despesas e caixa", Finance),
        new("relatorios", Money, "Encontrar relatórios de locação", "relatório receita dre inadimplência histórico equipamento patrimônio indicadores",
            ["Em Relatórios de locação, busque pelo nome ou escolha uma categoria.",
                "Escolha uma visão disponível, como Receita, DRE, Inadimplência ou Histórico de equipamento.",
                "Informe o período e os filtros e confira os registros de origem antes de exportar."],
            RentalManagementReports.Path, "Abrir relatórios", access => RentalManagementReports.CanRead(access.Unit)),

        new("lembrete", Documents, "Criar um lembrete", "agendar aviso contrato cliente cobrança mensagem prazo painel",
            ["Escolha Novo lembrete e informe assunto, cliente ou contrato, data e horário de Brasília.",
                "Selecione o canal e carregue os vínculos para escolher destinatário ou documento quando aplicável.",
                "Confira a prévia e acompanhe a situação na ficha ou em Notificações para avisos do painel."],
            "/lembretes/novo", "Criar lembrete", Admin),
        new("horario-aviso", Documents, "Programar a hora dos avisos de vencimento", "vencimento horário hora lembrete cobrança agenda notificação",
            ["Em Lembretes e documentos, abra Avisos diários de vencimento.",
                "Escolha a hora de Brasília, os tipos de vencimento e o canal disponível na filial.",
                "Ative a programação e acompanhe a última conferência e os avisos no histórico."],
            RentalReminders.DailyPath, "Abrir avisos diários", access => Admin(access) && access.Unit.Can(Permission.Operations)),
        new("documento-cliente", Documents, "Anexar documentos do cliente", "guardar rg comprovante contrato assinado biblioteca foto pdf cliente",
            ["Em Lembretes e documentos, abra Documentos e escolha Anexar documento.",
                "Selecione o cliente ou contrato, informe o título e o tipo e anexe o arquivo. Para vincular somente ao cliente, é necessário acesso a Clientes.",
                "Ao salvar, o arquivo fica associado à origem e disponível aos usuários autorizados naquela filial."],
            "/lembretes?guia=documentos", "Abrir documentos", Admin),

        new("whatsapp", Settings, "Conferir o canal de WhatsApp", "conectar whatsapp aviso cobrança empresa canal integração mensagem",
            ["Em Lembretes e documentos, abra Configuração de canais e confira a disponibilidade do WhatsApp na filial.",
                "Quando o envio estiver habilitado, crie um lembrete e selecione um contato com telefone e DDD.",
                "Confira o destinatário na prévia e acompanhe as tentativas no histórico."],
            "/lembretes?guia=canais", "Conferir canais", Admin),
        new("plano", Settings, "Consultar plano e faturas", "premium assinatura contratar plano mensal cartão pix vigência empresa",
            ["No contexto da matriz, abra Ajustes e escolha Meu plano.",
                "Confira o plano vigente, a fatura em aberto e seu histórico.",
                "Abra a fatura para ver saldo, vencimento e o Pix quando estiver habilitado naquela emissão."],
            RentalPlanPortal.Path, "Abrir Meu plano", access => RentalPlanPortal.CanRead(access.Unit)),
        new("conta", Settings, "Solicitar ou desistir do encerramento da conta", "excluir conta encerramento prazo desistir cancelar",
            ["No contexto da matriz, abra Ajustes e escolha Encerramento da conta.",
                "Confira a empresa e digite ENCERRAR para registrar o pedido.",
                "Abra a mesma tela para consultar o prazo ou desistir em até 30 dias."],
            RentalAccountClosure.Path, "Abrir Encerramento da conta", RentalAccountClosure.MayManage)
    ];

    public static RentalHelpResults Find(Access access, string? query, string? category)
    {
        var search = CompanyService.Text(query, "Busca do fluxo guiado", 100, false);
        var available = Topics.Where(topic => (topic.CanRead?.Invoke(access) ?? true)
            && RentalModules.CanNavigate(access, topic.Path.Split('?', 2)[0])).ToArray();
        var groups = available.Select(topic => topic.Category).Distinct().ToArray();
        var selected = groups.Contains(category) ? category : null;
        var terms = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new(search, selected, groups, available.Where(topic =>
            (selected is null || topic.Category == selected) && Matches(topic, terms)).ToArray());
    }

    private static bool Matches(RentalHelpTopic topic, string[] words)
    {
        if (words.Length == 0) return true;
        var description = string.Join(" ", topic.Title, topic.Category, topic.SearchTerms, string.Join(" ", topic.Steps));
        return words.All(word => Portuguese.IndexOf(description, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
    }
}
