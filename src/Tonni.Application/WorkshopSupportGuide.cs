using Tonni.Infrastructure;

namespace Tonni.Application;

public static class WorkshopSupportGuide
{
    public const string Path = "/chamados/tutorial.pdf";
    public const string ListHelp = "Use a busca por assunto ou protocolo e o filtro de situação. Abra um chamado para acompanhar " +
        "as respostas e os anexos. Para pedir ajuda, clique em Abrir chamado e descreva o que aconteceu.";
    public const string ConversationHelp = "Consulte o histórico de mensagens e a situação do chamado. Se a resposta estiver disponível, " +
        "escreva a mensagem, acrescente os anexos necessários e clique em Enviar resposta.";

    public static bool Supports(string? segment) => segment is "extintores" or "agua-e-gas";

    public static (byte[] Content, string Name) CreatePdf(string segment) => segment switch
    {
        "extintores" => (CreateExtinguishersPdf(), "tutorial-tonni-extintores.pdf"),
        "agua-e-gas" => (CreateWaterPdf(), "tutorial-tonni-agua-e-gas.pdf"),
        _ => throw new MissingRecord()
    };

    private static byte[] CreateExtinguishersPdf()
    {
        var tint = new ReportColor(229, 239, 250);
        return PdfReport.CreateStyled("Tutorial de Extintores", [
            new("Como operar na filial e pedir ajuda quando precisar."),
            new(""),
            new("1. Confira a empresa e a filial", tint, KeepWithNext: true),
            new("Use a opção de contexto no cabeçalho para selecionar a unidade em que vai trabalhar."),
            new("Comece pelo cadastro do cliente e dos extintores vinculados à unidade."),
            new(""),
            new("2. Acompanhe a ordem da coleta à entrega", tint, KeepWithNext: true),
            new("Abra o Quadro de ordens, selecione o cliente e informe o responsável e o prazo."),
            new("Registre recebimento, lote e inspeção. Prepare o orçamento e registre o aceite."),
            new("Conclua a manutenção ou recarga, aplique os selos, emita o certificado e"),
            new("registre a entrega. Consulte a cobrança vinculada à ordem quando disponível."),
            new(""),
            new("3. Planeje validades e recebimentos", tint, KeepWithNext: true),
            new("No Painel de validades, filtre por filial e período para localizar revisões próximas."),
            new("A partir de uma inspeção registrada, programe uma recarga ou agende a próxima visita."),
            new("Em Contas a receber, confira o saldo antes de gerar o Pix quando configurado."),
            new(""),
            .. SupportInstructions(tint, "da ordem")
        ], brand: new("Tonni Extintores", new(25, 73, 121), "Guia de uso e Suporte Técnico", null, new(232, 124, 65)));
    }

    private static byte[] CreateWaterPdf()
    {
        var tint = new ReportColor(229, 245, 253);
        return PdfReport.CreateStyled("Tutorial de Água e Gás", [
            new("Primeiros passos para registrar pedidos, concluir entregas e pedir ajuda."),
            new(""),
            new("1. Prepare a filial", tint, KeepWithNext: true),
            new("Confira a empresa e a filial no cabeçalho antes de cadastrar clientes e produtos."),
            new("Confira o estoque dos produtos e a tabela de preços por bairro e vigência."),
            new("Use Vasilhames e cascos para consultar as trocas e Tipos de vasilhame para os vínculos."),
            new(""),
            new("2. Registre o pedido e faça a entrega", tint, KeepWithNext: true),
            new("Em Pedido de entrega, clique em Iniciar operação e confira o cliente."),
            new("Confirme produto, quantidade, endereço e taxa nas primeiras etapas."),
            new("Registre a separação e inclua o pedido em uma rota. Confira o entregador e as paradas."),
            new("Faça o despacho e registre a entrega e os vasilhames devolvidos em cada parada."),
            new("Se o pedido não for entregue, informe o motivo na rota para programar nova tentativa."),
            new(""),
            new("3. Confira valores e feche o movimento", tint, KeepWithNext: true),
            new("Registre o recebimento no pedido. Confira o recibo em Recebíveis e venda a prazo."),
            new("Na conciliação da rota, compare recebimentos por meio de pagamento e saldo a prazo."),
            new("Use Fechamento mensal para conferir as revisões por competência e baixar o PDF."),
            new(""),
            .. SupportInstructions(tint, "do pedido")
        ], brand: new("Tonni Água e Gás", new(22, 121, 173), "Guia de uso e Suporte Técnico", null, new(255, 140, 72)));
    }

    private static ReportLine[] SupportInstructions(ReportColor tint, string reference) =>
    [
        new("4. Abra e acompanhe um chamado", tint, KeepWithNext: true),
        new("Use Suporte Técnico no topo ou no menu, selecione a categoria e explique o que"),
        new("tentou fazer, o que esperava e o que apareceu. Cite o protocolo ou código " + reference + "."),
        new("Você pode anexar até 12 arquivos que somem no máximo 3 MB por envio."),
        new("Use imagens PNG, JPG ou WebP, ou arquivos PDF, TXT e CSV. Evite incluir senhas."),
        new("Em Ver chamados, busque por assunto ou protocolo e abra a conversa. Consulte"),
        new("as respostas do suporte, baixe os arquivos e responda no mesmo chamado.")
    ];
}
