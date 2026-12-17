using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow(ExpansionDirectory directory)
{
    private string Slug => directory.Slug;
    private static readonly string[] OrderTransitions=["enviar-os","autorizar-os","recusar-os","revisar-os",
        "iniciar-os","aguardar-os","retomar-os","finalizar-os","entregar-os","cancelar-os"];
    private static readonly Dictionary<(string Module, string Page), string[]> Implemented = new()
    {
        [("logistica", DeliveryTracking.Driver)] = ["substituir-acesso","revogar-acesso"],
        [("logistica", DeliveryTracking.Gps)] = ["substituir-acesso","revogar-acesso"],
        [("logistica", DeliveryTracking.Settings)] = ["pausar-avisos"],
        [("logistica", DeliveryTracking.Route)] = ["falha-entrega","retomar-entrega","encerrar-rota","revogar-avisos"],
        [("logistica", "portal-depositante")] = ["renovar-portal","revogar-portal"],
        [("logistica", "solicitacoes-portal")] = ["aprovar-solicitacao","recusar-solicitacao"],
        [("logistica", "estoque")] = ["alocar"],
        [("logistica", "reservas-frota")] = ["cancelar-agenda"],
        [("logistica", "viagens")] = ["sair","retornar","cancelar-agenda"],
        [("logistica","ordens-oficina")] = OrderTransitions,
        [("logistica","ordens-transporte")] = OrderTransitions,
        [("logistica", "modelos-rota")] = ["programar-rota"],
        [("logistica", "cotacoes")] = ["aprovar-servico","reabrir-servico"],
        [("logistica", "faturamento")] = ["aprovar-servico","reabrir-servico"],
        [("logistica", "comissoes-frota")] = ["aprovar-comissao","cancelar-comissao"],
        [("logistica", "vales-frota")] = ["liberar-vale","estornar-vale"],
        [("logistica", "acertos-equipe")] = ["fechar-acerto","pagar-acerto","reabrir-acerto","estornar-acerto"],
        [("logistica", "pagamentos-parceiros")] = ["pagar-parceiro","cancelar-parceiro","estornar-parceiro"],
        [("logistica", "faturas-transporte")] = ["emitir-fatura","receber-fatura","estornar-recebimento","cancelar-fatura"],
        [("logistica", "checklists")] = ["validar-checklist"],
        [("logistica", "abastecimentos")] = ["abastecer"],
        [("logistica", "leituras")] = ["ler-km"],
        [("logistica", "caixa-frota")] = ["lancar-frota"],
        [("logistica", "pneus")] = ["instalar","remover"],
        [("logistica", "multas")] = ["pagar-frota"],
        [("logistica", "documentos-frota")] = ["pagar-frota"],
        [("logistica", "sinistros")] = ["encerrar-sinistro"],
        [("logistica", "lembretes-frota")] = ["cumprir"],
        [("logistica", "pedidos")] = ["separar", "romaneio", "conferir-onda", "enviar-conferencia", "reenviar-conferencia"],
        [("logistica", Permission.DispatchCheck)] = ["conferir-saida"],
        [("logistica", "ondas")] = ["liberar-onda", "concluir-onda", "cancelar-onda"],
        [("logistica", BlindReceipt.Key)] = ["liberar-contagem", "contar-entrada", "recontar-entrada", "aprovar-entrada", "recusar-entrada"],
        [("logistica", "entregas")] = ["entregar"], [("logistica", "docas")] = ["conferir-doca"],
        [("logistica", "inventarios")] = ["fechar-inventario"], [("logistica", "manutencoes")] = ["fechar-manutencao"],
        [("logistica", "transferencias-filiais")] = ["despachar", "receber-transf", "retornar-transf"],
        [("advocacia", "publicacoes")] = ["prazo"], [("advocacia", "agenda")] = ["concluir-prazo", "cancelar-prazo"],
        [("advocacia", "ordens-atendimento")] = ["iniciar-atendimento", "concluir-atendimento", "cancelar-atendimento"],
        [("advocacia", "honorarios")] = ["receber-honorario", "gerar-parcelas", "gerar-repasse", "cancelar-honorario"],
        [("advocacia", "receber")] = ["liquidar", "cancelar-titulo"],
        [("advocacia", "cobrancas")] = ["liquidar", "cancelar-titulo"],
        [("advocacia", "pagar")] = ["liquidar", "cancelar-titulo"],
        [("advocacia", "caixa")] = ["confirmar", "estornar"],
        [("advocacia", "tarefas")] = ["concluir-tarefa"],
        [("advocacia", "conversas")] = ["responder-conversa","resolver-conversa","retomar-conversa"],
        [("advocacia","clientes")]=["mover-cliente"],
        [("advocacia","projetos")]=["lembrar-projeto","dispensar-lembrete"],
        [("advocacia","avisos")]=["solicitar-revisao","aprovar-pedido","recusar-pedido","retirar-pedido","encerrar-aviso"],
        [("advocacia","monitoramentos")]=["solicitar-revisao","aprovar-pedido","recusar-pedido","retirar-pedido",
            "pausar-monitoramento","retomar-monitoramento","encerrar-monitoramento"],
        [("advocacia",LegalAutomation.Flows)]=["preparar-revisao"],
        [("advocacia",LegalAutomation.Apps)]=["preparar-revisao"],
        [("advocacia",LegalAutomation.Routines)]=["executar-rotina"],
        [("advocacia",LegalAutomation.Runs)]=LegalAutomation.ReviewActions,
        [("advocacia",LegalAutomation.Queue)]=LegalAutomation.ReviewActions,
        [("advocacia","config-escritorio")]=["criar-padroes"],
        [("advocacia","fechamento-escritorio")]=["fechar-mes","reabrir-mes"],
        [("contabilidade", AccountingInvitations.Key)] = ["emitir-convite","renovar-convite","revogar-convite"],
        [("contabilidade", AccountingInvitations.Inbox)] = ["publicar-mensagem","ler-mensagem","responder-mensagem"],
        [("contabilidade", AccountingInvitations.Import)] = ["gerar-convites"],
        [("contabilidade", "catalogo-contabil")] = ["copiar-item","lancar-item"],
        [("contabilidade", "encontros")] = ["compensar","desfazer-encontro"],
        [("contabilidade", "financeiro")] = ["liquidar-titulo","reabrir-titulo"],
        [("contabilidade", "conciliacao")] = ["conciliar-titulo","desconciliar"],
        [("contabilidade", "importacoes")] = ["importar","cancelar-importacao"],
        [("contabilidade", "provisoes")] = ["provisionar"],
        [("contabilidade", "impostos")] = ["apurar"],
        [("contabilidade", "obrigacoes")] = ["concluir-obrigacao"],
        [("recarga", "comunicados")] = ["publicar-comunicado","ler-comunicado","retirar-comunicado"],
        [("recarga", "versoes-rede")] = ["publicar-versao","retirar-versao"],
        [("recarga", "retornos-rede")] = ["enviar-retorno","responder-retorno","reabrir-retorno"],
        [("recarga", "conectores")] = ["manutencao"],
        [("recarga", "carteira")] = ["creditar", "reverter-credito"],
        [("recarga", "saques")] = ["reservar", "aprovar", "rejeitar"],
        [("recarga", "cupons")] = ["emitir"],
        [("recarga", "transacoes")] = ["baixar", "estornar"],
        [("recarga", "faturas")] = ["liquidar-fatura"],
        [("oticas", "orcamentos")] = ["converter"], [("oticas", "vendas")] = ["confirmar-venda", "devolver", "cancelar-venda", "duplicar-venda"],
        [("oticas", "trocas")] = ["confirmar-troca", "inutilizar-credito"],
        [("oticas", "agenda")] = ["estado","registrar-chegada"],
        [("oticas", "fila-balcao")] = ["chamar","encerrar-atendimento","cancelar-fila"],
        [("oticas", "acompanhamento")] = ["renovar-link","desativar-link"],
        [("oticas", "ordens-servico")] = ["reservar", "laboratorio", "receber-lab", "conferir-par", "entregar-os", "cancelar-os", "ocorrencia-os"],
        [("oticas", "compras")] = ["lancar-estoque", "lancar-financeiro", "reverter-estoque", "reverter-financeiro"],
        [("oticas", "transferencias")] = ["despachar", "receber-transf", "retornar-transf"],
        [("oticas", "inventarios")] = ["ajustar", "conferir-lote", "aplicar-lote"],
        [("oticas", "receber")] = ["liquidar", "cancelar-titulo", "renegociar-titulo"],
        [("oticas", "pagar")] = ["liquidar", "cancelar-titulo"], [("oticas", "renegociacoes")] = ["cancelar-renegociacao"],
        [("oticas", "pos-venda")] = ["avancar-pos"], [("oticas", "caixa")] = ["confirmar", "estornar-transferencia-caixa"],
        [("oticas", "sessoes-caixa")] = ["fechar-caixa", "ajustar-abertura"]
    };

    public static IReadOnlyList<ExpansionAction> Actions(string slug, ExpansionResource resource)
    {
        if(slug is "advocacia" or "contabilidade" && resource.Key==OfficeInvoices.Notes)return resource.Actions??[];
        if(slug=="logistica" && ExpansionResource.FreightResource(resource.Key))return resource.Actions??[];
        var active = Implemented.GetValueOrDefault((slug, resource.Key)) ?? [];
        var result = (resource.Actions ?? []).Where(action => active.Contains(action.Key)).ToList();
        if (slug == "contabilidade" && resource.Key == "lancamentos")
            result.Add(new("estornar", "Estornar lançamento", ["Contabilizado"],
                [Field("data", "Data do estorno", "date"), Field("motivo", "Motivo", "textarea")]));
        if (slug == "contabilidade" && resource.Key == "fechamentos")
            result.AddRange([new("fechar", "Fechar competência", ["Rascunho"], []),
                new("reabrir", "Reabrir competência", ["Fechado"], [Field("motivo", "Motivo da reabertura", "textarea")])]);
        if (slug == "logistica" && resource.Key == "devolucoes")
            result.Add(new("confirmar-devolucao", "Confirmar retorno ao estoque", ["Rascunho"],
                [Field("motivo", "Motivo da devolução", "textarea")]));
        if (slug == "videoconferencia" && resource.Key == "reunioes")
            result.AddRange([new("abrir", "Abrir reunião", ["Agendada"], []), new("encerrar", "Encerrar reunião", ["Aberta"], [])]);
        if (slug == "recarga" && resource.Key == "sessoes")
            result.Add(new("cancelar-solicitacao", "Cancelar solicitação", ["Solicitada"], []));
        if (slug=="oticas" && resource.Key=="vendas" && result.FindIndex(a=>a.Key=="devolver") is >=0 and var refund)
        {
            var action=result[refund];
            result[refund]=action with {Label="Devolver itens",Fields=[
                ..action.Fields.Select(f=>f.Key is "produto" or "quantidade"?f with { Required=false }:f),
                Field("destino","Forma de restituição","select") with { Required=false,Options=[
                    new("Estorno","Estornar no meio da venda"),new("Crédito de troca","Gerar crédito de troca")] },
                Field("prazo","Validade do crédito de troca","date") with { Required=false }
            ]};
        }
        if(slug=="oticas" && resource.Key=="trocas" && result.FindIndex(a=>a.Key=="confirmar-troca") is >=0 and var trade)
            result[trade]=result[trade] with {Fields=[Field("linha","Linha da venda","number") with {Required=false,Min=1,Step=1}]};
        if (slug == "oticas" && resource.Key == "sessoes-caixa")
            result.Add(new("transferir-caixa", "Transferir entre caixas", ["Aberta"],
                [Field("destino", "Caixa de destino", "cash-destination"), Field("valor", "Valor", "number"),
                    Field("motivo", "Motivo", "textarea")]));
        return result;
    }

    public static bool Available(string slug, string page, string action, string state) => (slug, page, action) switch
    {
        ("logistica", "estoque", "alocar") => state == "Aguardando alocação",
        ("logistica", "pedidos", "separar") => state == "Aguardando separação",
        ("logistica", "pedidos", "romaneio") => state == "Separado",
        ("logistica", "entregas", "entregar") => state == "Em rota",
        ("logistica", "inventarios", _) => state == "Rascunho",
        ("logistica", "docas" or "manutencoes", _) => state != "Concluído",
        ("advocacia", "publicacoes", _) => state != "Prazo registrado",
        ("advocacia", "agenda" or "tarefas", _) => state != "Concluído",
        ("contabilidade", "financeiro", "liquidar-titulo") => state is "Em aberto" or "Parcial",
        ("contabilidade", "conciliacao", "conciliar-titulo") => state != "Conciliado",
        ("contabilidade", "obrigacoes", _) => state != "Concluído",
        ("recarga", "conectores", _) => state != "Em uso",
        _ => true
    };

    public static bool IsFinal(string slug, string page, string state) => (slug, page) switch
    {
        ("contabilidade", "lancamentos") => true,
        ("contabilidade", "financeiro") => state is "Parcial" or "Compensado" or "Liquidado",
        ("contabilidade", "conciliacao") => state == "Conciliado",
        ("contabilidade", "obrigacoes") => state == "Concluído",
        ("logistica", "recebimento") => state is not ("Aguardando alocação" or "Alocado"),
        ("logistica", "frota") => state is "Em viagem" or "Em rota" or "Na oficina",
        ("logistica", "pedidos") => state != "Aguardando separação",
        ("logistica", "transferencias") => state == "Transferida",
        ("logistica", "devolucoes") => state != "Rascunho",
        ("logistica", "inventarios" or "manutencoes" or "docas") => state == "Concluído",
        ("advocacia", "tarefas") => state == "Concluído",
        ("advocacia", "publicacoes") => state == "Prazo registrado",
        ("advocacia", "agenda") => state is not ("Ativo" or "Pendente"),
        ("advocacia", "ordens-atendimento") => state != "Agendada",
        ("advocacia", "honorarios") => state is not ("Ativo" or "Aberto"),
        ("advocacia", "receber" or "pagar" or "cobrancas") => state != "Aberto",
        ("advocacia", "caixa") => state != "Rascunho",
        ("recarga", "sessoes") => true,
        ("recarga", "conectores") => state == "Em uso",
        ("videoconferencia", "reunioes") => state != "Agendada",
        _ => false
    };

    public async Task OnSaveAsync(ExpansionResource resource, ExpansionRecord row, Dictionary<string, string> data,
        bool editing, CancellationToken ct)
    {
        switch (Slug, resource.Key)
        {
            case ("logistica", _) when ExpansionResource.FreightResource(resource.Key):
                await SaveFreightDocumentAsync(row,data,editing,ct);
                break;
            case ("advocacia" or "contabilidade",OfficeInvoices.Issuers):
                await SaveOfficeIssuerAsync(row,data,editing,ct);
                break;
            case ("advocacia" or "contabilidade",OfficeInvoices.Notes):
                await BindOfficeNoteAsync(data,false,ct);
                data["situacao"]=row.State="Pendente";
                break;
            case ("advocacia", _):
                await SaveLawAsync(resource.Key, row, data, editing, ct);
                break;
            case ("logistica", DeliveryTracking.Driver or DeliveryTracking.Gps or DeliveryTracking.Settings):
                await SaveDeliveryTrackingAsync(row,data,editing,ct);
                break;
            case ("logistica", "portal-depositante" or "preferencias-frota" or "cadastro-fiscal"):
                await SaveOfficeSettingsAsync(row,data,editing,ct);
                break;
            case ("logistica", "recebimento"):
                await directory.CheckManualInvoiceAsync(data,ct);
                await SaveReceiptAsync(row, data, editing, ct);
                break;
            case ("logistica", BlindReceipt.Key):
                await directory.CheckManualInvoiceAsync(data,ct);
                PrepareBlindReceipt(data);
                break;
            case ("logistica", "transferencias"):
                var transferredLot = await RefAsync("lotes", data, "lote", ct);
                var lotData = Read(transferredLot);
                var from = Value(lotData, "local");
                var destination = Value(data, "nome");
                Need(transferredLot.State == "Alocado" && from.Length > 0, "Aloque o lote antes de transferir.");
                Need(!string.Equals(from, destination, StringComparison.OrdinalIgnoreCase),
                    "Informe uma localização diferente da localização atual.");
                data["origem"] = from;
                lotData["local"] = destination;
                lotData.Remove("enderecoEstoque");
                if (data.TryGetValue("enderecoEstoque",out var newAddress)) lotData["enderecoEstoque"]=newAddress;
                directory.Write(transferredLot, lotData, true);
                LogStock("movimentacoes", transferredLot, row.Id, 0, 0, "Transferência para " + destination, data["data"]);
                row.State = "Transferida";
                break;
            case ("logistica", "transferencias-filiais"):
            case ("oticas", "transferencias"):
                await SaveStockTransferAsync(data, ct);
                break;
            case ("logistica", "pedidos"):
                if (editing && Read(row).TryGetValue("verificacoesSaida", out var previous))
                    data["verificacoesSaida"] = previous;
                if (editing && Read(row).TryGetValue("origemImportacao", out var originFile))
                    data["origemImportacao"]=originFile;
                if (editing && Read(row).TryGetValue("origemPortal", out var portal))
                {
                    var approved = Read(row);
                    Need(approved["lote"] == data["lote"] && approved["nome"] == data["nome"] &&
                         Number(approved,"quantidade") == Number(data,"quantidade") && approved["data"] == data["data"],
                         "Crie uma nova solicitação para alterar os dados aprovados no portal.");
                    data["origemPortal"] = portal;
                }
                row.State = "Aguardando separação";
                break;
            case ("logistica", "ondas"):
                await SaveWaveAsync(data, ct);
                break;
            case ("logistica", "inventarios"):
            case ("logistica", "devolucoes"):
                row.State = "Rascunho";
                break;
            case ("logistica","ordens-oficina" or "ordens-transporte"):
                await SaveOrderAsync(row,data,ct);
                break;
            case ("logistica","servicos-oficina" or "locais-frota" or "motivos-frota"):
                await CheckOrderCatalogAsync(row,data,ct);
                break;
            case ("logistica", "modelos-rota" or "tabelas-frete" or "regras-armazenagem" or "cotacoes"
                or "faturamento" or "faturas-transporte" or "metas-frota"):
                await SaveTransportAsync(row,data,editing,ct);
                break;
            case ("logistica", _):
                if(ExpansionResource.TeamResource(resource.Key)) await SaveTeamAsync(row,data,ct);
                else await SaveFleetAsync(row,data,editing,ct);
                break;
            case ("contabilidade", "empresas" or AccountingInvitations.Key or AccountingInvitations.Inbox or "preferencias-contabeis"):
                await SaveOfficeAsync(row,data,editing,ct);
                break;
            case ("contabilidade", "contas"):
                await SaveAccountAsync(row, data, editing, ct);
                break;
            case ("contabilidade","catalogo-contabil"):
                await CheckCatalogItemAsync(row,data,editing,ct);
                row.State=data["status"];
                break;
            case ("contabilidade","encontros"):
                await CheckSettlementAsync(data,false,ct);
                await RequireOpenPeriodAsync(data["empresa"],data["data"][..7],ct);
                break;
            case ("contabilidade", "centros"):
                await SaveCostCenterAsync(row, data, editing, ct);
                break;
            case ("contabilidade", "terceiros" or "contas-bancarias" or "financeiro" or "conciliacao" or "provisoes" or "impostos"):
                await SaveAccountingAsync(resource.Key,row,data,editing,ct);
                break;
            case ("contabilidade", "lancamentos"):
                await PreparePostingsAsync(data,ct);
                var date = DateOnly.ParseExact(Value(data, "data"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                Need(Value(data, "competencia") == date.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    "A data precisa pertencer à competência informada.");
                await RequireOpenPeriodAsync(Value(data,"empresa"), Value(data,"competencia"), ct);
                data["superioresDebito"] = await AccountAncestorsAsync(await RefAsync("contas", data, "debito", ct), ct);
                data["superioresCredito"] = await AccountAncestorsAsync(await RefAsync("contas", data, "credito", ct), ct);
                row.State = "Contabilizado";
                break;
            case ("recarga", "sessoes"):
                await ValidateChargingAccountAsync(data, ct);
                var connector = await RefAsync("conectores", data, "conector", ct);
                var connectorData = Read(connector);
                Need(connector.State == "Disponível" && Value(connectorData,"estacao") == Value(data, "estacao"),
                    "Selecione um conector disponível da estação escolhida.");
                Need(!await directory.Db.ExpansionRecords.AnyAsync(item => item.Kind == "sessoes" && item.BranchId == directory.Access.BranchId
                    && !item.Archived && (item.State == "Solicitada" || item.State == "Em recarga")
                    && item.Data.Contains(connector.Id.ToString()), ct), "Já existe uma sessão para este conector.");
                var tariff = await RefAsync("tarifas", connectorData, "tarifa", ct);
                data["tarifaContratada"] = Value(Read(tariff), "valor");
                await SetupChargingSessionAsync(data,ct);
                data["identificadorRecarga"] = editing ? Value(Read(row), "identificadorRecarga")
                    : Convert.ToHexString(RandomNumberGenerator.GetBytes(10));
                row.State = "Solicitada";
                break;
            case ("recarga", "conectores"):
                if (editing) await CheckConnectorEditAsync(row,data,ct);
                row.State = Value(data, "status", row.State);
                Need(row.State is "Disponível" or "Em manutenção" or "Indisponível", "Situação administrável do conector inválida.");
                if (row.State == "Disponível" && Value(data,"estadoOcpp") is "Faulted" or "Unavailable") row.State = "Indisponível";
                break;
            case ("recarga", "comunicados" or "versoes-rede" or "retornos-rede" or "parametros-rede" or "dicionarios-rede" or "menu-rede" or "meios-rede"):
                await SaveNetworkAsync(row,data,editing,ct);
                break;
            case ("recarga", _):
                await SaveChargingAsync(row,data,editing,ct);
                break;
            case ("videoconferencia", "reunioes"):
                PrepareMeeting(row, data, editing);
                break;
            case ("oticas", _):
                await SaveOpticalAsync(resource, row, data, editing, ct);
                break;
        }
    }

    public async Task ActAsync(ExpansionResource resource, ExpansionRecord row, string action,
        Dictionary<string, string> fields, CancellationToken ct, Dictionary<string, List<Dictionary<string, string>>>? grids)
    {
        var data = Read(row);
        switch (Slug, resource.Key, action)
        {
            case ("logistica", _, _) when ExpansionResource.FreightResource(resource.Key):
                await ActFreightDocumentAsync(row,data,action,fields,ct);
                break;
            case ("advocacia" or "contabilidade", OfficeInvoices.Notes, _):
                await ActOfficeNoteAsync(row,data,action,fields,ct);
                break;
            case ("logistica", "solicitacoes-portal", "aprovar-solicitacao" or "recusar-solicitacao"):
                await ReviewPortalOrderAsync(row,data,action,fields,ct);
                break;
            case ("logistica", DeliveryTracking.Driver or DeliveryTracking.Gps or DeliveryTracking.Settings or DeliveryTracking.Route, _):
                await ActDeliveryTrackingAsync(row,data,action,fields,ct);
                break;
            case ("logistica", "portal-depositante", "revogar-portal" or "renovar-portal"):
                if (action=="revogar-portal")
                {
                    row.State=data["status"]="Inativo";
                    data["motivo"]=fields["motivo"];
                    data.Remove("chavePortal");
                }
                else RenewDepositorLink(data);
                break;
            case ("logistica", BlindReceipt.Key, _):
                await ActBlindReceiptAsync(row, data, action, fields, grids?.GetValueOrDefault("contagens"), ct);
                break;
            case ("logistica", "transferencias-filiais", _):
            case ("oticas", "transferencias", _):
                await ActStockTransferAsync(row, data, action, fields, ct);
                break;
            case ("logistica", "estoque", "alocar"):
                await directory.BindPlaceAsync(fields,"local",ct);
                if (fields.TryGetValue("enderecoEstoque",out var address)) data["enderecoEstoque"]=address;
                data["local"] = Value(fields, "local");
                data.Remove("depois");
                row.State = "Alocado";
                break;
            case ("logistica", "ondas", _):
                await ActWaveAsync(row, data, action, fields, ct);
                break;
            case ("logistica", "pedidos", "conferir-onda"):
                await ConferWaveOrderAsync(row, data, fields, ct);
                break;
            case ("logistica", "pedidos", "enviar-conferencia" or "reenviar-conferencia"):
                SendToInspection(row, data, fields.GetValueOrDefault("motivo"));
                break;
            case ("logistica", Permission.DispatchCheck, "conferir-saida"):
                await InspectDispatchAsync(row, data, fields, ct);
                break;
            case ("logistica", "pedidos", "separar"):
                var lot = await RefAsync("lotes", data, "lote", ct);
                Need(lot.State == "Alocado", "Aloque o lote antes de separar.");
                await directory.CheckPickingDateAsync(Read(lot),Value(data,"data"),ct);
                await AdjustLogisticsAsync(lot, 0, Number(data, "quantidade"), "Reserva de pedido", row.Id);
                row.State = "Separado";
                if (Value(data, "conferenciaSaida") == "true") SendToInspection(row, data, null);
                break;
            case ("logistica", "pedidos", "romaneio"):
                await directory.CheckPickingDateAsync(Read(await RefAsync("lotes",data,"lote",ct)),Value(data,"data"),ct);
                var vehicle = await RefAsync("frota", fields, "veiculo", ct);
                Need(vehicle.State == "Disponível", "Selecione um veículo disponível.");
                await CheckVehicleDispatchAsync(vehicle,ct);
                await CheckDeliveryAsync(fields,ct);
                SetFleetState(vehicle, Read(vehicle), "Em rota", "Expedição de romaneio");
                var shipment=Add("entregas", "Romaneio · " + row.Name, "Em rota", new(fields)
                {
                    ["expedidoEm"] = Today(),
                    ["pedido"] = row.Id.ToString(), ["lote"] = data["lote"], ["quantidade"] = data["quantidade"]
                });
                await OpenRouteAsync(shipment,fields,ct);
                row.State = "Expedido";
                break;
            case ("logistica", "entregas", "entregar"):
                var ordered = await RefAsync("pedidos", data, "pedido", ct);
                var deliveryLot = await RefAsync("lotes", data, "lote", ct);
                var transport = await RefAsync("frota", data, "veiculo", ct);
                await CloseShipmentRouteAsync(row,data,transport,ct);
                await AdjustLogisticsAsync(deliveryLot, -Number(data, "quantidade"), -Number(data, "quantidade"), "Entrega confirmada", ordered.Id);
                ordered.State = "Entregue";
                directory.Write(ordered, Read(ordered), true);
                data["recebedor"] = Value(fields, "recebedor");
                data["entregueEm"] = Today();
                if(fields.TryGetValue("nota",out var score)) data["nota"]=score;
                row.State = "Entregue";
                break;
            case ("logistica", "inventarios", "fechar-inventario"):
                var counted = await RefAsync("lotes", data, "lote", ct);
                await AdjustLogisticsAsync(counted, Number(data, "quantidade") - Number(Read(counted), "fisico"), 0, "Ajuste de inventário", row.Id);
                row.State = "Concluído";
                break;
            case ("logistica", "devolucoes", "confirmar-devolucao"):
                var delivered = await RefAsync("entregas", data, "entrega", ct);
                var deliveredData = Read(delivered);
                var returned = Number(data,"quantidade");
                Need(delivered.State == "Entregue" && Value(data,"lote") == Value(deliveredData,"lote")
                    && returned + Number(deliveredData,"devolvido") <= Number(deliveredData,"quantidade"),
                    "Confira o lote e a quantidade já devolvida neste romaneio.");
                var returnedLot = await RefAsync("lotes", deliveredData, "lote", ct);
                await AdjustLogisticsAsync(returnedLot, returned, 0, "Retorno de cliente", row.Id);
                deliveredData["devolvido"] = Format(Number(deliveredData,"devolvido") + returned);
                directory.Write(delivered, deliveredData, true);
                data["motivo"] = Value(fields,"motivo");
                row.State = "Concluído";
                break;
            case ("logistica", "docas", "conferir-doca"):
            case ("advocacia", "tarefas", "concluir-tarefa"):
                row.State="Concluído";
                break;
            case ("contabilidade", AccountingInvitations.Key or AccountingInvitations.Inbox or AccountingInvitations.Import, _):
                await ActOfficeAsync(row,data,action,fields,ct);
                break;
            case ("contabilidade","catalogo-contabil",_):
                await UseCatalogItemAsync(row,data,action,fields,ct);
                break;
            case ("contabilidade","encontros",_):
                await SettleAsync(row,data,action,fields,ct);
                break;
            case ("contabilidade", "obrigacoes", "concluir-obrigacao"):
                row.State = "Concluído";
                break;
            case ("logistica","ordens-oficina" or "ordens-transporte",_):
                await ActOrderAsync(row,data,action,fields,ct);
                break;
            case ("logistica","modelos-rota",_):
                await ScheduleRouteAsync(row,data,fields,ct);
                break;
            case ("logistica","cotacoes" or "faturamento" or "faturas-transporte",_):
                await ActTransportAsync(row,data,action,fields,ct);
                break;
            case ("logistica", _, _):
                if(ExpansionResource.TeamResource(resource.Key)) await ActTeamAsync(row,data,action,fields,ct);
                else await ActFleetAsync(row,data,action,fields,ct);
                break;
            case ("advocacia", _, _):
                await ActLawAsync(resource.Key, row, data, action, fields, ct);
                break;
            case ("contabilidade", "financeiro" or "conciliacao" or "importacoes" or "provisoes" or "impostos", _):
                await ActAccountingAsync(row,data,action,fields,ct);
                break;
            case ("contabilidade", "lancamentos", "estornar"):
                Need(!data.ContainsKey("encontro"),"Estorne o encontro de contas para recompor os títulos e o lançamento.");
                await ReverseAccountingAsync(row,data,fields,ct);
                break;
            case ("contabilidade", "fechamentos", "fechar"):
                await RequireOpenPeriodAsync(Value(data,"empresa"), Value(data,"competencia"), ct);
                data["fechadoEm"] = Today();
                row.State = "Fechado";
                break;
            case ("contabilidade", "fechamentos", "reabrir"):
                data["motivoReabertura"] = Value(fields,"motivo");
                row.State = "Rascunho";
                break;
            case ("recarga", "conectores", "manutencao"):
                await CheckConnectorEditAsync(row,data,ct);
                data["status"] = Value(fields, "status");
                row.State = data["status"];
                if (row.State == "Disponível" && Value(data,"estadoOcpp") is "Faulted" or "Unavailable") row.State = "Indisponível";
                break;
            case ("recarga", "sessoes", "cancelar-solicitacao"):
                row.State = "Cancelada";
                break;
            case ("recarga", "comunicados" or "versoes-rede" or "retornos-rede", _):
                await ActNetworkAsync(row,data,action,fields,ct);
                break;
            case ("recarga", _, _):
                await ActChargingAsync(row,data,action,fields,ct);
                break;
            case ("videoconferencia", "reunioes", "abrir"):
                Need(row.AuthorId == directory.Access.User.Id || directory.Access.Unit.Administrator, "A administração da reunião pertence ao organizador.");
                row.State = "Aberta";
                break;
            case ("videoconferencia", "reunioes", "encerrar"):
                Need(row.AuthorId == directory.Access.User.Id || directory.Access.Unit.Administrator, "A administração da reunião pertence ao organizador.");
                row.State = "Encerrada";
                await ExpansionMeetings.CloseAllAsync(directory.Db,row,ct);
                break;
            case ("oticas","vendas","devolver" or "cancelar-venda"):
                await ReverseSaleAsync(row,data,action,fields,grids?.GetValueOrDefault("devolucoes"),ct);
                break;
            case ("oticas","vendas","duplicar-venda"):
                DuplicateOpticalSale(row,data);
                break;
            case ("oticas","trocas",_):
                await ActExchangeAsync(row,data,action,fields,ct);
                break;
            case ("oticas", _, _):
                await ActOpticalAsync(resource.Key, row, data, action, fields, ct);
                if(resource.Key=="ordens-servico") await SyncTrackingAsync(row,ct);
                break;
            default:
                throw new InvalidData("Transição indisponível.");
        }
        directory.Write(row, data);
    }

    private async Task SaveReceiptAsync(ExpansionRecord row, Dictionary<string, string> data, bool editing, CancellationToken ct)
    {
        var amount = Number(data, "quantidade");
        Need(amount > 0, "Informe uma quantidade positiva.");
        var previous = editing ? Read(row) : [];
        if (editing)
        {
            if (new[] { "depositante", "produto", "lote" }.Any(key => Value(data,key) != Value(previous,key)))
            {
                var lotId = row.Id.ToString();
                Need(!await directory.Scope("pedidos").AnyAsync(item => !item.Archived && item.Data.Contains(lotId), ct)
                    && !await directory.Scope(DepositorPortal.Requests).AnyAsync(item => !item.Archived && item.Data.Contains(lotId), ct),
                    "O lote está vinculado a pedidos ou solicitações. Mantenha o produto, o lote e o depositante.");
            }
            Need(!await directory.Scope("movimentacoes").AnyAsync(item => item.Data.Contains(row.Id.ToString())
                && item.State != "Recebimento" && item.State != "Correção de recebimento", ct), "Este lote já possui movimentações posteriores.");
            Need(Number(previous, "reservado") == 0 && Number(previous, "fisico") == Number(previous, "quantidade"),
                "O lote possui reservas ou saldo já utilizado.");
        }
        var deferred = Value(data, "depois") == "true";
        Need(deferred || Value(data, "local").Length > 0, "Informe a localização ou selecione Definir localização depois.");
        row.State = deferred ? "Aguardando alocação" : "Alocado";
        data["fisico"] = data["saldo"] = Format(amount);
        data["reservado"] = "0";
        var delta = amount - Number(previous, "quantidade");
        if (delta != 0) LogStock("movimentacoes", row, row.Id, delta, 0, editing ? "Correção de recebimento" : "Recebimento");
    }

    public void ArchiveReceipt(ExpansionRecord row)
    {
        var values = Read(row);
        Need(Number(values,"reservado") == 0 && Number(values,"fisico") == Number(values,"quantidade"),
            "O lote possui reservas ou saldo já utilizado.");
        LogStock("movimentacoes", row, row.Id, -Number(values,"fisico"), 0, "Estorno de recebimento");
        values["fisico"] = values["saldo"] = "0";
        directory.Write(row, values);
    }

    private Task AdjustLogisticsAsync(ExpansionRecord lot, decimal physical, decimal reserved, string reason, Guid origin)
    {
        var data = Read(lot);
        var balance = Number(data, "fisico") + physical;
        var reservation = Number(data, "reservado") + reserved;
        Need(balance >= reservation && reservation >= 0, "O lote não possui saldo livre para a operação.");
        data["fisico"] = Format(balance);
        data["reservado"] = Format(reservation);
        data["saldo"] = Format(balance - reservation);
        directory.Write(lot, data, true);
        LogStock("movimentacoes", lot, origin, physical, reserved, reason);
        return Task.CompletedTask;
    }

    private static void PrepareMeeting(ExpansionRecord row, Dictionary<string, string> data, bool editing)
    {
        var previous = editing ? Read(row) : [];
        if (Value(data, "protegida") == "true")
        {
            var secret = Value(data, "senha");
            Need(secret.Length >= 8 || secret.Length == 0 && previous.ContainsKey("senhaHash"),
                "Defina uma senha de reunião com pelo menos oito caracteres.");
            if (secret.Length > 0)
            {
                var salt = RandomNumberGenerator.GetBytes(16);
                var hash = Rfc2898DeriveBytes.Pbkdf2(secret, salt, 310_000, HashAlgorithmName.SHA256, 32);
                data["senhaHash"] = Convert.ToHexString(salt) + "." + Convert.ToHexString(hash);
            }
            else data["senhaHash"] = previous["senhaHash"];
        }
        data.Remove("senha");
        row.State = "Agendada";
    }

    private ExpansionRecord Add(string kind, string name, string state, Dictionary<string, string> fields)
    {
        var row = directory.NewRecord(kind, name.Length > 240 ? name[..240] : name, state);
        directory.Write(row, fields);
        return row;
    }

    private void LogStock(string kind, ExpansionRecord item, Guid origin, decimal physical, decimal reserved, string reason,
        string? date = null, Guid? product = null)
    {
        var movement = new Dictionary<string,string>
        {
            ["lote"] = item.Id.ToString(), ["origem"] = origin.ToString(), ["quantidade"] = Format(physical),
            ["reserva"] = Format(reserved), ["data"] = date ?? Today()
        };
        if (product is Guid productId) movement["produto"] = productId.ToString();
        Add(kind, reason + " · " + item.Name, reason, movement);
    }

    private Task<ExpansionRecord> RefAsync(string kind, Dictionary<string, string> values, string key, CancellationToken ct)
        => directory.GetAsync(kind, Key(values, key), ct);

    private async Task RequireOpenPeriodAsync(string company, string period, CancellationToken ct)
    {
        var closures = await directory.Scope("fechamentos").Where(row => row.State == "Fechado" && !row.Archived
            && row.Data.Contains(company) && row.Data.Contains(period)).ToListAsync(ct);
        Need(!closures.Select(Read).Any(row => Value(row,"empresa") == company && Value(row,"competencia") == period),
            "A competência está fechada para esta empresa cliente.");
    }

    private static ExpansionField Field(string key, string label, string type)
        => new(key, label, type, true, null, null, null, null, false, null, null, null, null, null);
    private static Dictionary<string, string> Read(ExpansionRecord row) => ExpansionDirectory.Read(row);
    private static Guid Key(Dictionary<string, string> values, string key)
        => Guid.TryParse(values.GetValueOrDefault(key), out var id) ? id : throw new InvalidData("Selecione o registro vinculado.");
    private static string Value(Dictionary<string, string> values, string key, string fallback = "")
        => values.GetValueOrDefault(key) ?? fallback;
    private static decimal Number(Dictionary<string, string> values, string key)
        => decimal.TryParse(Value(values, key), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : 0m;
    private static string Format(decimal number) => number.ToString(CultureInfo.InvariantCulture);
    private static string Today() => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static void Need(bool condition, string reason)
    {
        if (!condition) throw new InvalidData(reason);
    }
}
