using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExpansionInput(Guid Operation, int Version, Dictionary<string, string>? Fields,
    Dictionary<string, List<Dictionary<string, string>>>? Grids = null);
public sealed record ExpansionUpload(string Field, string Name, byte[] Content);
public sealed record ExpansionSummary(Guid Id, string Name, string State, int Version, DateTimeOffset Changed, bool Archived,
    IReadOnlyDictionary<string,string>? Columns = null, bool VerifiedReceipt = false, bool BlindDispatch = false,
    bool ContractTitle = false, bool HasSettlement = false, bool GeneratedEntry = false, bool LinkedCredit = false, bool DeliveryAccess = false);
public sealed record ExpansionFileInfo(Guid Id, string Name, string Field);
public sealed record ExpansionHistory(string Action, string State, DateTimeOffset Created);
public sealed record ExpansionDetail(ExpansionSummary Record, Dictionary<string, string> Fields,
    IReadOnlyList<ExpansionFileInfo> Attachments, IReadOnlyList<ExpansionHistory> History);
public sealed record ExpansionListing(IReadOnlyList<ExpansionSummary> Items, int Total, int Page, int PageSize);

public sealed partial class ExpansionDirectory(TonniDb db, Access access, Product product, FileVerification files)
{
    public const int UploadLimit = 3 * 1024 * 1024;
    public ExpansionModule Module => ExpansionCatalog.For(product.Slug) ?? throw new MissingRecord();

    public static bool MayRead(ExpansionResource resource, string slug, AllowedUnit unit)
    {
        if (OfficeInvoices.Supports(resource.Key) && (!unit.Can(Permission.Clients) || !unit.Can(Permission.Operations)))return false;
        if (slug=="logistica" && ExpansionResource.FreightResource(resource.Key)
            && (!unit.Can(Permission.Clients) || !unit.Can(Permission.Operations)))return false;
        if (slug=="advocacia" && (LegalAutomation.Supports(resource.Key) || LegalRoutes.Supports(resource.Key)) && !unit.Can(Permission.Clients)) return false;
        if (slug=="advocacia" && resource.Key is "monitoramentos" or "acompanhamento-processos" or "dados-sensiveis" or "aprovacoes"
            && !unit.Can(Permission.Clients)) return false;
        if (slug=="oticas" && resource.Key==StoreBilling.Key && !unit.Can(Permission.Clients)) return false;
        if (slug=="oticas" && resource.Key==OpticalTracking.Key &&
            (!unit.Can(Permission.Clients) || !unit.Can(Permission.Finance))) return false;
        if (slug == "oticas" && resource.Key is "relatorio-vendas" or "relatorio-estoque" or "livro-receitas" or "relatorio-comissoes" && !unit.Can(Permission.Operations))
            return false;
        if (slug=="contabilidade" && FiscalBooks.Supports(resource.Key) && !unit.Can(Permission.Operations)) return false;
        if (slug=="contabilidade" && resource.Key is AccountingInvitations.Key or AccountingInvitations.Import or AccountingInvitations.Inbox
            && (!unit.Can(Permission.Clients) || !unit.Can(Permission.Operations)))return false;
        if (slug=="logistica" && resource.Key==WarehouseInvoice.Key && !unit.Can(Permission.Clients))return false;
        if (slug=="logistica" && DeliveryTracking.Restricted(resource.Key) && !unit.Can(Permission.Clients))return false;
        if (slug=="logistica" && resource.Key==DepositorPortal.Requests && !unit.Can(Permission.Clients))return false;
        if (slug=="logistica" && resource.Key is "portal-depositante" or "cadastro-fiscal" or "auditoria-logistica" or "arquivos-logistica"
            && (!unit.Can(Permission.Clients) || !unit.Can(Permission.Finance))) return false;
        if (slug=="logistica" && LogisticsOrders.Restricted(resource.Key) &&
            (!unit.Can(Permission.Clients) || !unit.Can(Permission.Finance))) return false;
        if (slug=="logistica" && ExpansionResource.TeamResource(resource.Key)
            && (!unit.Can(Permission.Operations) || !unit.Can(Permission.Clients))) return false;
        if (slug == "logistica" && resource.Key is "caixa-frota" or "resultado-frota" or "metas-frota" or "faturas-transporte"
            or "regras-armazenagem" or "conciliacao-armazenagem" && !unit.Can(Permission.Operations))
            return false;
        if (slug=="logistica" && resource.Key is "faturas-transporte" or "regras-armazenagem" or "conciliacao-armazenagem"
            && !unit.Can(Permission.Clients))
            return false;
        if (slug == "logistica" && resource.Key == Permission.DispatchCheck)
            return DispatchInspection.CanCheck(unit) || unit.Administrator && unit.Can(Permission.Operations);
        return unit.Can(resource.RequiredPermission(slug)) && (!resource.AdministrationOnly || unit.Administrator);
    }

    public ExpansionResource Resolve(string key)
    {
        var resource = Module.Resource(key) ?? throw new MissingRecord();
        if (!MayRead(resource, product.Slug, access.Unit) || key == SenderDomain.Key && !access.CanManageCompany)
            throw new AccessDenied();
        if(product.Slug=="recarga")
        {
            if(key is "comunicados" or "versoes-rede" or "meios-rede" && !access.Unit.Administrator)
                return resource with {Create=false};
            if(key=="sessoes" && (!access.Unit.Administrator || !access.Unit.Can(Permission.Finance)))
                return resource with {Fields=resource.Fields.Where(f=>f.Key!="emailCarga").Select(f=>f.Key=="pagamento"?
                    f with {Options=f.Options?.Where(o=>!o.Value.StartsWith("Manual ",StringComparison.Ordinal)).ToArray()}:f).ToArray()};
        }
        if(product.Slug=="advocacia" && (LegalAutomation.Supports(key) || key==LegalRoutes.Bases) && !access.Unit.Administrator)
            return resource with {Create=false};
        if (product.Slug=="advocacia" && key=="advogados" && !access.Unit.Administrator) return resource with {Create=false};
        if (product.Slug=="oticas" && key=="trocas")
            return resource with { Columns=["nome","data","valor","saldo","prazo","status"] };
        if (RestrictedDriver(key))
            return resource with { Create=false, Columns=["nome","status"], Fields=resource.Fields.Where(f=>f.Key is "nome" or "status").ToArray() };
        if (resource.Key == BlindReceipt.Key)
            return BlindReceipt.ForRole(resource, access.Unit.Administrator);
        if (resource.Key == Permission.DispatchCheck && !DispatchInspection.CanCheck(access.Unit))
            return resource with { Actions = [] };
        return resource;
    }

    private bool RestrictedDriver(string key) => product.Slug == "logistica" && key == "motoristas" && !access.Unit.Administrator;

    public async Task<ExpansionListing> ListAsync(string key, string? search, int page, CancellationToken ct,
        OpticalExchangeFilter? exchange = null, ChargingOfficeFilter? network = null, OfficeSearch? office = null, string? automationStatus = null)
    {
        var resource = Resolve(key);
        var pageSize = product.Slug=="contabilidade" ? (await OfficePreferences.LoadAsync(this,ct)).PageSize : 30;
        page = Math.Clamp(page, 1, 10000);
        var trades = product.Slug=="oticas" && key=="trocas";
        var archived = trades && exchange?.Status=="apagado";
        var query = Scope(resource.Kind).AsNoTracking().Where(row => row.Archived==archived);
        if (resource.Key == Permission.DispatchCheck)
            query = query.Where(row => row.State == DispatchInspection.Pending);
        if (product.Slug=="advocacia" && LegalAutomation.Supports(key))
        {
            if (key==LegalAutomation.Queue) query=query.Where(row=>row.State==LegalAutomation.Pending);
            if (!string.IsNullOrWhiteSpace(automationStatus))
            {
                if (!LegalAutomation.States(key).Contains(automationStatus)) throw new InvalidData("Situação inválida para esta lista.");
                query=query.Where(row=>row.State==automationStatus);
            }
        }
        var term = search?.Trim();
        if (term?.Length > 120) throw new InvalidData("A busca aceita até 120 caracteres.");
        if(product.Slug=="contabilidade" && OfficeSearch.Supported(key))
            query=await (office??new()).ApplyAsync(query,term,ct);
        else if (product.Slug=="recarga" && ChargingOffice.Filtered(key))
            query=await ChargingOffice.ApplyAsync(query,term,network??new(),ct);
        else if (!string.IsNullOrEmpty(term))
        {
            if (product.Slug=="logistica" && (WarehouseMaster(key) || key is "estoque" or "recebimento"))
            {
                var matches=await WarehouseMatchesAsync(query,term,ct);
                query=query.Where(row=>matches.Contains(row.Id));
            }
            else if(product.Slug=="advocacia" && key is "advogados" or "equipe" or "conversas" or "clientes")
            {
                var candidates=await query.ToListAsync(ct);
                var ids=candidates.Where(x=>PracticeDesk.Matches(key,x,term)).Select(x=>x.Id).ToArray();
                query=query.Where(row=>ids.Contains(row.Id));
            }
            else if(product.Slug=="logistica" && LogisticsOrders.Restricted(key))
            {
                var matches=await LogisticsOrderBoard.MatchingAsync(this,query,term,ct);
                query=query.Where(row=>matches.Contains(row.Id));
            }
            else if(product.Slug=="oticas" && key==OpticalTracking.Key)
            {
                var names=await Scope("clientes").Where(r=>!r.Archived && r.Name.Contains(term)).Select(r=>r.Id).ToListAsync(ct);
                var people=names.Select(id=>id.ToString()).ToHashSet();
                var candidates=await query.AsNoTracking().ToListAsync(ct);
                var matches=candidates.Where(r=>r.Name.Contains(term,StringComparison.OrdinalIgnoreCase) ||
                    Read(r)["codigo"].Contains(term,StringComparison.OrdinalIgnoreCase) || people.Contains(Read(r)["cliente"])).Select(r=>r.Id).ToArray();
                query=query.Where(r=>matches.Contains(r.Id));
            }
            else query = query.Where(row => row.Name.Contains(term));
        }
        if (trades && exchange!=null) query = await exchange.ApplyAsync(query,ct);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(row => row.Changed).ThenBy(row => row.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var columns = (resource.Columns ?? []).Where(key => key is not ("nome" or "status" or "senha" or "relato")).Distinct().ToArray();
        var references = new Dictionary<string, IReadOnlyList<ExpansionOption>>();
        foreach (var field in resource.Fields.Where(field => field.Kind == "reference" && columns.Contains(field.Key)))
            references[field.Key] = await OptionsAsync(field, ct);
        return new(rows.Select(row =>
        {
            var data = ReadResourceData(resource, row);
            var projected = columns.ToDictionary(key => key, key =>
            {
                var value = data.GetValueOrDefault(key) ?? "—";
                if (StockTransferLabel(key, data) is { } label) return label;
                return references.TryGetValue(key,out var options) && value != "—"
                    ? options.FirstOrDefault(item => item.Value == value)?.Label ?? "Registro vinculado" : value;
            });
            return Summary(row) with { Columns = projected };
        }).ToArray(), count, page, pageSize);
    }

    public async Task<ExpansionDetail> ReadAsync(string key, Guid id, CancellationToken ct)
    {
        var resource = Resolve(key);
        var row = await Scope(resource.Kind).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new MissingRecord();
        var values = ReadResourceData(resource, row);
        if (RestrictedDriver(key))
            return new(ToSummary(row), new() { ["nome"]=row.Name, ["status"]=row.State }, [], []);
        if (resource.Key == Permission.DispatchCheck)
        {
            if (row.Archived || row.State != DispatchInspection.Pending) throw new MissingRecord();
            var lot = await GetAsync("lotes", Guid.Parse(values["lote"]), ct);
            return new(ToSummary(row), new() { ["nome"] = row.Name, ["data"] = values["data"], ["produtoSaida"] = lot.Name }, [], []);
        }
        values.Remove("senha");
        values.Remove("senhaHash");
        values.Remove("chavePortal");
        values.Remove("acessoRota");
        if(product.Slug=="contabilidade")values.Remove("carteira");
        if(product.Slug=="advocacia" && LegalAutomation.Supports(key) && !access.Unit.Administrator)
            values.Remove("ultimaExecucao");
        values.Remove("pin");
        values.Remove("pinHash");
        values.Remove("documentoDepositanteTransferido");
        // The private snapshot includes the depositor at closure. Only return the permission-filtered wave view.
        if (product.Slug == "logistica" && key == "ondas") values.Remove("historicoPedidos");
        if (product.Slug == "advocacia" && !MayReadSecret(row)) values.Remove("relato");
        if (key == BlindReceipt.Key && !access.Unit.Administrator)
            return new(Summary(row), BlindReceipt.ForCounter(values), [], []);
        var attachments = await db.ExpansionFiles.Where(file => file.RecordId == id && file.BranchId == access.BranchId)
            .Select(file => new ExpansionFileInfo(file.Id, file.Name, file.Field)).ToListAsync(ct);
        var history = await db.ExpansionEvents.Where(item => item.RecordId == id && item.BranchId == access.BranchId)
            .OrderByDescending(item => item.Created).Take(100)
            .Select(item => new ExpansionHistory(item.Action, item.State, item.Created)).ToListAsync(ct);
        return new(Summary(row), values, attachments, history);
    }

    public async Task<(string Name, string ContentType, byte[] Data)> DownloadAsync(string key, Guid id, Guid fileId, CancellationToken ct)
    {
        var resource = Resolve(key);
        if (RestrictedDriver(key) || resource.Key == Permission.DispatchCheck || resource.Key == BlindReceipt.Key && !access.Unit.Administrator)
            throw new AccessDenied();
        if (!await Scope(resource.Kind).AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var item = await db.ExpansionFiles.AsNoTracking()
            .SingleOrDefaultAsync(row => row.RecordId == id && row.Id == fileId && row.BranchId == access.BranchId, ct)
            ?? throw new MissingRecord();
        return (item.Name, item.ContentType, item.Content);
    }

    // A referência pertence a um formulário autorizado. A ficha da equipe continua privativa da gestão.
    private bool OpticalStaffChoice(ExpansionResource source, ExpansionField field) =>
        product.Slug == "oticas" && source.Key == "equipe" &&
        Module.Resources.Any(owner => owner.Fields.Any(candidate => ReferenceEquals(candidate, field)) &&
            MayRead(owner, product.Slug, access.Unit));

    private static bool ActiveStaff(ExpansionRecord row) =>
        (Read(row).GetValueOrDefault("status") ?? row.State) == "Ativo";

    public async Task<IReadOnlyList<ExpansionOption>> OptionsAsync(ExpansionField field, CancellationToken ct)
    {
        if (field.Kind == "branch-destination")
            return StockTransferUnits().OrderBy(unit => unit.Branch)
                .Select(unit => new ExpansionOption(unit.BranchId.ToString(), unit.Branch)).ToArray();
        if (field.Kind == "cash-destination" && product.Slug == "oticas")
        {
            access.Require(Permission.Finance);
            var units = access.Units.Where(unit => unit.CompanyId == access.CompanyId && unit.Active && unit.Can(Permission.Finance))
                .ToDictionary(unit => unit.BranchId, unit => unit.Branch);
            var branches = units.Keys.ToArray();
            var sessions = await db.ExpansionRecords.IgnoreQueryFilters().AsNoTracking()
                .Where(row => row.CompanyId == access.CompanyId && branches.Contains(row.BranchId) && row.Kind == "sessoes-caixa"
                    && row.State == "Aberta" && !row.Archived).OrderBy(row => row.Name).Take(200).ToListAsync(ct);
            return sessions.Select(row => new ExpansionOption(row.Id.ToString(), units[row.BranchId] + " · " + row.Name)).ToArray();
        }
        if (field.Kind != "reference") return field.Options ?? [];
        var source = field.Source is { } key ? Module.Source(key) : null;
        if (source is null) return [];
        var staff = OpticalStaffChoice(source, field);
        if (!staff && !MayRead(source, product.Slug, access.Unit)) return [];
        var query = Scope(source.Kind).AsNoTracking().Where(row => !row.Archived);
        if (field.Requirements is { Length: > 0 } statuses) query = query.Where(row => statuses.Contains(row.State));
        if(product.Slug=="logistica" && source.Key is FreightDocuments.CteProfile or FreightDocuments.ManifestProfile or FreightDocuments.Cte)
        {
            var rows=await query.OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToArrayAsync(ct);
            return rows.Select(row=>{
                var data=Read(row);
                var label=row.Name+" · "+data["ambiente"]+" · "+(source.Key==FreightDocuments.Cte
                    ?data["chave"]:data["cnpj"]+" · Série "+data["serie"]);
                return new ExpansionOption(row.Id.ToString(),label);
            }).ToArray();
        }
        if(source.Key==OfficeInvoices.Issuers || field.Key=="cliente" && source.Key=="terceiros")
        {
            var rows=await query.OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToArrayAsync(ct);
            return rows.Select(row=>{
                var fields=Read(row);
                var label=source.Key==OfficeInvoices.Issuers?fields["cnpj"]+" · "+fields["ambiente"]+" · Série "+fields.GetValueOrDefault("serie","—")
                    :fields.GetValueOrDefault("documento","—");
                return new ExpansionOption(row.Id.ToString(),row.Name+" · "+label);
            }).ToArray();
        }
        if(product.Slug=="recarga" && source.Key is "meios-rede" or "dicionarios-rede")
        {
            var options=await query.OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToListAsync(ct);
            return options.Select(r=>new ExpansionOption(r.Id.ToString(),r.Name+" · "+ChargingOffice.Options(Read(r),source.Key))).ToArray();
        }
        if(product.Slug=="logistica" && source.Key is "locais-frota" or "motivos-frota" or "servicos-oficina")
        {
            var options=await query.OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToListAsync(ct);
            return options.Select(r=>new ExpansionOption(r.Id.ToString(),source.Key switch{
                "locais-frota"=>LogisticsOrders.Place(r.Name,Read(r)),
                "servicos-oficina"=>Read(r)["codigo"]+" · "+r.Name+" · R$ "+Read(r)["preco"].Replace('.',',')+" / "+Read(r)["unidade"],
                _=>r.Name
            })).ToArray();
        }
        if(product.Slug=="logistica" && (ExpansionResource.TeamResource(source.Key) || source.Key=="faturas-transporte"))
        {
            var choices=await query.OrderBy(row=>row.Name).ThenBy(row=>row.Id).ToListAsync(ct);
            return choices.Select(row=>new ExpansionOption(row.Id.ToString(),source.Key switch{
                "colaboradores-frota"=>row.Name+" · "+Read(row)["codigo"],
                "regras-comissao"=>row.Name+" · "+Read(row)["origem"],
                "faturas-transporte"=>row.Name+" · "+Read(row)["competencia"],
                _=>row.Name
            })).ToArray();
        }
        if (product.Slug=="logistica" && (WarehouseMaster(source.Key) || source.Kind is "lotes" or "depositantes"))
            return await WarehouseOptionsAsync(source.Kind,query,ct);
        if (staff)
        {
            var people = await query.OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(ct);
            return people.Where(ActiveStaff).Select(row => new ExpansionOption(row.Id.ToString(), row.Name)).ToArray();
        }
        if (product.Slug == "oticas" && source.Key is "produtos" or "clientes" or "ordens-servico" ||
            product.Slug == "logistica" && source.Key is "frota" or "motoristas" or "viagens" or "reservas-frota"
            or "tipos-checklist" or "postos" or "combustiveis" or "categorias-frota" or "seguros")
        {
            var names = await query.OrderBy(row=>row.Name).ThenBy(row=>row.Id)
                .Select(row=>new {row.Id,row.Name}).ToListAsync(ct);
            return names.Select(row=>new ExpansionOption(row.Id.ToString(),row.Name)).ToArray();
        }
        if (product.Slug == "contabilidade")
        {
            var choices = await query.OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(ct);
            return choices.Select(row => new ExpansionOption(row.Id.ToString(),
                ExpansionAccountingViews.ReferenceLabel(source.Key,row.Name,Read(row)))).ToArray();
        }
        return (await query.OrderBy(row => row.Name).ThenBy(row => row.Id).Take(300)
            .Select(row => new { row.Id, row.Name }).ToListAsync(ct))
            .Select(row => new ExpansionOption(row.Id.ToString(), row.Name)).ToArray();
    }

    public bool MayManage(ExpansionResource resource, ExpansionSummary row)
        => resource.Create && !row.Archived && !row.VerifiedReceipt && (resource.Mutable is not { Length: > 0 } || resource.Mutable.Contains(row.State))
           && !(product.Slug == "advocacia" && (row.ContractTitle || row.HasSettlement))
           && !(product.Slug == "contabilidade" && row.GeneratedEntry)
           && !(product.Slug == "oticas" && row.LinkedCredit)
           && !ExpansionWorkflow.IsFinal(product.Slug, resource.Key, row.State);

    public IReadOnlyList<ExpansionAction> Actions(ExpansionResource resource, ExpansionSummary row) =>
        row.Archived ? [] : ExpansionWorkflow.Actions(product.Slug, resource).Where(action =>
            (action.States is not { Length: > 0 } || action.States.Contains(row.State))
            && !(product.Slug=="oticas" && resource.Key is "vendas" or "trocas" && action.Key!="duplicar-venda" && !access.Unit.Can(Permission.Finance))
            && !(product.Slug=="logistica" && action.Key is "aprovar-servico" or "reabrir-servico"
                && (!access.Unit.Can(Permission.Finance) || !access.Unit.Can(Permission.Clients)))
            && !(product.Slug=="logistica" && row.HasSettlement && resource.Key is "vales-frota" or "comissoes-frota")
            && (action.Key != "revogar-avisos" || row.DeliveryAccess && access.Unit.Administrator)
            && (action.Key != "conferir-onda" || !row.BlindDispatch)
            && (action.Key != "enviar-conferencia" || row.BlindDispatch)
            && !(product.Slug=="recarga" && !access.Unit.Administrator && ChargingOffice.AdminAction(action.Key))
            && !(product.Slug=="advocacia" && !access.Unit.Administrator && PracticeDesk.RequiresAdministrator(action.Key))
            && !(product.Slug == "advocacia" && resource.Key == "receber" && row.ContractTitle && action.Key == "cancelar-titulo")
            && !(product.Slug == "contabilidade" && row.HasSettlement && action.Key is "reabrir-titulo" or "estornar" or "ler-mensagem" or "responder-mensagem")
            && ExpansionWorkflow.Available(product.Slug, resource.Key, action.Key, row.State)).ToArray();

    public async Task<Guid> SaveAsync(string key, Guid? id, ExpansionInput input, IReadOnlyList<ExpansionUpload> uploads, CancellationToken ct)
    {
        var resource = Resolve(key);
        if (!resource.Create) throw new AccessDenied();
        await PrepareWriteAsync(resource, input, ct);
        var fingerprint = Fingerprint("Salvar", key, id, input, uploads);
        if (await ReplayAsync(input.Operation, fingerprint, ct) is { } replay) return replay;
        // Uma inclusão recusada não pode ficar pendente para o próximo SaveChanges do contexto.
        var row = id is { } existing ? await GetAsync(resource.Kind, existing, ct) : Draft(resource.Kind, "", "");
        if (id.HasValue) RequireEditable(resource, row, input.Version);
        else if (input.Version != 0) throw new InvalidData("Uma ficha nova deve iniciar sem versão.");
        var fields = input.Fields;
        if (product.Slug == "contabilidade" && resource.Key == "contas" && fields?.ContainsKey("tipoConta") != true)
        {
            fields = fields is null ? [] : new(fields);
            fields["tipoConta"] = ReadResourceData(resource, row)["tipoConta"];
        }
        var values = await ValidateAsync(resource.Fields, fields, ct);
        if (product.Slug == "contabilidade" && key == "fiscal" && values["documento"] is { Length: 44 } document && document.All(char.IsAsciiDigit))
            await EnsureNewFiscalKeyAsync(values["empresa"], document, id, ct);
        var existingFiles = id.HasValue ? await db.ExpansionFiles.Where(file => file.RecordId == row.Id)
            .Select(file => file.Field).ToListAsync(ct) : [];
        RequireFiles(resource.Fields, uploads, existingFiles);
        if (product.Slug == "advocacia" && id.HasValue && !MayReadSecret(row))
        {
            if (!string.IsNullOrEmpty(values.GetValueOrDefault("relato"))) throw new AccessDenied();
            if (Read(row).GetValueOrDefault("relato") is { } secret) values["relato"] = secret;
        }
        await ValidateGroupsAsync(resource,input,values,ct);
        if (product.Slug=="logistica" && key=="recebimento") await BindReceiptAsync(values,ct);
        if (product.Slug=="logistica" && key=="transferencias") await BindPlaceAsync(values,"nome",ct);
        var master=product.Slug=="logistica" && WarehouseMaster(key);
        var title=values.GetValueOrDefault("nome") ?? values.GetValueOrDefault("codigo") ?? resource.Label;
        var name=RequireName(master && title.Length>240?title[..240]:title);
        if(product.Slug=="contabilidade" && key==AccountingInvitations.Import)
            await new ExpansionWorkflow(this).PrepareClientImportAsync(row,values,id.HasValue,uploads,ct);
        if (product.Slug == "contabilidade" && key == "importacoes")
        {
            if (uploads.Count > 1) throw new InvalidData("Selecione um único extrato por importação.");
            if (uploads.Count == 1)
            {
                if (id.HasValue) throw new InvalidData("Para trocar o arquivo, exclua a prévia e prepare uma nova importação.");
                AccountingStatementLine.Prepare(values,uploads[0]);
            }
            else
            {
                var prior = Read(row);
                foreach (var field in new[] {"previa","linhas","entradas","saidas"}) values[field] = prior[field];
            }
        }
        var previousName = row.Name;
        var previousState = row.State;
        row.Name = name;
        var state = resource.Initial ?? resource.Mutable?.FirstOrDefault() ?? values.GetValueOrDefault("status") ?? "Ativo";
        row.State = id.HasValue ? row.State : state;
        try
        {
            if (master) await SaveWarehouseMasterAsync(row,values,id.HasValue,ct);
            else await new ExpansionWorkflow(this).OnSaveAsync(resource, row, values, id.HasValue, ct);
        }
        catch
        {
            row.Name = previousName;
            row.State = previousState;
            throw;
        }
        Write(row, values, id.HasValue);
        if (!id.HasValue) db.ExpansionRecords.Add(row);
        foreach (var upload in uploads)
            await AddFileAsync(row, upload, ct);
        RecordEvent(row, id.HasValue ? "Editar" : "Cadastrar", input.Operation, fingerprint);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task<Guid> ActAsync(string key, Guid id, string action, ExpansionInput input, IReadOnlyList<ExpansionUpload> uploads, CancellationToken ct)
    {
        var resource = Resolve(key);
        await PrepareWriteAsync(resource, input, ct);
        if(product.Slug=="recarga" && !access.Unit.Administrator && ChargingOffice.AdminAction(action))throw new AccessDenied();
        if(product.Slug=="advocacia" && !access.Unit.Administrator && PracticeDesk.RequiresAdministrator(action))
            throw new AccessDenied();
        if (product.Slug=="oticas" && key is "vendas" or "trocas" && action is not ("duplicar-venda" or "arquivar"))
            access.Require(Permission.Finance);
        if (product.Slug=="logistica" && action is "aprovar-servico" or "reabrir-servico")
        {
            access.Require(Permission.Finance);
            access.Require(Permission.Clients);
        }
        var fingerprint = Fingerprint(action, key, id, input, uploads);
        if (await ReplayAsync(input.Operation, fingerprint, ct) is { } replay) return replay;
        var row = await GetAsync(resource.Kind, id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (action == "arquivar")
        {
            RequireEditable(resource, row, input.Version);
            if (product.Slug == "contabilidade" && key == "conciliacao")
                await new ExpansionWorkflow(this).CheckBankPeriodAsync(Read(row),ct);
            var reference = id.ToString();
            var receipt = product.Slug == "logistica" && resource.Key == "recebimento";
            if (await db.ExpansionRecords.AnyAsync(item => item.CompanyId == access.CompanyId && !item.Archived
                && item.Id != id && item.Data.Contains(reference)
                && !(receipt && item.Kind == "movimentacoes" && (item.State == "Recebimento" || item.State == "Correção de recebimento")), ct))
                throw new InvalidData("Outro registro usa esta ficha. Remova o vínculo antes de arquivar.");
            if (receipt) new ExpansionWorkflow(this).ArchiveReceipt(row);
            row.Archived = true;
            if(product.Slug=="logistica" && resource.Key==DeliveryTracking.Settings)
                await DeliveryTracking.CancelPendingAsync(db,row,Read(row),ct);
        }
        else
        {
            var operation = Actions(resource, Summary(row)).FirstOrDefault(candidate => candidate.Key == action)
                ?? throw new InvalidData("A operação não está disponível para esta situação.");
            var fields = await ValidateAsync(operation.Fields, input.Fields, ct);
            RequireFiles(operation.Fields, uploads, []);
            await new ExpansionWorkflow(this).ActAsync(resource, row, operation.Key, fields, ct, input.Grids);
            foreach (var upload in uploads)
                await AddFileAsync(row, upload, ct);
        }
        row.Version++;
        row.Changed = DateTimeOffset.UtcNow;
        RecordEvent(row, action, input.Operation, fingerprint);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    internal string Slug => product.Slug;
    internal TonniDb Db => db;
    internal Access Access => access;
    private IEnumerable<AllowedUnit> StockTransferUnits() => access.Units.Where(unit => unit.CompanyId == access.CompanyId
        && unit.BranchId != access.BranchId && unit.Active && unit.Can(Permission.Operations));

    internal AllowedUnit StockTransferDestination(string? value) =>
        Guid.TryParse(value, out var id) && StockTransferUnits().FirstOrDefault(unit => unit.BranchId == id) is { } destination
            ? destination : throw new InvalidData("Selecione outra filial ativa e autorizada para operações na mesma empresa.");

    public static string? StockTransferLabel(string key, IReadOnlyDictionary<string, string> fields) => key switch
    {
        "destino" => fields.GetValueOrDefault("unidadeDestino"),
        "produto" or "lote" => fields.GetValueOrDefault("itemTransferido"),
        _ => null
    };
    internal IQueryable<ExpansionRecord> Scope(string kind)
    {
        var scope = db.ExpansionRecords.Where(row => row.CompanyId == access.CompanyId
            && row.BranchId == access.BranchId && row.Kind == kind);
        if(product.Slug=="recarga" && !access.Unit.Administrator)
        {
            if(kind=="retornos-rede")return scope.Where(row=>row.AuthorId==access.User.Id);
            if(kind=="comunicados")return scope.Where(row=>row.State=="Publicado");
            if(kind=="versoes-rede")return scope.Where(row=>row.State=="Vigente");
        }
        if(product.Slug=="oticas" && kind==OpticalSetup.Key)
            return scope.Where(row=>row.AuthorId==access.User.Id);
        if(product.Slug=="advocacia" && kind==LegalAutomation.Runs && !access.Unit.Administrator)
            return scope.Where(row=>row.AuthorId==access.User.Id);
        if(product.Slug=="advocacia" && kind=="avisos" && !access.Unit.Administrator)
            return scope.Where(row=>row.AuthorId==access.User.Id || row.State=="Publicado");
        if (kind == BlindReceipt.Key && !access.Unit.Administrator)
            return scope.Where(row => !row.Archived && row.State != "Rascunho");
        return product.Slug == "recarga" && kind == "sessoes" && !access.Unit.Administrator
            || product.Slug == "videoconferencia" && kind == "reunioes" && !access.Unit.Administrator
            || product.Slug == "editais" && kind == "alertas"
            ? scope.Where(row => row.AuthorId == access.User.Id) : scope;
    }

    internal async Task<ExpansionRecord> GetAsync(string kind, Guid id, CancellationToken ct) =>
        await Scope(kind).SingleOrDefaultAsync(row => row.Id == id && !row.Archived, ct) ?? throw new MissingRecord();

    private ExpansionRecord Draft(string kind, string name, string state) => new()
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, Kind = kind, Name = name, State = state,
            AuthorId = access.User.Id, Changed = DateTimeOffset.UtcNow
        };

    internal ExpansionRecord NewRecord(string kind, string name, string state)
    {
        var row = Draft(kind, name, state);
        db.ExpansionRecords.Add(row);
        return row;
    }

    internal void Write(ExpansionRecord row, Dictionary<string, string> values, bool advanceVersion = false)
    {
        row.Data = JsonSerializer.Serialize(values);
        row.Changed = DateTimeOffset.UtcNow;
        if (advanceVersion) row.Version++;
    }

    internal static Dictionary<string, string> Read(ExpansionRecord row)
        => JsonSerializer.Deserialize<Dictionary<string, string>>(row.Data) ?? [];

    private Dictionary<string, string> ReadResourceData(ExpansionResource resource, ExpansionRecord row)
    {
        var values = Read(row);
        if (product.Slug == "contabilidade" && resource.Key == "contas")
            values.TryAdd("tipoConta", "Analítica");
        if (product.Slug == "contabilidade" && resource.Key == "lancamentos" && values.TryGetValue("valorDebito",out var amount))
            values.TryAdd("totalPartidas",amount);
        if (product.Slug == "oticas" && resource.Key == "transferencias")
        {
            if (values.GetValueOrDefault("destino") == "matriz") values.TryAdd("unidadeDestino", "Matriz (cadastro anterior)");
            if (values.GetValueOrDefault("destino") == "regional") values.TryAdd("unidadeDestino", "Unidade regional (cadastro anterior)");
        }
        return values;
    }

    private ExpansionSummary Summary(ExpansionRecord row) =>
        product.Slug=="oticas" && row.Kind is "trocas" or "cashback"
            ? ToSummary(row) with { State=OpticalExchangeFilter.CurrentState(row) } :
        row.Kind == BlindReceipt.Key && !access.Unit.Administrator && row.State is "Conferida" or "Divergência"
            ? ToSummary(row) with { State = "Em análise" } : ToSummary(row);

    internal static ExpansionSummary ToSummary(ExpansionRecord row) => new(row.Id, row.Name, row.State, row.Version, row.Changed, row.Archived,
        VerifiedReceipt: row.Kind == "lotes" && Read(row).ContainsKey("conferenciaCega"),
        BlindDispatch: row.Kind == "pedidos" && Read(row).GetValueOrDefault("conferenciaSaida") == "true",
        ContractTitle: row.Kind is "receber" or "pagar" && Read(row).ContainsKey("honorario"),
        HasSettlement: row.Kind is "receber" or "pagar" or "cobrancas" && Read(row).ContainsKey("ultimaBaixa")
            || row.Kind == "financeiro" && Read(row).ContainsKey("conciliacao")
            || row.Kind == "lancamentos" && Read(row).ContainsKey("encontro")
            || row.Kind == AccountingInvitations.Inbox && Read(row).GetValueOrDefault("origem")=="Escritório"
            || row.Kind is "comissoes-frota" or "vales-frota" && Read(row).ContainsKey("acerto"),
        GeneratedEntry: row.Kind == "conciliacao" && Read(row).ContainsKey("importacao")
            || row.Kind == "fiscal" && (Read(row).ContainsKey("chaveNfe") || Read(row).ContainsKey("lancamentoFiscal"))
            || row.Kind == "obrigacoes" && Read(row).ContainsKey("imposto"),
        DeliveryAccess: row.Kind==DeliveryTracking.Route && Read(row).ContainsKey("acessoRota"),
        LinkedCredit: row.Kind == "cashback" && (Read(row).ContainsKey("venda") || Read(row).ContainsKey("consumo") || Read(row).ContainsKey("troca"))
            || row.Kind is "receber" or "pagar" && Read(row).ContainsKey("origem"));

    private async Task PrepareWriteAsync(ExpansionResource resource, ExpansionInput input, CancellationToken ct)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Informe o identificador da operação.");
        if (input.Grids?.Values.Any(rows => rows is null || rows.Any(row => row is null)) == true)
            throw new InvalidData("O formulário contém uma linha inválida.");
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("A gravação exige uma transação.");
        if ((product.Slug == "oticas" || product.Slug == "logistica" && (resource.Key == "transferencias-filiais" || ExpansionResource.FreightResource(resource.Key)))
            && !await DbScope.LockCompanyAsync(db,access.CompanyId,ct)) throw new AccessDenied();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new AccessDenied();
    }

    private async Task<Dictionary<string, string>> ValidateAsync(ExpansionField[] schema, IReadOnlyDictionary<string, string>? input,
        CancellationToken ct)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in schema)
        {
            if (field.Calculated || field.Kind == "file" || field.HideIf is { } hide && input?.GetValueOrDefault(hide) == "true")
                continue;
            var value = input?.GetValueOrDefault(field.Key)?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                if (field.Required && (field.Key != "relato" || product.Slug != "advocacia"))
                    throw new InvalidData("Preencha " + field.Label + ".");
                continue;
            }
            if (value.Length > (field.Kind == "textarea" ? 12000 : 500)) throw new InvalidData(field.Label + " excede o tamanho aceito.");
            if (field.Options is { Length: > 0 } options && !options.Any(option => option.Value == value))
                throw new InvalidData("Selecione uma opção válida para " + field.Label + ".");
            if (field.Kind == "number")
            {
                if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                    || field.Min is decimal min && number < min || field.Max is decimal max && number > max
                    || Math.Abs(number) > 999_999_999_999m || field.Step is > 0 && (number - (field.Min ?? 0m)) % field.Step.Value != 0m)
                    throw new InvalidData("Confira o valor numérico de " + field.Label + ".");
                value = number.ToString(CultureInfo.InvariantCulture);
            }
            if (field.Kind == "date" && !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new InvalidData("Informe uma data válida para " + field.Label + ".");
            if (product.Slug is "advocacia" or "logistica" && field.Kind == "time" && !TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new InvalidData("Informe a hora e os minutos em " + field.Label + ".");
            if (field.Kind == "month" && !DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new InvalidData("Informe mês e ano para " + field.Label + ".");
            if (field.Kind == "email" && (!MailAddress.TryCreate(value, out var email) || email.Address != value))
                throw new InvalidData("Informe um e-mail válido em " + field.Label + ".");
            if (field.Kind == "url" && (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("https" or "http") || !string.IsNullOrEmpty(uri.UserInfo)))
                throw new InvalidData("Informe um endereço HTTP ou HTTPS em " + field.Label + ".");
            if (field.Kind == "checkbox" && value is not ("true" or "false"))
                throw new InvalidData("Campo de seleção inválido em " + field.Label + ".");
            if (field.Kind == "branch-destination") value = StockTransferDestination(value).BranchId.ToString();
            if (field.Kind == "reference")
            {
                var source = field.Source is { } key ? Module.Source(key) : null;
                if (source is null || !Guid.TryParse(value, out var id)) throw new InvalidData("Selecione " + field.Label + ".");
                var staff = OpticalStaffChoice(source, field);
                if (!staff && !MayRead(source, product.Slug, access.Unit)) throw new AccessDenied();
                var referenced = await GetAsync(source.Kind, id, ct);
                if (staff && !ActiveStaff(referenced)) throw new InvalidData("Selecione um profissional ativo da unidade.");
                if (field.Requirements is { Length: > 0 } states && !states.Contains(referenced.State))
                    throw new InvalidData("A situação do registro selecionado em " + field.Label + " mudou.");
                if (field.Depends is { } parent && input?.GetValueOrDefault(parent) != Read(referenced).GetValueOrDefault(parent))
                    throw new InvalidData(field.Label + " precisa pertencer à opção selecionada anteriormente.");
                value = id.ToString();
            }
            result[field.Key] = value;
        }
        return result;
    }

    private async Task ValidateGroupsAsync(ExpansionResource resource,ExpansionInput input,Dictionary<string,string> values,CancellationToken ct)
    {
        foreach (var grid in resource.Groups ?? [])
        {
            var entries = input.Grids?.GetValueOrDefault(grid.Key) ?? [];
            if (entries.Count > (grid.Limit ?? 50)) throw new InvalidData("O limite de linhas foi excedido em " + grid.Label + ".");
            var rows = new List<Dictionary<string, string>>();
            foreach (var entry in entries.Where(entry => entry.Values.Any(value => !string.IsNullOrWhiteSpace(value))))
                rows.Add(await ValidateAsync(grid.Fields, entry, ct));
            if (rows.Count > 0) values[grid.Key] = JsonSerializer.Serialize(rows);
        }
    }

    private async Task AddFileAsync(ExpansionRecord row, ExpansionUpload upload, CancellationToken ct)
    {
        var name = Path.GetFileName(upload.Name.Replace('\\', '/'));
        if (upload.Content.Length > UploadLimit || name.Length is 0 or > 200 || name.Any(char.IsControl)
            || FileVerification.MediaType(name, upload.Content) is not { } type)
            throw new InvalidData("Selecione PDF, imagem PNG, JPG, WEBP, CSV ou texto com até 3 MB.");
        if (!await files.CleanAsync(upload.Content, ct)) throw new InvalidData("A verificação recusou o anexo.");
        db.ExpansionFiles.Add(new()
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, RecordId = row.Id,
            Name = name, ContentType = type, Field = upload.Field, Content = upload.Content
        });
    }

    private static void RequireFiles(ExpansionField[] schema, IReadOnlyList<ExpansionUpload> uploads, IReadOnlyCollection<string> existing)
    {
        var allowed = schema.Where(field => field.Kind == "file").ToArray();
        if (uploads.Count > 4 || uploads.Any(upload => !allowed.Any(field => field.Key == upload.Field)))
            throw new InvalidData("Confira os campos de anexo.");
        foreach (var field in allowed.Where(field => field.Required))
            if (!existing.Contains(field.Key) && !uploads.Any(upload => upload.Field == field.Key))
                throw new InvalidData("Anexe um arquivo em " + field.Label + ".");
    }

    private bool MayReadSecret(ExpansionRecord row) => access.Unit.Administrator || row.AuthorId == access.User.Id;

    private void RequireEditable(ExpansionResource resource, ExpansionRecord row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (!MayManage(resource, ToSummary(row))) throw new InvalidData("O registro possui um efeito confirmado ou uma situação que impede a alteração.");
    }

    private async Task<Guid?> ReplayAsync(Guid operation, string fingerprint, CancellationToken ct)
    {
        var eventRow = await db.ExpansionEvents.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == access.BranchId && row.AuthorId == access.User.Id && row.OperationId == operation, ct);
        if (eventRow is null) return null;
        if (eventRow.Fingerprint != fingerprint) throw new ConcurrentEdit("Identificador de operação já usado com outros dados.");
        return eventRow.RecordId;
    }

    internal void RecordLinkedEvent(ExpansionRecord row, string action) => RecordEvent(row, action, Guid.NewGuid(), "");

    private void RecordEvent(ExpansionRecord row, string action, Guid operation, string fingerprint)
    {
        var item=new ExpansionEvent()
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, RecordId = row.Id, AuthorId = access.User.Id,
            OperationId = operation, Fingerprint = fingerprint, Action = action, State = row.State,
            RecordVersion = row.Version, Created = DateTimeOffset.UtcNow
        };
        db.ExpansionEvents.Add(item);
        CaptureLogisticsEvent(row,item);
    }

    private static string Fingerprint(string action, string kind, Guid? id, ExpansionInput input, IReadOnlyList<ExpansionUpload> uploads)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(new
        {
            action, kind, id, input.Version,
            Fields = input.Fields?.OrderBy(item => item.Key, StringComparer.Ordinal).ToArray(),
            Grids = input.Grids?.OrderBy(item => item.Key, StringComparer.Ordinal).Select(grid => new
            {
                grid.Key, Rows = grid.Value.Select(row => row.OrderBy(item => item.Key, StringComparer.Ordinal).ToArray())
            }),
            Files = uploads.OrderBy(file => file.Field, StringComparer.Ordinal).Select(file => new
            { file.Field, file.Name, Hash = Convert.ToHexString(SHA256.HashData(file.Content)) })
        });
        return Convert.ToHexString(SHA256.HashData(data));
    }

    private static string RequireName(string name)
        => name.Length is > 0 and <= 240 ? name : throw new InvalidData("Informe um título com até 240 caracteres.");
}
