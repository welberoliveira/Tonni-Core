using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityQuoteInput(Guid Operation, Guid ClientUnitId, Guid SiteId, Guid[]? Equipment, string? Services,
    DateOnly? ValidUntil, decimal? Total, int Version = 0);
public sealed record SecurityQuoteDecision(int Version, string? Status, string? Note);
public sealed record SecurityQuoteConversion(Guid Operation, int Version, Guid? Technician, DateOnly Due);
public sealed record SecurityQuoteChoice(Guid Id, string Name, Guid? Parent = null);
public sealed record SecurityQuoteChoices(IReadOnlyList<SecurityQuoteChoice> Clients, IReadOnlyList<SecurityQuoteChoice> Sites, IReadOnlyList<SecurityQuoteChoice> Systems);
public sealed record SecurityQuoteRow(Guid Id, string Code, Guid ClientUnitId, Guid SiteId, string Client, string Site, string Services,
    DateOnly? ValidUntil, decimal? Total, string Status, int Version, Guid? OrderId);
public sealed record SecurityQuotePage(IReadOnlyList<SecurityQuoteRow> Items, bool More);
public sealed record SecurityQuoteSystem(Guid Id, string Name, string Kind);
public sealed record SecurityQuoteStep(string Status, string Note, string Author, DateTimeOffset Created);
public sealed record SecurityQuoteView(SecurityQuoteRow Quote, string Address, IReadOnlyList<SecurityQuoteSystem> Equipment, IReadOnlyList<SecurityQuoteStep> History);
public sealed record SecurityQuoteConversionPreview(SecurityQuoteRow Quote, string Address, IReadOnlyList<SecurityQuoteSystem> Equipment, string? Technician, DateOnly Due);
public sealed record SecurityQuoteOrderOrigin(Guid Id, string Code, Guid SiteId, string Site, string Address, string Reference,
    string Services, IReadOnlyList<SecurityQuoteSystem> Equipment);

public sealed class SecurityQuotes(TonniDb db, Access access, AccessService audit, SecurityOperations operations, WorkService work)
{
    public const string Title = "Orçamentos técnicos";
    public const string Prefix = "OT";
    public const string Draft = "Rascunho";
    public const string Approved = "Aprovado";
    public const string Rejected = "Recusado";
    public const string Cancelled = "Cancelado";
    public const string Converted = "Convertido";
    private const int PageSize = 25;
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Approved, Rejected, Cancelled, Converted];
    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Finance);
    public static DateOnly Today => SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);

    private IQueryable<T> Local<T>(IQueryable<T> set) where T : class, IBranchRecord => set.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<SecurityQuote> Quotes => Local(db.SecurityQuotes);
    private IQueryable<SecurityQuoteEquipment> Equipment => Local(db.SecurityQuoteEquipment);
    private IQueryable<InstalledSecuritySystem> Systems => Local(db.SecuritySystems);

    public void Require()
    {
        operations.Require(admin: true);
        access.Require(Permission.Finance);
    }

    public async Task<SecurityQuotePage> ListAsync(string? query, Guid? site, string? status, int page, CancellationToken ct)
    {
        Require();
        var rows = Quotes.AsNoTracking();
        if (site.HasValue)
        {
            await operations.SiteAsync(site.Value, ct);
            rows = rows.Where(row => row.SiteId == site);
        }
        var term = CompanyService.Text(query, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.Number == code || row.Client.Contains(term) || row.Site.Contains(term) || row.Services.Contains(term));
        }
        if (!string.IsNullOrEmpty(status))
        {
            if (!Statuses.Contains(status)) throw new InvalidData("Selecione uma situação válida.");
            rows = rows.Where(row => row.Status == status);
        }
        var result = await rows.OrderByDescending(row => row.Number).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        audit.Log(Guid.Empty, "seguranca.orcamento_listar");
        await db.SaveChangesAsync(ct);
        return new(result.Take(PageSize).Select(View).ToArray(), result.Count > PageSize);
    }

    public async Task<SecurityQuoteView> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, false, ct);
        var events = await Local(db.SecurityQuoteEvents).AsNoTracking().Where(item => item.QuoteId == id).OrderByDescending(item => item.Version)
            .Select(item => new SecurityQuoteStep(item.Status, item.Note, item.Author, item.Created)).ToArrayAsync(ct);
        var systems = await SelectedAsync(id, ct);
        audit.Log(id, "seguranca.orcamento_consultar");
        await db.SaveChangesAsync(ct);
        return new(View(row), row.Address, systems, events);
    }

    public async Task<SecurityQuoteChoices> ChoicesAsync(Guid? site, CancellationToken ct)
    {
        Require();
        var clients = from local in Local(db.ClientUnits).AsNoTracking() join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                      where local.Active && client.CompanyId == access.CompanyId
                      select new { local.Id, client.Name };
        var sites = from location in Local(db.SecuritySites).AsNoTracking() join client in clients on location.ClientUnitId equals client.Id
                    where location.Active && (!site.HasValue || location.Id == site)
                    select new { location.Id, location.Name, location.ClientUnitId };
        var systems = from system in Systems.AsNoTracking() join location in sites on system.SiteId equals location.Id
                      where system.Active
                      orderby system.Name, system.Kind, system.Id
                      select new SecurityQuoteChoice(system.Id, system.Name + " · " + system.Kind, system.SiteId);
        return new(await clients.OrderBy(row => row.Name).Select(row => new SecurityQuoteChoice(row.Id, row.Name, null)).ToArrayAsync(ct),
            await sites.OrderBy(row => row.Name).Select(row => new SecurityQuoteChoice(row.Id, row.Name, row.ClientUnitId)).ToArrayAsync(ct),
            await systems.ToArrayAsync(ct));
    }

    public Task<IReadOnlyList<SecurityOption>> TechniciansAsync(CancellationToken ct)
    {
        Require();
        return operations.TechniciansAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, SecurityQuoteInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var supplied = input.Equipment ?? [];
        if (supplied.Length > 50 || supplied.Contains(Guid.Empty) || supplied.Distinct().Count() != supplied.Length)
            throw new InvalidData("Selecione até 50 equipamentos distintos da unidade.");
        var services = CompanyService.Text(input.Services, "Serviços e itens", 2400);
        if (input.Operation == Guid.Empty || input.ValidUntil is { Year: < 1000 }
            || input.Total is decimal total && (total <= 0 || total > 999_999_999_999m || decimal.Round(total, 2) != total))
            throw new InvalidData("Confira a validade e o valor do orçamento.");
        var stamp = AccessService.Hash(JsonSerializer.Serialize(new { input.ClientUnitId, input.SiteId, Equipment = supplied.Order().ToArray(), services, input.ValidUntil, input.Total }));
        if (!id.HasValue)
        {
            var previous = await Quotes.AsNoTracking().SingleOrDefaultAsync(row => row.CreatedBy == access.User.Id && row.Operation == input.Operation, ct);
            if (previous is not null)
            {
                if (previous.CreateStamp != stamp) throw new ConcurrentEdit("Identificador já usado em outro orçamento.");
                return previous.Id;
            }
        }
        var quote = id.HasValue ? await FindAsync(id.Value, true, ct) : new SecurityQuote { CompanyId = access.CompanyId,
            BranchId = access.BranchId, CreatedBy = access.User.Id, Created = DateTimeOffset.UtcNow, Operation = input.Operation,
            CreateStamp = stamp, Status = Draft, ClientUnitId = input.ClientUnitId, SiteId = input.SiteId };
        if (id.HasValue)
        {
            CheckVersion(quote, input.Version);
            if (quote.Status != Draft) throw new InvalidData("Abra um rascunho para editar o orçamento.");
            if (input.ClientUnitId != quote.ClientUnitId || input.SiteId != quote.SiteId) throw new InvalidData("Mantenha o cliente e a unidade de origem ao editar.");
        }
        var location = await ActiveSiteAsync(quote, ct);
        var activeSystems = await ActiveSystemsAsync(quote.SiteId, supplied, ct);
        quote.Client = location.Client;
        quote.Site = location.Site.Name;
        quote.Address = location.Site.Address;
        quote.Reference = location.Site.Reference;
        quote.Services = services;
        quote.ValidUntil = input.ValidUntil;
        quote.Total = input.Total;
        if (id.HasValue) quote.Version++;
        else db.SecurityQuotes.Add(quote);
        await UpdateEquipmentAsync(quote, activeSystems, ct);
        AddHistory(quote, id.HasValue ? "Dados do rascunho atualizados." : "Rascunho criado.");
        audit.Log(quote.Id, id.HasValue ? "seguranca.orcamento_editar" : "seguranca.orcamento_criar");
        await db.SaveChangesAsync(ct);
        return quote.Id;
    }

    public async Task DecideAsync(Guid id, SecurityQuoteDecision input, CancellationToken ct)
    {
        await LockAsync(ct);
        var quote = await FindAsync(id, true, ct);
        CheckVersion(quote, input.Version);
        var allowed = (quote.Status, input.Status) switch
        {
            (Draft, Approved or Rejected or Cancelled) => true,
            (Approved, Cancelled) => true,
            (Rejected or Cancelled, Draft) => true,
            _ => false
        };
        if (!allowed) throw new InvalidData("A situação atual não permite essa decisão.");
        var note = CompanyService.Text(input.Note, "Registro da decisão", 400);
        if (input.Status == Approved) await RequireEligibleAsync(quote, ct);
        quote.Status = input.Status!;
        quote.Version++;
        AddHistory(quote, note);
        audit.Log(id, "seguranca.orcamento_decidir", detail: quote.Status);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SecurityQuoteConversionPreview> PreviewConversionAsync(Guid id, SecurityQuoteConversion input, CancellationToken ct)
    {
        Require();
        var quote = await FindAsync(id, false, ct);
        var hasEquipment = await ValidateConversionAsync(quote, input, ct);
        if (!hasEquipment && !(await work.ReadNewSecurityOrderEquipmentAsync(ct)).AllowsServicesWithoutEquipment)
            throw new InvalidData("Vincule um equipamento ao orçamento antes de gerar a ordem.");
        var technician = input.Technician is Guid person ? await db.Accounts.AsNoTracking().Where(row => row.Id == person)
            .Select(row => row.Name).SingleAsync(ct) : null;
        return new(View(quote), quote.Address, await SelectedAsync(id, ct), technician, input.Due);
    }

    public async Task<Guid> ConvertAsync(Guid id, SecurityQuoteConversion input, CancellationToken ct)
    {
        await LockAsync(ct);
        var quote = await FindAsync(id, true, ct);
        var stamp = AccessService.Hash(JsonSerializer.Serialize(new { input.Technician, input.Due }));
        if (quote.ConversionOperation == input.Operation && quote.OrderId is Guid repeated)
        {
            if (stamp != quote.ConversionStamp) throw new ConcurrentEdit("Identificador já usado com outro prazo ou responsável.");
            return repeated;
        }
        if (await Quotes.AnyAsync(row => row.ConversionOperation == input.Operation, ct))
            throw new ConcurrentEdit("Identificador de conversão já utilizado.");
        var hasEquipment = await ValidateConversionAsync(quote, input, ct);
        var code = Code(quote.Number);
        var order = await work.CreateAsync(new($"Orçamento {code} · {quote.Site}", quote.ClientUnitId, input.Technician, input.Due),
            ct, automaticClimate: false, securityQuoteWithoutEquipment: !hasEquipment);
        quote.OrderId = order;
        quote.ConversionOperation = input.Operation;
        quote.ConversionStamp = stamp;
        quote.Status = Converted;
        quote.Version++;
        AddHistory(quote, "Ordem de atendimento gerada.");
        audit.Log(id, "seguranca.orcamento_converter", detail: code);
        audit.Log(order, "seguranca.ordem_orcamento", detail: code);
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<(byte[] Bytes, string Name)> PdfAsync(Guid id, CancellationToken ct)
    {
        Require();
        var quote = await FindAsync(id, false, ct);
        var code = Code(quote.Number);
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var systems = await SelectedAsync(id, ct);
        audit.Log(id, "seguranca.orcamento_pdf");
        await db.SaveChangesAsync(ct);
        return (PdfReport.Create($"Orçamento técnico · {code}", [access.Unit.Company + " · " + access.Unit.Branch,
            $"Cliente: {quote.Client}", $"Unidade: {quote.Site}", $"Endereço: {quote.Address}", $"Situação: {quote.Status}",
            $"Validade: {quote.ValidUntil?.ToString("d", pt) ?? "A definir"}", $"Total: {quote.Total?.ToString("C", pt) ?? "A definir"}",
            $"Serviços e itens: {quote.Services}", .. systems.Select(item => $"Equipamento: {item.Name} · {item.Kind}")]), $"{code}.pdf");
    }

    internal static async Task<SecurityQuoteOrderOrigin?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct)
    {
        var quote = await db.SecurityQuotes.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id).Select(row => new { row.Id, row.Number, row.SiteId, row.Site, row.Address, row.Reference, row.Services }).SingleOrDefaultAsync(ct);
        if (quote is null) return null;
        var systems = await db.SecurityQuoteEquipment.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.QuoteId == quote.Id).OrderBy(row => row.Name).ThenBy(row => row.SystemId)
            .Select(row => new SecurityQuoteSystem(row.SystemId, row.Name, row.Kind)).ToArrayAsync(ct);
        return new(quote.Id, Code(quote.Number), quote.SiteId, quote.Site, quote.Address, quote.Reference, quote.Services, systems);
    }

    internal static Task<bool> HasOrderEquipmentAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        db.SecurityQuotes.AsNoTracking().AnyAsync(quote => quote.CompanyId == order.CompanyId && quote.BranchId == order.BranchId
            && quote.OrderId == order.Id && db.SecurityQuoteEquipment.Any(item => item.CompanyId == quote.CompanyId
                && item.BranchId == quote.BranchId && item.QuoteId == quote.Id), ct);

    private async Task<bool> ValidateConversionAsync(SecurityQuote quote, SecurityQuoteConversion input, CancellationToken ct)
    {
        CheckVersion(quote, input.Version);
        if (quote.Status != Approved) throw new InvalidData("Aprove o orçamento antes de gerar a ordem.");
        if (input.Operation == Guid.Empty || input.Due < Today || input.Due.Year >= 9999)
            throw new InvalidData("Informe um prazo de atendimento a partir de hoje.");
        var hasEquipment = await RequireEligibleAsync(quote, ct);
        await work.ValidateAssignmentAsync(input.Technician, ct);
        return hasEquipment;
    }

    private async Task<bool> RequireEligibleAsync(SecurityQuote quote, CancellationToken ct)
    {
        if (quote.Total is not > 0 || quote.ValidUntil is not DateOnly end || end < Today)
            throw new InvalidData("Informe valor e validade vigente no orçamento.");
        await ActiveSiteAsync(quote, ct);
        var equipment = await Equipment.AsNoTracking().Where(row => row.QuoteId == quote.Id).Select(row => row.SystemId).ToArrayAsync(ct);
        return (await ActiveSystemsAsync(quote.SiteId, equipment, ct)).Length > 0;
    }

    private async Task<SiteRow> ActiveSiteAsync(SecurityQuote quote, CancellationToken ct)
    {
        var site = await operations.SiteAsync(quote.SiteId, ct);
        if (site.Site.ClientUnitId != quote.ClientUnitId || !site.Site.Active
            || !await Local(db.ClientUnits).AnyAsync(row => row.Id == quote.ClientUnitId && row.Active, ct))
            throw new InvalidData("Escolha uma unidade ativa do cliente nesta filial.");
        return site;
    }

    private async Task<InstalledSecuritySystem[]> ActiveSystemsAsync(Guid site, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var systems = await Systems.AsNoTracking().Where(row => row.SiteId == site && row.Active && ids.Contains(row.Id)).ToArrayAsync(ct);
        if (systems.Length != ids.Length) throw new InvalidData("Escolha equipamentos ativos da unidade selecionada.");
        return systems;
    }

    private async Task UpdateEquipmentAsync(SecurityQuote quote, InstalledSecuritySystem[] systems, CancellationToken ct)
    {
        var existing = await Equipment.Where(row => row.QuoteId == quote.Id).ToDictionaryAsync(row => row.SystemId, ct);
        foreach (var system in systems)
        {
            if (!existing.Remove(system.Id, out var item))
            {
                item = new() { CompanyId = quote.CompanyId, BranchId = quote.BranchId, QuoteId = quote.Id, SiteId = quote.SiteId, SystemId = system.Id };
                db.SecurityQuoteEquipment.Add(item);
            }
            item.Name = system.Name;
            item.Kind = system.Kind;
        }
        db.SecurityQuoteEquipment.RemoveRange(existing.Values);
    }

    private Task<SecurityQuoteSystem[]> SelectedAsync(Guid id, CancellationToken ct) => Equipment.AsNoTracking().Where(item => item.QuoteId == id)
        .OrderBy(item => item.Name).ThenBy(item => item.SystemId).Select(item => new SecurityQuoteSystem(item.SystemId, item.Name, item.Kind)).ToArrayAsync(ct);

    private void AddHistory(SecurityQuote quote, string note) => db.SecurityQuoteEvents.Add(new() { CompanyId = quote.CompanyId, BranchId = quote.BranchId,
        QuoteId = quote.Id, Version = quote.Version, Created = DateTimeOffset.UtcNow, ActorId = access.User.Id, Author = access.User.Name, Status = quote.Status, Note = note });

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<SecurityQuote> FindAsync(Guid id, bool tracking, CancellationToken ct) => await (tracking ? Quotes : Quotes.AsNoTracking())
        .SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static void CheckVersion(SecurityQuote quote, int version)
    {
        if (quote.Version != version) throw new ConcurrentEdit();
    }

    private static string Code(ushort number) => RecordCode.Format(number, Prefix);
    private static SecurityQuoteRow View(SecurityQuote quote) => new(quote.Id, Code(quote.Number), quote.ClientUnitId, quote.SiteId, quote.Client,
        quote.Site, quote.Services, quote.ValidUntil, quote.Total, quote.Status, quote.Version, quote.OrderId);
}
