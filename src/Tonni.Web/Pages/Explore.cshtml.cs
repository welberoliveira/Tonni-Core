using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed record TourScene(string Label,string Title,string Note,string[] Items);
[AllowAnonymous]
public sealed class ExploreModel(IServiceProvider services) : PageModel
{
    public Product Product => services.GetRequiredService<Product>();
    public TrialConfiguration Options => services.GetRequiredService<TrialConfiguration>();
    public ExpansionModule Catalog => ExpansionCatalog.For(Product.Slug)!;
    public TourScene[] Scenes { get; private set; }=[];
    public bool Auto { get; private set; }
    public IActionResult OnGet(string? modo)
    {
        if (services.GetService<TrialConfiguration>()==null) return NotFound();
        Auto=modo=="demo";
        Scenes=Product.Slug switch
        {
            "oticas" => [
                new("Balcão","Agende a visita","Escolha o horário e registre a chegada para organizar a fila.",["Clara Alves","Hoje, 14h30","Atendimento confirmado"]),
                new("Ordem de serviço","Do pedido ao laboratório","Uma única ordem reúne armação, lentes e previsão de retirada.",["OS 1087","Armação azul · 1 un.","Lentes em produção"]),
                new("Estoque","Confira a disponibilidade","Verifique o saldo antes de concluir a venda.",["Modelo Azul 52","Estoque de 8 unidades","1 unidade reservada"]),
                new("Financeiro","Feche a venda","Confira os créditos e o valor que entrará no caixa.",["Venda de R$ 290,00","Crédito de R$ 40,00","Recebido R$ 250,00"]),
                new("Pós-venda","Acompanhe a retirada","O link individual mostra ao cliente somente o andamento autorizado.",["Pedido 1087","Pronto para retirar","Link individual ativo"])],
            "contabilidade" => [
                new("Carteira","Organize o escritório","Veja os clientes que exigem atenção na competência.",["12 clientes","2 notas pendentes","1 obrigação no prazo"]),
                new("Diário","Confira as partidas","Revise as contas antes de confirmar as notas selecionadas.",["2 notas de entrada","Débito de R$ 52,50","Crédito de R$ 52,50"]),
                new("Portal","Compartilhe com o contador","Defina as permissões e o prazo do convite.",["Cliente Alvorada","Consulta de XML","Convite aceito"])],
            "logistica" => [
                new("Armazém","Receba uma carga","Registre o lote e confira a quantidade antes de liberar o saldo.",["Lote A-017","Doca 2 · endereço A-01","9 unidades disponíveis"]),
                new("Separação","Agrupe os pedidos","Reserve os itens por endereço e confira a quantidade separada.",["Onda 031 · 2 pedidos","4 unidades reservadas","5 unidades livres"]),
                new("Entrega","Acompanhe a expedição","Acompanhe o romaneio e registre a entrega no destino.",["Romaneio 347","Rota Centro","2 pedidos entregues"])],
            "advocacia" => [
                new("Carteira","Organize os processos","Acompanhe as etapas e os responsáveis de cada caso.",["Caso 2026-018","Equipe cível","Em análise"]),
                new("Agenda","Antecipe os prazos","Confira as atividades da semana e os próximos compromissos.",["3 prazos em aberto","Audiência às 14h","1 diligência"]),
                new("Honorários","Confira o recebimento","Acompanhe as parcelas do contrato e os repasses.",["Contrato de R$ 900,00","1 de 3 parcelas pagas","Saldo de R$ 600,00"])],
            "recarga" => [
                new("Estações","Encontre um conector","Consulte a disponibilidade por estação.",["Parque Central","Conector 02","Disponível"]),
                new("Sessão","Veja a energia consumida","Acompanhe a sessão e revise a medição final.",["5 kWh","R$ 2,30 por kWh","Sessão encerrada"]),
                new("Receita","Confira a cobrança","Confira o valor medido e o lançamento financeiro.",["Consumo de 5 kWh","Total de R$ 11,50","Baixa registrada"])],
            "editais" => [
                new("Editais","Pesquise oportunidades","Consulte avisos por órgão, município, objeto e período.",["Material escolar","Município fictício","Propostas abertas"]),
                new("Atas","Localize atas de registro de preços","Consulte a vigência e o órgão responsável.",["Ata 042","Vigência de 12 meses","Em vigor"]),
                new("Contratos","Confira os contratos","Compare objeto e valor e exporte os resultados.",["Contrato 112","Material escolar","CSV disponível"])],
            "videoconferencia" => [
                new("Entrada","Prepare a reunião","Faça um teste local dos dispositivos antes de entrar.",["Reunião de equipe","Microfone pronto","Câmera desligada"]),
                new("Sala","Receba os participantes","A organização controla a admissão e as permissões.",["3 participantes","1 convidado aguardando","Chat aberto"]),
                new("Colaboração","Organize a discussão","Apresente materiais, registre notas e divida o grupo.",["2 salas simultâneas","5 notas no quadro","Enquete encerrada"])],
            _=>[]
        };
        return Page();
    }
}
