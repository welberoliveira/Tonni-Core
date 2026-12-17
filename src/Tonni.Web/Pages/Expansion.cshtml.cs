using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel(IServiceProvider services) : PageModel
{
    public OpticalShare? TrackingShare { get; private set; }
    public string? TrackingTarget { get; private set; }
    public ExpansionResource? Resource { get; private set; }
    public ExpansionListing? Listing { get; private set; }
    public ExpansionDetail? Detail { get; private set; }
    public IReadOnlyList<NavigationGroup> Groups { get; private set; } = [];
    public IReadOnlyList<ExpansionAction> Actions { get; private set; } = [];
    public Dictionary<string, IReadOnlyList<ExpansionOption>> Options { get; } = [];
    public bool MayManage { get; private set; }
    public HashSet<Guid> Manageable { get; } = [];
    public Guid Company => services.GetRequiredService<Access>().CompanyId;
    public Guid Branch => services.GetRequiredService<Access>().BranchId;
    public string? Query { get; private set; }
    public int? ListPage { get; private set; }
    public string Store => services.GetRequiredService<Access>().Unit.Company + " · " + services.GetRequiredService<Access>().Unit.Branch;
    public QueryString ListQuery => PageQuery(ListPage);
    public OpticalExchangeFilter? ExchangeFilters { get; private set; }
    public QueryString PageQuery(int? page)
    {
        var query = ExpansionForms.ListQuery(Query,page);
        if (ExchangeFilters is { } filter)
        {
            if(!string.IsNullOrEmpty(filter.Status)) query=query.Add("situacao",filter.Status);
            if(!string.IsNullOrEmpty(filter.Period)) query=query.Add("tipoPeriodo",filter.Period);
            if(!string.IsNullOrEmpty(filter.Start)) query=query.Add("inicio",filter.Start);
            if(!string.IsNullOrEmpty(filter.End)) query=query.Add("fim",filter.End);
        }
        return ExpansionForms.KeepNetwork(query,Resource?.Key,Request);
    }
    public string? Notice { get; private set; }
    public IReadOnlyList<ExpansionReportRow>? Report { get; private set; }
    public WaveView? Wave { get; private set; }
    public OpticalSchedule? Schedule { get; private set; }
    public bool Counter { get; private set; }
    public OpticalView? Optical { get; private set; }
    public OpticalSaleSheet? OpticalSale { get; private set; }
    public bool OpticalExchange { get; private set; }
    public FleetView? Fleet { get; private set; }
    public LogisticsOrderBoard? Orders { get; private set; }
    public TransportReport? Transport { get; private set; }
    public TeamReport? Team { get; private set; }
    public ExpansionOption[] RouteTrips { get; private set; }=[];
    public bool CanBill => Logistics && services.GetRequiredService<Access>().Unit.Can(Permission.Finance)
        && services.GetRequiredService<Access>().Unit.Can(Permission.Clients);
    public bool Logistics { get; private set; }
    public string? DepositorTicket { get; private set; }
    public LogisticsOfficePage? WarehouseOffice { get; private set; }
    public bool CanOpenLogistics(string key)=>Logistics &&
        services.GetRequiredService<ExpansionDirectory>().Module.Resource(key) is { } item &&
        ExpansionDirectory.MayRead(item,"logistica",services.GetRequiredService<Access>().Unit);
    public bool LawOffice { get; private set; }
    public bool Charging { get; private set; }
    public bool Accounting { get; private set; }
    public AccountingView? Accounts { get; private set; }
    public ChargingView? ChargingData { get; private set; }
    public ChargingOfficeFilter? OfficeFilter { get; private set; }
    public ChargingConsole? Network { get; private set; }
    public List<ChargingLink> ChargingLinks { get; private set; } = [];
    public bool MaySeeWallet => Charging && services.GetRequiredService<Access>().Unit.Can(Permission.Finance);
    public bool Automation => LawOffice && LegalAutomation.Supports(Resource?.Key??"");
    public PracticeDesk? OfficeDesk {get;private set;}
    public LawMonth? Statement {get;private set;}
    public string? Unlocked {get;private set;}
    public Guid? UnlockedId {get;private set;}
    public bool CanUseOfficeData => services.GetRequiredService<Access>().Unit.Can(Permission.Clients) && ShowCalendar;
    public LawCalendarView? Calendar { get; private set; }
    public IReadOnlyList<LawRecordLink> LawLinks { get; private set; } = [];
    public IReadOnlyList<LawCashLine>? LawCash { get; private set; }
    public LawFinanceReport? LawFinance { get; private set; }
    public bool ShowCalendar => LawOffice && services.GetRequiredService<Access>().Unit.Can(Permission.Operations);

    public async Task<IActionResult> OnGetAsync(string? resource, Guid? id, string? q, int? p, CancellationToken ct)
    {
        if (services.GetService<ExpansionDirectory>() is not { } directory
            || services.GetService<Product>() is not { } product || services.GetService<Access>() is not { } access)
            return NotFound();
        if (access.Current is null) return LocalRedirect(Request.PathBase + "/contexto");
        if (product.Slug == "editais" && id is null && resource is "editais" or "atas" or "contratos")
            return LocalRedirect(Request.PathBase + "/consulta?tipo=" + resource);
        Notice = TempData["ExpansionNotice"] as string;
        if (resource is null)
        {
            Groups = Navigation.For(product, access.Unit, "", access.CanManageCompany, [], access);
            if(product.Slug=="advocacia")Groups=await Navigation.WithLawPreferencesAsync(Groups,directory,ct);
            if(product.Slug=="recarga")Groups=await Navigation.WithChargingMenuAsync(Groups,directory,ct);
            if(product.Slug=="oticas")Groups=await Navigation.WithOpticalPreferencesAsync(Groups,directory,ct);
            if(product.Slug=="oticas" && access.Unit.Can(Permission.Operations))
                Optical=await ExpansionOpticalViews.ReadAsync(directory,"painel-loja",OpticalCsv.Filters(Request.Query),ct);
            return Page();
        }
        Resource = directory.Resolve(resource);
        if(product.Slug=="oticas" && resource=="trocas") ExchangeFilters=ExpansionForms.ExchangeFilters(Request.Query);
        Counter = product.Slug=="oticas" && resource is "agenda" or "fila-balcao";
        Logistics = product.Slug == "logistica";
        LawOffice = product.Slug == "advocacia";
        Charging = product.Slug == "recarga";
        Accounting = product.Slug == "contabilidade";
        if (product.Slug == "oticas" && resource is StoreMenu.Key or StoreBilling.Key && id == null)
            return await LoadStoreOfficeAsync(resource, Request.Query["alvo"], Guid.TryParse(Request.Query["aviso"], out var alertId) ? alertId : null, ct);
        if (resource == SenderDomain.Key && id == null)
            return await LoadSenderAsync(directory, Guid.TryParse(Request.Query["proposta"], out var proposal) ? proposal : null, ct);
        if(Logistics && ExpansionResource.FreightResource(resource))
        {
            Response.Headers.CacheControl="private, no-store";
            if(resource is FreightDocuments.CteBoard or FreightDocuments.ManifestBoard)
                return id==null?await LoadFreightBoardAsync(directory,resource,ct):NotFound();
        }
        if(OfficeInvoices.Supports(resource))Response.Headers.CacheControl="private, no-store";
        if(resource==OfficeInvoices.Board)return id==null?await LoadInvoiceBoardAsync(directory,ct):NotFound();
        if(Accounting && FiscalBooks.Supports(resource))return id==null?await LoadFiscalAsync(directory,resource,ct):NotFound();
        if(Accounting)await ConfigureOfficeAsync(directory,resource,id,ct);
        if(Logistics && resource==DeliveryTracking.Map)
        {
            if(id!=null)return NotFound();
            Response.Headers.CacheControl="private, no-store";
            DeliveryBoard=await DeliveryTracking.LiveAsync(directory,ct);
            return Page();
        }
        if(Logistics && resource==WarehouseInvoice.Key)return await LoadInvoicesAsync(directory,id,ct);
        if(Logistics && resource is WarehouseTrace.Documents or WarehouseTrace.Labels && id is null)
        {
            var args=Request.Query;
            Trace=await directory.TraceAsync(resource,q,args["tipo"],args["situacao"],args["exibir"],args["pausa"]=="1",ct);
            if(args["csv"]=="1" && Trace.Warning==null)
                return File(TableCsv.Export(Trace.Headers,Trace.Export()),"text/csv; charset=utf-8",resource+".csv");
            return Page();
        }
        Query = q;
        ListPage = p;
        if (id is null)
        {
            if(LawOffice && resource is LegalRoutes.Map or LegalRoutes.Plan)
                return await ShowItineraryAsync(directory,resource,q,false,ct);
            if(product.Slug=="oticas" && resource=="atendimento-dia")
            {
                Schedule=await OpticalSchedule.ReadAsync(directory,Request.Query["dia"],Request.Query["pessoa"],
                    Request.Query["de"],Request.Query["ate"],Request.Query["minutos"],ct);
                return Page();
            }
            if(Logistics && resource=="guia-armazem")return Page();
            if(Logistics && resource is "auditoria-logistica" or "arquivos-logistica")
            {
                var export=Request.Query["csv"]=="1";
                WarehouseOffice=await directory.OfficeLogisticsAsync(resource,q,Request.Query["tipo"],Request.Query["de"],
                    Request.Query["ate"],p,export,ct);
                if(export)return File(TableCsv.Export(WarehouseOffice.Columns,WarehouseOffice.Export(Store)),
                    "text/csv; charset=utf-8",resource+".csv");
                return Page();
            }
            if (Logistics && resource=="importar-planilha")
            {
                var target=Request.Query["tipo"].ToString();
                await LoadWarehouseImportAsync(directory,target==""?"produtos":target,ct);
                if (Request.Query["modelo"].ToString() is "csv" or "xlsx")
                {
                    var excel=Request.Query["modelo"]=="xlsx";
                    return File(directory.WarehouseTemplate(ImportKind,excel),excel?Tonni.Infrastructure.SpreadsheetExport.ContentType:
                        "text/csv; charset=utf-8",ImportKind+(excel?".xlsx":".csv"));
                }
                return Page();
            }
            if (Logistics && resource=="mapa-armazem")
            {
                var value=Request.Query["armazem"].ToString();
                if(value.Length>0 && !Guid.TryParse(value,out _)) return BadRequest();
                StockMap=await directory.WarehouseMapAsync(value.Length==0?null:Guid.Parse(value),Request.Query["situacao"],q,ct);
                if (Request.Query["csv"]=="1") return File(WarehouseCsv(StockMap),"text/csv; charset=utf-8","ocupacao.csv");
                return Page();
            }
            if (product.Slug=="oticas" && ExpansionOpticalViews.Supported(resource))
            {
                Optical=await ExpansionOpticalViews.ReadAsync(directory,resource,OpticalCsv.Filters(Request.Query),ct);
                if (Optical.Columns.Length>0 && Request.Query["csv"]=="1")
                    return File(OpticalCsv.Export(Optical),"text/csv; charset=utf-8",resource+".csv");
                return Page();
            }
            if(Logistics && resource=="painel-ordens")
            {
                var args=Request.Query;
                Orders=await LogisticsOrderBoard.ReadAsync(directory,new(q,args["inicio"],args["fim"],args["area"],
                    args["situacao"],args["tipo"],args["modo"]),ct);
                if(args["csv"]=="1")
                    return File(TableCsv.Export(Orders.Titles,Orders.Rows.Select(r=>r.Cells)),"text/csv; charset=utf-8","ordens.csv");
                return Page();
            }
            if(Logistics && ExpansionTeamReports.Supports(resource))
            {
                Team=await ExpansionTeamReports.ReadAsync(directory,resource,TeamExport.Filters(Request.Query),ct);
                if(Request.Query["xlsx"]=="1")
                    return File(TeamExport.Excel(Team),Tonni.Infrastructure.SpreadsheetExport.ContentType,resource+".xlsx");
                if(Request.Query["csv"]=="1")
                {
                    if(!int.TryParse(Request.Query["secao"],out var section) || section<0 || section>=Team.Sections.Count)
                        throw new InvalidData("Escolha uma seção do relatório.");
                    var table=Team.Sections[section];
                    return File(TableCsv.Export(table.Columns,table.Rows.Select(r=>r.Cells)),"text/csv; charset=utf-8",resource+"-"+section+".csv");
                }
                return Page();
            }
            if(Logistics && resource is "painel-transporte" or "conciliacao-armazenagem")
            {
                Transport=await ExpansionTransportReports.ReadAsync(directory,resource,Request.Query["mes"],q,Request.Query["situacao"],ct);
                if(Request.Query["csv"]=="1")
                {
                    if(!int.TryParse(Request.Query["secao"],out var section) || section<0 || section>=Transport.Sections.Count)
                        throw new InvalidData("Escolha uma seção do relatório.");
                    var table=Transport.Sections[section];
                    return File(TableCsv.Export(table.Columns,table.Rows.Select(r=>r.Cells)),"text/csv; charset=utf-8",resource+"-"+section+".csv");
                }
                return Page();
            }
            if (Logistics && ExpansionFleetViews.Supports(resource))
            {
                var f=Request.Query;
                Fleet=await ExpansionFleetViews.ReadAsync(directory,resource,
                    new(f["veiculo"],f["inicio"],f["fim"],f["tipo"],q,f["alertas"]=="1"),ct);
                if (f["csv"]=="1") return File(FleetCsv.Export(Fleet),"text/csv; charset=utf-8",resource+".csv");
                return Page();
            }
            if(Accounting && resource is "central-escritorio" or "guia-contabil" or "copias-contabeis")return Page();
            if (Accounting && ExpansionAccountingViews.Supported(resource))
            {
                var f = Request.Query;
                Accounts = await ExpansionAccountingViews.ReadAsync(directory,resource,
                    new(f["empresa"],f["inicio"],f["fim"],f["banco"],f["conta"],f["tipo"],f["situacao"],q,f["ano"],f["mes"],f["meses"]),ct);
                if (Accounts.Columns.Length > 0 && f["exportar"] == "csv")
                    return File(AccountingExport.Csv(Accounts),"text/csv; charset=utf-8",resource+".csv");
                if (Accounts.Columns.Length > 0 && f["exportar"] == "xlsx")
                    return File(AccountingExport.Excel(Accounts),SpreadsheetExport.ContentType,resource+".xlsx");
                return Page();
            }
            if(Charging && resource is "configuracoes-rede" or "guia-rede" or "guia-ocpp")
            {
                Network=await ChargingOffice.ConsoleAsync(directory,ct);
                return Page();
            }
            if(Charging && resource is "estacoes" or "conectores" && Request.Query["csv"]=="1")
            {
                var equipment=await ChargingOffice.EquipmentAsync(directory,resource,q,ct);
                return File(TableCsv.Export(equipment.Columns,equipment.Rows),"text/csv; charset=utf-8",resource+".csv");
            }
            if(Charging && ChargingOffice.Filtered(resource))
            {
                OfficeFilter=ExpansionForms.NetworkFilters(Request.Query);
                if(resource=="dicionarios-rede" && Request.Query["csv"]=="1")
                    return File(TableCsv.Export(["ID","Dicionário","Tipo","Estado","Cadastro","Código","Descrição","Ordem","Situação do item"],
                        await ChargingOffice.DictionaryAsync(directory,q,OfficeFilter,ct)),"text/csv; charset=utf-8","dicionarios-rede.csv");
            }
            if (Charging && resource is "relatorio" or "operacao" or "mapa-rede" or "movimentos-carteira" or "baixas-recarga" or "sessoes" or "transacoes")
            {
                var filters = Request.Query;
                ChargingData = await ExpansionChargingViews.ReadAsync(directory, resource, new(q,filters["estacao"],filters["conector"],
                    filters["motorista"],filters["situacao"],filters["tipo"],filters["inicio"],filters["fim"],filters["periodo"]),ct);
                if (filters["csv"] == "1" && resource is not ("mapa-rede" or "operacao"))
                    return File(ChargingCsv.Export(ChargingData),"text/csv; charset=utf-8",resource + ".csv");
                return Page();
            }
            if(LawOffice && PracticeDesk.Supports(resource))
            {
                OfficeDesk=await PracticeDesk.ReadAsync(directory,resource,LawSheet.Filters(Request.Query),ct);
                if(Request.Query["csv"]=="1" && resource!="dados-sensiveis")
                    return File(TableCsv.Export(PracticeDesk.Columns,OfficeDesk.Items.Select(x=>x.Cells)),"text/csv; charset=utf-8",resource+".csv");
                return Page();
            }
            if (LawOffice && resource == "painel-prazos")
            {
                var filters = Request.Query;
                Calendar = await ExpansionLawCalendar.ReadAsync(directory, new(filters["categoria"],filters["responsavel"],
                    filters["processo"],filters["tipo"],filters["cliente"],q,filters["periodo"],filters["mes"],filters["dia"]),ct);
                return Page();
            }
            if (LawOffice && resource == "extrato-financeiro")
            {
                LawCash = await ExpansionLawCalendar.CashAsync(directory, ct);
                return Page();
            }
            if (LawOffice && resource == "financeiro")
            {
                LawFinance = await ExpansionLawCalendar.FinanceAsync(directory, Request.Query["mes"], ct);
                return Page();
            }
            if(product.Slug=="videoconferencia" && resource is "preferencias" or "participar") return Page();
            Report = await ExpansionReports.ReadAsync(directory, Resource, ct);
            if (Report is null)
            {
                Listing = await directory.ListAsync(resource, q, p ?? 1, ct, ExchangeFilters,OfficeFilter,BooksFilter,Request.Query["situacao"]);
                Manageable.UnionWith(Listing.Items.Where(row => directory.MayManage(Resource, row)).Select(row => row.Id));
            }
        }
        else
        {
            Detail = await directory.ReadAsync(resource, id.Value, ct);
            if(resource==OfficeInvoices.Notes)PrepareOfficeInvoice(Detail);
            if (Automation)
            {
                Response.Headers.CacheControl="private, no-store";
                if(Request.Query["minuta"]=="1")
                {
                    if(Resource.Kind!=LegalAutomation.Runs || Detail.Record.State!="Aprovada" ||
                        Detail.Fields.GetValueOrDefault("tipo")!="Minuta")return NotFound();
                    return File(System.Text.Encoding.UTF8.GetBytes(Detail.Fields["proposta"]),"text/plain; charset=utf-8",
                        "minuta-"+id.Value.ToString("N")+".txt");
                }
            }
            if(Logistics && DeliveryTracking.Restricted(resource))await ConfigureDeliveryAsync(directory,resource,id.Value,ct);
            if(Logistics && resource==DepositorPortal.Key)
                DepositorTicket=await DepositorPortal.TicketAsync(directory,id.Value,ct);
            if(product.Slug=="oticas" && !Detail.Record.Archived)
            {
                if(resource==OpticalTracking.Key) TrackingShare=await OpticalTracking.ShareAsync(directory,id.Value,ct);
                if(resource=="ordens-servico" && directory.Module.Resource(OpticalTracking.Key) is { } tracking
                    && ExpansionDirectory.MayRead(tracking,product.Slug,access.Unit))
                {
                    var linked=await OpticalTracking.FindAsync(directory,id.Value,ct);
                    if(linked!=null || Detail.Record.State!="Cancelada")
                        TrackingTarget=Request.PathBase+"/gestao/acompanhamento/"+(linked?.ToString()??"novo?os="+id);
                }
            }
            if(Logistics && resource=="modelos-rota") RouteTrips=await directory.TripsFromRouteAsync(id.Value,ct);
            if (Charging) ChargingLinks = await ExpansionChargingViews.LinksAsync(directory,resource,Detail,ct);
            if(LawOffice && resource=="fechamento-escritorio")
            {
                Statement=LawMonth.From(Detail.Fields);
                if(Request.Query["xlsx"]=="1")return File(LawSheet.Export(Statement,Detail),SpreadsheetExport.ContentType,
                    "fechamento-"+Detail.Fields["competencia"]+".xlsx");
            }
            if (LawOffice) LawLinks = await ExpansionLawCalendar.LinksAsync(directory, resource, Detail, ct);
            if (Resource.Key == "ondas") Wave = await ExpansionPickingWaves.ReadAsync(directory, id.Value, ct);
            Actions = directory.Actions(Resource, Detail.Record);
            if(product.Slug=="oticas" && resource=="vendas")
            {
                OpticalSale=OpticalSaleSheet.Read(Detail.Fields);
                if(OpticalSale==null) Actions=Actions.Where(a=>a.Key=="confirmar-venda").ToArray();
            }
            OpticalExchange=product.Slug=="oticas" && resource=="trocas";
            MayManage = directory.MayManage(Resource, Detail.Record);
            foreach (var field in Resource.Fields.Concat(Actions.SelectMany(action => action.Fields)).Where(field => field.Kind is "reference" or "cash-destination"))
                Options[field.Key] = await directory.OptionsAsync(field, ct);
            if (Accounting && resource == "conciliacao" && Actions.Any(a => a.Key == "conciliar-titulo"))
                Options["titulo"] = await ExpansionAccountingViews.MatchesAsync(directory,Detail,ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostLiberarAsync(string resource,string origem,Guid ficha,string? q,CancellationToken ct)
    {
        if(resource!="dados-sensiveis" || origem is not ("clientes" or "processos") ||
            services.GetService<Product>()?.Slug!="advocacia")return NotFound();
        var directory=services.GetRequiredService<ExpansionDirectory>();
        Resource=directory.Resolve(resource);
        LawOffice=true;
        Query=q;
        OfficeDesk=await PracticeDesk.ReadAsync(directory,resource,new(q),ct);
        if(!OfficeDesk.Items.Any(x=>x.Kind==origem && x.Id==ficha))return NotFound();
        var item=await directory.ReadAsync(origem,ficha,ct);
        if(item.Record.Archived || !item.Fields.TryGetValue("relato",out var narrative))return NotFound();
        Response.Headers.CacheControl="no-store";
        Unlocked=narrative;
        UnlockedId=ficha;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string resource, Guid id, string action, string? q, int? p, CancellationToken ct)
    {
        if (services.GetService<ExpansionDirectory>() is not { } directory) return NotFound();
        var (input, uploads) = await ExpansionForms.ReadAsync(Request, services.GetRequiredService<Access>(), ct);
        await directory.ActAsync(resource, id, action, input, uploads, ct);
        TempData["ExpansionNotice"] = action switch
        {
            "arquivar" => "Registro excluído da lista ativa.",
            "programar-rota" => "Viagem programada. Consulte as viagens deste modelo.",
            "emitir-fatura" => "Fatura confirmada. Os serviços estão vinculados à cobrança.",
            "cancelar-fatura" => "Fatura cancelada e itens liberados para nova cobrança.",
            "devolver" when resource=="vendas" => "Itens devolvidos. Confira a restituição no histórico da venda.",
            "cancelar-venda" => "Venda cancelada. Confira o estoque e as contrapartidas.",
            "duplicar-venda" => "Cópia criada em rascunho. Confira os itens antes de confirmar.",
            "confirmar-troca" => "Troca concluída. Crédito disponível para o cliente.",
            "conferir-saida" => "Conferência enviada. A separação foi atualizada.",
            _ => "Operação registrada."
        };
        if (LegalAutomation.Supports(resource) && action is "preparar-revisao" or "executar-rotina")
        {
            var saved=await directory.ReadAsync(resource,id,ct);
            var latest=saved.Fields.GetValueOrDefault("ultimaExecucao","");
            return LocalRedirect(Request.PathBase+"/gestao/"+LegalAutomation.Runs+
                (Guid.TryParse(latest,out var next)?"/"+next:""));
        }
        if (resource==LegalAutomation.Queue && action is "aprovar-execucao" or "recusar-execucao")
            return LocalRedirect(Request.PathBase+"/gestao/"+LegalAutomation.Runs+"/"+id);
        return LocalRedirect(Request.PathBase + "/gestao/" + resource + (action is "arquivar" or "conferir-saida" ? "" : "/" + id)
            + ExpansionForms.KeepNetwork(ExpansionForms.ListQuery(q,p),resource,Request));
    }

    public string Value(ExpansionField field)
    {
        if (Detail is { } detail && ExpansionDirectory.StockTransferLabel(field.Key, detail.Fields) is { } label) return label;
        var value = Detail?.Fields.GetValueOrDefault(field.Key);
        if (field.Key == "confirmadoOnda" && Resource?.Key == "pedidos" &&
            Detail is { Record.BlindDispatch: true } order && !order.Fields.ContainsKey("onda") &&
            order.Record.State is "Separado" or "Expedido" or "Entregue" or "Revisar separação")
            value = DispatchInspection.History(order.Fields).LastOrDefault()?.Counted;
        if(Resource?.Key==OpticalTracking.Key)
        {
            if(field.Kind=="checkbox") return value=="true"?"Sim":"Não";
            if(field.Key=="saldo") return ExchangeValue("saldo",value);
        }
        if(Logistics && field.Kind=="datetime-local") return LogisticsOrders.Stamp(value);
        if (value is null) return "—";
        if (Counter && field.Key is "inicio" or "chegada" or "chamada" or "encerrado" &&
            DateTime.TryParse(value,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var time))
            return time.ToString("dd/MM/yyyy HH:mm");
        if ((Logistics || OpticalSale!=null || OpticalExchange || Resource?.Key==OpticalTracking.Key) && field.Kind=="date" && DateOnly.TryParseExact(value,"yyyy-MM-dd",out var fleetDate))
            return fleetDate.ToString("dd/MM/yyyy");
        if (Logistics && field.Kind=="number" && field.Label.Contains("(R$)") &&
            decimal.TryParse(value,System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out var fleetValue))
            return fleetValue.ToString(field.Key=="preco"?"C3":"C2",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        if(Charging && field.Kind=="checkbox")return value=="true"?"Sim":"Não";
        if(Charging && field.Key=="destino")return field.Options?.FirstOrDefault(o=>o.Value==value)?.Label??value;
        if (Charging && field.Kind != "reference") return ChargingValue(field.Key,value);
        if (Accounting && field.Kind == "date" && DateOnly.TryParseExact(value,"yyyy-MM-dd",out var accountingDate))
            return BookPreferences.Date(accountingDate);
        if(Accounting && field.Kind=="checkbox")return value=="true"?"Sim":"Não";
        if (Accounting && field.Kind == "number" && field.Key is "inicial" or "valor" or "entradas" or "saidas"
            or "base" or "deducao" or "valorDebito" or "valorCredito" or "preco" or "total" or "saldo" or "compensado" or "valorLiquidado" &&
            decimal.TryParse(value,System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out var number))
            return BookPreferences.Currency(number);
        if (LawOffice) return LawValue(field.Key, field.Kind == "reference" ?
            Options.GetValueOrDefault(field.Key)?.FirstOrDefault(option => option.Value == value)?.Label ?? "Registro vinculado" : value);
        if (Resource?.Key is "pedidos" or "ondas" or "conferencia-cega" or "conferencia-saida" && field.Kind == "date" && DateOnly.TryParseExact(value, "yyyy-MM-dd", out var date))
            return date.ToString("dd/MM/yyyy");
        if (field.Kind == "reference") return Options.GetValueOrDefault(field.Key)?.FirstOrDefault(option => option.Value == value)?.Label ?? "Registro vinculado";
        if (field.Kind == "checkbox") return value == "true" ? "Sim" : "Não";
        return value;
    }

    public static string ChargingValue(string key, string? value)
    {
        if (string.IsNullOrEmpty(value)) return "—";
        if (key is "inicio" or "fim" or "criadoEm" or "publicadoEm" or "respondidoEm" or "horarioEstadoOcpp" && DateTimeOffset.TryParse(value,out var when))
            return when.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        if (key is "data" or "liquidacao" or "decisao" or "validade" or "estornadoEm" && DateOnly.TryParseExact(value,"yyyy-MM-dd",out var day))
            return day.ToString("dd/MM/yyyy");
        if(key is "tarifaContratada" or "taxaRede" or "precoBase" &&
            decimal.TryParse(value,System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out var tariff))
            return tariff.ToString(tariff==decimal.Round(tariff,2)?"C2":"C4",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        if (key is "valor" or "adicional" or "liquido" or "desconto" or "saldo" &&
            decimal.TryParse(value,System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out var money))
            return money.ToString("C2",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        return value;
    }

    public static string LawValue(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "—";
        if(key is "urgente" or "regua" || key.StartsWith("ocultar",StringComparison.Ordinal))return value=="true"?"Sim":"Não";
        if(key=="funcao" && value=="Outra")return "Outra função";
        if (key is "data" or "publicado" or "disponibilizacao" or "lembrete" or "retorno" or "inicio" or "validade" or "decisao" && DateOnly.TryParseExact(value, "yyyy-MM-dd", out var date))
            return date.ToString("dd/MM/yyyy");
        if (key is "valor" or "saldo" or "liquidado" or "repasses" or "custoHora" or "horaAlvo" or "custoMes"
            or "inicial" or "entradas" or "saidas" or "diferenca" or "extrato"
            or "totalCaso" or "totalTabela" or "equipe" or "retirada" or "sistemas" or "aluguel" or "tabela" &&
            decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount))
            return amount.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        return value;
    }

    public static string ExchangeValue(string key,string? value)
    {
        if (key is "data" or "prazo" or "validade" or "previsao" && DateOnly.TryParseExact(value,"yyyy-MM-dd",out var date))
            return date.ToString("dd/MM/yyyy");
        if (key is "saldo" or "valor" && decimal.TryParse(value,System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,out var amount))
            return amount.ToString("C2",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        return value ?? "—";
    }

    public static string ColumnLabel(ExpansionResource resource, string key) =>
        resource.Fields.FirstOrDefault(field => field.Key == key)?.Label ?? (key switch
        {
            "fisico" => "Físico", "reservado" => "Reservado", "disponivel" => "Disponível",
            "saldo" => "Saldo", "consumo" => "Consumo", "energia" => "Energia", "duracao" => "Duração",
            "valor" => "Valor", "data" => "Data", "destino" => "Destino", "quantidade" => "Quantidade",
            "local" => "Localização", "veiculo" => "Veículo", _ => key
        });
}
