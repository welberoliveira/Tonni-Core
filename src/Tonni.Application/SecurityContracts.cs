using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityContractInput(Guid Operation, Guid ClientUnitId, Guid SiteId, Guid? QuoteId,
    string? Service, string? Coverage, int Months, DateOnly StartsOn, DateOnly? EndsOn, int Version = 0);
public sealed record SecurityContractDecision(int Version, string? State, string? Note);
public sealed record SecurityContractSite(Guid Id, Guid ClientUnitId, string Name, string Client);
public sealed record SecurityContractSource(Guid Id, string Code, Guid ClientUnitId, string Client, Guid SiteId, string Site, string Service, Guid? ContractId);
public sealed record SecurityContractRow(Guid Id, string Code, Guid ClientUnitId, Guid SiteId, string Client, string Site, string Service,
    int Months, DateOnly StartsOn, DateOnly? EndsOn, string State, int Version)
{
    public string Status => State == SecurityContracts.Active && EndsOn < SecurityQuotes.Today ? SecurityContracts.Expired : State;
}
public sealed record SecurityContractList(IReadOnlyList<SecurityContractRow> Items, bool More);
public sealed record SecurityContractPlanRow(Guid Id, string Name, DateOnly NextDate, bool Active);
public sealed record SecurityContractStep(string State, string Author, string Note, DateTimeOffset Created);
public sealed record SecurityContractDetail(SecurityContractRow Contract, string Address, string Coverage, Guid? QuoteId, string? QuoteCode,
    IReadOnlyList<SecurityContractPlanRow> Plans, IReadOnlyList<SecurityContractStep> History);
public sealed record SecurityPlanContract(Guid Id, string Code, Guid SiteId, string Site, int Months, DateOnly StartsOn,
    DateOnly? EndsOn, string State, Guid[] Systems)
{
    public bool Covers(DateOnly date) => State == SecurityContracts.Active && date >= StartsOn && (EndsOn is null || date <= EndsOn);
}

public sealed class SecurityContracts(TonniDb db, Access access, AccessService audit, SecurityOperations operations)
{
    public const string Title = "Contratos de manutenção";
    public const string Draft = "Rascunho";
    public const string Active = "Ativo";
    public const string Closed = "Encerrado";
    public const string Archived = "Arquivado";
    public const string Expired = "Vencido";
    private const int PageSize = 25;
    public static IReadOnlyList<string> States { get; } = [Draft, Active, Expired, Closed, Archived];

    private IQueryable<T> Local<T>(IQueryable<T> records) where T : class, IBranchRecord => records
        .Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);
    private IQueryable<SecurityContract> Contracts => Local(db.SecurityContracts);

    public void Require()
    {
        operations.Require(admin: true);
        access.Require(Permission.Finance);
    }

    public async Task<SecurityContractList> ListAsync(string? search, Guid? siteId, string? state, int page, CancellationToken ct)
    {
        Require();
        var query = Contracts.AsNoTracking();
        if (siteId.HasValue) query = query.Where(item => item.SiteId == siteId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = RecordCode.Parse(term, "CM") is ushort number ? query.Where(item => item.Number == number)
                : query.Where(item => item.Client.Contains(term) || item.Site.Contains(term) || item.Service.Contains(term));
        }
        var today = SecurityQuotes.Today;
        query = state switch
        {
            null or "" => query.Where(item => item.State != Archived),
            Active => query.Where(item => item.State == Active && (item.EndsOn == null || item.EndsOn >= today)),
            Expired => query.Where(item => item.State == Active && item.EndsOn < today),
            Draft or Closed or Archived => query.Where(item => item.State == state),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        var rows = await query.OrderByDescending(item => item.Number).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(ct);
        audit.Log(Guid.Empty, "seguranca.contrato_listar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(PageSize).Select(View).ToArray(), rows.Length > PageSize);
    }

    public async Task<IReadOnlyList<SecurityContractSite>> SitesAsync(CancellationToken ct)
    {
        Require();
        return await (from site in Local(db.SecuritySites).AsNoTracking()
            join local in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals local.Id
            join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
            where site.Active && local.Active
            orderby client.Name, site.Name, site.Id
            select new SecurityContractSite(site.Id, local.Id, site.Name, client.Name)).ToArrayAsync(ct);
    }

    public async Task<SecurityContractSource> QuoteAsync(Guid quoteId, CancellationToken ct)
    {
        Require();
        var quote = await FindQuoteAsync(quoteId, ct);
        var existing = await Contracts.Where(item => item.QuoteId == quoteId).Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct);
        if (existing is null) ValidateQuote(quote);
        return new(quote.Id, RecordCode.Format(quote.Number, SecurityQuotes.Prefix), quote.ClientUnitId, quote.Client,
            quote.SiteId, quote.Site, quote.Services, existing);
    }

    public async Task<SecurityContractDetail> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var contract = await FindAsync(id, false, ct);
        var plans = await (from link in Local(db.SecurityContractPlans).AsNoTracking()
            join plan in Local(db.SecurityPlans).AsNoTracking() on link.PlanId equals plan.Id
            where link.ContractId == id
            orderby plan.NextDate, plan.Name, plan.Id
            select new SecurityContractPlanRow(plan.Id, plan.Name, plan.NextDate, plan.Active)).ToArrayAsync(ct);
        var history = await Local(db.SecurityContractEvents).AsNoTracking().Where(item => item.ContractId == id)
            .OrderByDescending(item => item.Version).Select(item => new SecurityContractStep(item.State, item.Author, item.Note, item.Created)).ToArrayAsync(ct);
        var quote = contract.QuoteId is Guid quoteId ? await FindQuoteAsync(quoteId, ct) : null;
        audit.Log(id, "seguranca.contrato_consultar");
        await db.SaveChangesAsync(ct);
        return new(View(contract), contract.Address, contract.Coverage, quote?.Id,
            quote is null ? null : RecordCode.Format(quote.Number, SecurityQuotes.Prefix), plans, history);
    }

    public async Task<Guid> SaveAsync(Guid? id, SecurityContractInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Operation == Guid.Empty || input.Months is not (1 or 3 or 12)
            || input.StartsOn.Year is < 2000 or > 2100 || input.EndsOn is { Year: < 2000 or > 2100 } || input.EndsOn < input.StartsOn)
            throw new InvalidData("Confira o início, o fim e a periodicidade do contrato.");
        var service = CompanyService.Text(input.Service, "Serviço contratado", 2400);
        var coverage = CompanyService.Text(input.Coverage, "Cobertura", 2400, false);
        var stamp = AccessService.Hash(JsonSerializer.Serialize(new { input.ClientUnitId, input.SiteId, input.QuoteId,
            service, coverage, input.Months, input.StartsOn, input.EndsOn }));
        SecurityContract contract;
        if (id is Guid existingId)
        {
            contract = await FindAsync(existingId, true, ct);
            CheckVersion(contract, input.Version);
            if (contract.State != Draft) throw new InvalidData("Edite os contratos em rascunho.");
            if (contract.ClientUnitId != input.ClientUnitId || contract.SiteId != input.SiteId || contract.QuoteId != input.QuoteId)
                throw new InvalidData("Mantenha o cliente, a unidade e o orçamento de origem.");
            contract.Version++;
        }
        else
        {
            var original = await Contracts.AsNoTracking().SingleOrDefaultAsync(item => item.CreatedBy == access.User.Id
                && item.Operation == input.Operation, ct);
            if (original is not null)
            {
                if (original.CreateStamp != stamp) throw new ConcurrentEdit("Identificador já usado em outro contrato.");
                return original.Id;
            }
            if (input.QuoteId is Guid origin && await Contracts.AnyAsync(item => item.QuoteId == origin, ct))
                throw new ConcurrentEdit("O orçamento já está vinculado a um contrato.");
            contract = new() { CompanyId = access.CompanyId, BranchId = access.BranchId, ClientUnitId = input.ClientUnitId,
                SiteId = input.SiteId, QuoteId = input.QuoteId, CreatedBy = access.User.Id, State = Draft, Operation = input.Operation, CreateStamp = stamp };
            db.SecurityContracts.Add(contract);
        }
        var site = await ActiveSiteAsync(contract, ct);
        if (contract.QuoteId is Guid quoteId)
        {
            var quote = await FindQuoteAsync(quoteId, ct);
            ValidateQuote(quote);
            if (quote.SiteId != contract.SiteId || quote.ClientUnitId != contract.ClientUnitId)
                throw new InvalidData("Use o cliente e a unidade do orçamento aprovado.");
            contract.CoveredSystems = await QuoteSystemsAsync(quoteId, ct);
        }
        contract.Client = site.Client;
        contract.Site = site.Site.Name;
        contract.Address = site.Site.Address;
        contract.Service = service;
        contract.Coverage = coverage;
        contract.Months = input.Months;
        contract.StartsOn = input.StartsOn;
        contract.EndsOn = input.EndsOn;
        Record(contract, id.HasValue ? "Rascunho atualizado." : "Rascunho cadastrado.", id.HasValue ? "editar" : "criar");
        await db.SaveChangesAsync(ct);
        return contract.Id;
    }

    public async Task DecideAsync(Guid id, SecurityContractDecision input, CancellationToken ct)
    {
        await LockAsync(ct);
        var contract = await FindAsync(id, true, ct);
        CheckVersion(contract, input.Version);
        var allowed = (contract.State, input.State) is (Draft, Active or Archived) or (Archived, Draft) or (Active, Closed);
        if (!allowed) throw new InvalidData("A situação atual do contrato não permite essa ação.");
        var note = CompanyService.Text(input.Note, "Registro da decisão", 400);
        if (input.State == Active)
        {
            if (contract.EndsOn < SecurityQuotes.Today) throw new InvalidData("Informe uma vigência que ainda possa ser cumprida.");
            await ActiveSiteAsync(contract, ct);
            if (contract.QuoteId is Guid quoteId)
            {
                ValidateQuote(await FindQuoteAsync(quoteId, ct));
                if (contract.CoveredSystems != await QuoteSystemsAsync(quoteId, ct))
                    throw new InvalidData("Revise o rascunho para atualizar os equipamentos do orçamento.");
            }
        }
        contract.State = input.State!;
        contract.Version++;
        Record(contract, note, "decidir");
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Bytes, string Name)> PdfAsync(Guid id, CancellationToken ct)
    {
        Require();
        var contract = await FindAsync(id, false, ct);
        var code = Code(contract.Number);
        var draft = contract.State is Draft or Archived;
        var source = contract.QuoteId is Guid quoteId ? await FindQuoteAsync(quoteId, ct) : null;
        audit.Log(id, "seguranca.contrato_pdf");
        await db.SaveChangesAsync(ct);
        return (PdfReport.Create($"{(draft ? "Prévia do contrato" : "Contrato de manutenção")} · {code}", [
            access.Unit.Company + " · " + access.Unit.Branch,
            $"Cliente: {contract.Client}", $"Unidade: {contract.Site}", $"Endereço: {contract.Address}",
            $"Vigência: {contract.StartsOn:dd/MM/yyyy} a {contract.EndsOn?.ToString("dd/MM/yyyy") ?? "prazo indeterminado"}",
            $"Periodicidade: {SecurityScheduling.Periodicity(contract.Months)}", $"Serviço contratado: {contract.Service}",
            $"Cobertura: {contract.Coverage}", $"Orçamento de origem: {(source is null ? "Avulso" : RecordCode.Format(source.Number, SecurityQuotes.Prefix))}"
        ]), $"{code}.pdf");
    }

    internal async Task<SecurityPlanContract> ForPlanAsync(Guid id, CancellationToken ct)
    {
        operations.Require(admin: true);
        var record = await FindAsync(id, false, ct);
        return new(record.Id, Code(record.Number), record.SiteId, record.Site, record.Months, record.StartsOn, record.EndsOn,
            record.State, JsonSerializer.Deserialize<Guid[]>(record.CoveredSystems) ?? []);
    }

    private async Task<SiteRow> ActiveSiteAsync(SecurityContract contract, CancellationToken ct)
    {
        var site = await operations.SiteAsync(contract.SiteId, ct);
        if (site.Site.ClientUnitId != contract.ClientUnitId || !site.Site.Active
            || !await Local(db.ClientUnits).AnyAsync(item => item.Id == contract.ClientUnitId && item.Active, ct))
            throw new InvalidData("Escolha uma unidade ativa do cliente nesta filial.");
        return site;
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<SecurityContract> FindAsync(Guid id, bool tracking, CancellationToken ct) => await
        (tracking ? Contracts : Contracts.AsNoTracking()).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();

    private async Task<SecurityQuote> FindQuoteAsync(Guid id, CancellationToken ct) => await
        Local(db.SecurityQuotes).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();

    private async Task<string> QuoteSystemsAsync(Guid quote, CancellationToken ct) => JsonSerializer.Serialize(await
        Local(db.SecurityQuoteEquipment).Where(item => item.QuoteId == quote).OrderBy(item => item.SystemId).Select(item => item.SystemId).ToArrayAsync(ct));

    private static void ValidateQuote(SecurityQuote quote)
    {
        if (quote.Status != SecurityQuotes.Converted && (quote.Status != SecurityQuotes.Approved || quote.ValidUntil < SecurityQuotes.Today))
            throw new InvalidData("Selecione um orçamento aprovado dentro da validade ou que já tenha gerado a ordem.");
    }

    private static void CheckVersion(SecurityContract contract, int version)
    {
        if (contract.Version != version) throw new ConcurrentEdit();
    }

    private void Record(SecurityContract contract, string note, string action)
    {
        db.SecurityContractEvents.Add(new() { CompanyId = contract.CompanyId, BranchId = contract.BranchId, ContractId = contract.Id,
            Version = contract.Version, State = contract.State, Note = note, ActorId = access.User.Id, Author = access.User.Name, Created = DateTimeOffset.UtcNow });
        audit.Log(contract.Id, $"seguranca.contrato_{action}", detail: contract.State);
    }

    private static string Code(ushort number) => RecordCode.Format(number, "CM");
    private static SecurityContractRow View(SecurityContract item) => new(item.Id, Code(item.Number), item.ClientUnitId, item.SiteId,
        item.Client, item.Site, item.Service, item.Months, item.StartsOn, item.EndsOn, item.State, item.Version);
}
