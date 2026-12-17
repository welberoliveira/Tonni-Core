using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherAssetInput(string Serial, Guid ClientUnitId, string? Site, string? Agent, string? Capacity,
    string? Manufacturer, DateOnly? InitialReview, string? QrReference, string? Notes, int Version = 0,
    string? FireClass = null, string? SealNumber = null);

public sealed record ExtinguisherAssetRow
{
    public Guid Id { get; init; }
    public required string Serial { get; init; }
    public required string Name { get; init; }
    public required string Site { get; init; }
    public Guid? ClientUnitId { get; init; }
    public string? Client { get; init; }
    public string? Agent { get; init; }
    public string? Capacity { get; init; }
    public string? FireClass { get; init; }
    public string? SealNumber { get; init; }
    public string? Manufacturer { get; init; }
    public DateOnly? InitialReview { get; init; }
    public DateOnly? NextReview { get; init; }
    public string? QrReference { get; init; }
    public string? Notes { get; init; }
    public bool Active { get; init; }
    public bool InWorkshop { get; init; }
    public int Version { get; init; }
    public string Situation => !Active ? "Arquivado" : InWorkshop ? "Na oficina" : "Ativo";
}

public sealed record ExtinguisherAssetVisit(Guid OrderId, ushort Sequence, string Client, string Site, DateOnly ReceivedOn, DateOnly? BatchedOn,
    DateOnly? ReleasedOn, string? Inspection, DateOnly? NextReview, string? Service, string? Seal)
{
    public string Number => RecordCode.Format(Sequence, RecordCode.OrderPrefix);
}

public sealed record ExtinguisherAssetDetails(ExtinguisherAssetRow Asset, IReadOnlyList<ExtinguisherAssetVisit> Visits);

public sealed class ExtinguisherAssets(TonniDb db, Access access, AccessService audit, CatalogService catalog, Product product)
{
    public const string Path = "/cadastros";
    public static IReadOnlyList<string> Agents { get; } = ["Pó ABC", "Pó BC", "CO₂", "Água pressurizada", "Espuma", "Outro"];

    private IQueryable<ExtinguisherAssetProfile> Profiles => db.ExtinguisherAssetProfiles.Where(row => row.CompanyId == access.CompanyId
        && row.BranchId == access.BranchId);

    private void Require()
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    public Task<ExtinguisherAssetRow[]> ListAsync(string? search, Guid? client, string? agent, bool archived, int page, int size, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = Rows().Where(row => row.Active != archived);
        if (term.Length > 0)
            rows = rows.Where(row => row.Serial.Contains(term) || row.Name.Contains(term) || row.Site.Contains(term)
                || row.Client != null && row.Client.Contains(term) || row.QrReference != null && row.QrReference.Contains(term)
                || row.SealNumber != null && row.SealNumber.Contains(term));
        if (client.HasValue) rows = rows.Where(row => row.ClientUnitId == client);
        if (!string.IsNullOrWhiteSpace(agent))
        {
            if (!Agents.Contains(agent)) throw new InvalidData("Selecione um agente cadastrado.");
            rows = rows.Where(row => row.Agent == agent);
        }
        size = Math.Clamp(size, 1, 100);
        return rows.OrderBy(row => row.Serial).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size).ToArrayAsync(ct);
    }

    public async Task<ExtinguisherAssetRow> FindAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<ExtinguisherAssetDetails> DetailsAsync(Guid id, CancellationToken ct)
    {
        var asset = await FindAsync(id, ct);
        var company = access.CompanyId;
        var branch = access.BranchId;
        var inspections = FromInspections(db, company, branch);
        var services = db.WorkshopServices.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.AssetId == id);
        var seals = db.WorkshopSeals.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.AssetId == id);
        var visits = await (from item in db.ExtinguisherReceiptItems.AsNoTracking()
                            join receipt in db.ExtinguisherReceipts.AsNoTracking() on item.OrderId equals receipt.OrderId
                            join order in db.Orders.AsNoTracking() on item.OrderId equals order.Id
                            join unit in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals unit.Id
                            join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                            where item.CompanyId == company && item.BranchId == branch && item.AssetId == id
                                && receipt.CompanyId == company && receipt.BranchId == branch && order.CompanyId == company && order.BranchId == branch
                                && (access.Unit.Administrator || order.AssignedId == access.User.Id)
                            orderby receipt.ReceivedOn descending, order.SequenceNumber descending
                            select new ExtinguisherAssetVisit(order.Id, order.SequenceNumber, client.Name, receipt.Site, receipt.ReceivedOn,
                                receipt.BatchedOn, receipt.ReleasedOn,
                                inspections.Where(row => row.AssetId == id && row.OrderId == order.Id).OrderByDescending(row => row.ResultVersion)
                                    .Select(row => row.Result).FirstOrDefault(),
                                inspections.Where(row => row.AssetId == id && row.OrderId == order.Id).OrderByDescending(row => row.ResultVersion)
                                    .Select(row => row.NextReview).FirstOrDefault(),
                                services.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.PerformedOn)
                                    .Select(row => row.Kind).FirstOrDefault(),
                                seals.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.RegisteredOn)
                                    .Select(row => row.AppliedNumber ?? row.Number).FirstOrDefault())).Take(25).ToArrayAsync(ct);
        return new(asset, visits);
    }

    public async Task<Guid> SaveAsync(Guid? id, ExtinguisherAssetInput input, CancellationToken ct)
    {
        Require();
        var serial = CompanyService.Text(input.Serial, "Número de série ou chassi", 150).ToUpperInvariant();
        var site = CompanyService.Text(input.Site, "Local de instalação", 300);
        var agent = CompanyService.Text(input.Agent, "Agente", 40);
        var capacity = CompanyService.Text(input.Capacity, "Capacidade", 50);
        var fireClass = CompanyService.Text(input.FireClass, "Classe de fogo", 60, false);
        var sealNumber = CompanyService.Text(input.SealNumber, "Número do lacre", 60, false);
        var manufacturer = CompanyService.Text(input.Manufacturer, "Fabricante", 100, false);
        var reference = CompanyService.Text(input.QrReference, "Referência QR", 100, false);
        var notes = CompanyService.Text(input.Notes, "Ficha técnica", 3000, false);
        if (serial.Any(char.IsControl) || reference.Any(char.IsControl))
            throw new InvalidData("Use apenas uma linha no número de série e na referência QR.");
        if (fireClass.Any(char.IsControl) || sealNumber.Any(char.IsControl))
            throw new InvalidData("Use apenas uma linha na classe de fogo e no número do lacre.");
        if (!Agents.Contains(agent)) throw new InvalidData("Selecione o agente do extintor.");
        if (input.InitialReview is { Year: < 1000 }) throw new InvalidData("Informe uma data de revisão válida.");

        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        if (!await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, input.ClientUnitId, ct))
            throw new InvalidData("Selecione um cliente ativo desta filial.");
        if (reference.Length != 0 && await Profiles.AnyAsync(row => row.QrReference == reference && row.Id != id, ct))
            throw new ConcurrentEdit("A referência QR já está em uso nesta filial.");
        var description = $"{agent} · {capacity}";
        ExtinguisherAssetProfile? profile = null;
        if (id is Guid existing)
        {
            var item = await catalog.GetAsync(existing, ct);
            if (item.Code != serial) throw new InvalidData("Mantenha o número de série cadastrado.");
            profile = await Profiles.SingleOrDefaultAsync(row => row.Id == existing, ct);
            if (profile is not null && profile.ClientUnitId != input.ClientUnitId)
            {
                access.RequireAdmin();
                if (await HasScheduleAsync(db, access.CompanyId, access.BranchId, existing, ct))
                    throw new InvalidData("Encerre as recargas programadas e os compromissos em aberto antes de trocar o cliente.");
            }
            if ((profile?.ClientUnitId != input.ClientUnitId || item.Detail != site)
                && await DbScope.WorkshopCustodyAsync(db, access.CompanyId, access.BranchId, existing, ct))
                throw new InvalidData("Registre a entrega antes de alterar o vínculo ou o local do extintor na oficina.");
            await catalog.EditAsync(existing, new(description, site, null, null, input.Version), ct);
        }
        else
        {
            if (await db.Catalog.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Code == serial, ct))
                throw new ConcurrentEdit("O número de série já está cadastrado nesta filial.");
            id = await catalog.CreateAsync(new(serial, description, site, null, null), ct);
        }
        if (profile is null)
        {
            profile = new ExtinguisherAssetProfile { Id = id.Value, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.ExtinguisherAssetProfiles.Add(profile);
        }
        profile.ClientUnitId = input.ClientUnitId;
        profile.Agent = agent;
        profile.Capacity = capacity;
        if (input.FireClass is not null) profile.FireClass = EmptyToNull(fireClass);
        if (input.SealNumber is not null) profile.SealNumber = EmptyToNull(sealNumber);
        profile.Manufacturer = EmptyToNull(manufacturer);
        profile.InitialReview = input.InitialReview;
        profile.QrReference = EmptyToNull(reference);
        profile.Notes = EmptyToNull(notes);
        audit.Log(id.Value, "oficina.ficha_extintor_salvar");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return id.Value;
    }

    public Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require();
        return catalog.SetActiveAsync(id, active, version, ct);
    }

    internal static Task<bool> HasScheduleAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct) =>
        (from appointment in db.ExtinguisherAppointments
         join order in db.Orders on appointment.OrderId equals order.Id into orders
         from order in orders.DefaultIfEmpty()
         where appointment.CompanyId == company && appointment.BranchId == branch && appointment.AssetId == id && appointment.Cancelled == null
             && (order == null || order.Closed == null && !order.Archived
                 && !db.ExtinguisherReceipts.Any(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order.Id && row.ReleasedOn != null))
         select appointment.AssetId).Concat(db.ExtinguisherRechargePlans.Where(row => row.CompanyId == company && row.BranchId == branch
         && row.AssetId == id && row.Active).Select(row => (Guid?)row.AssetId)).AnyAsync(ct);

    internal static Task<bool> ConflictsWithClientAsync(TonniDb db, Guid company, Guid branch, Guid asset, Guid client, CancellationToken ct) =>
        db.ExtinguisherAssetProfiles.AnyAsync(row => row.CompanyId == company && row.BranchId == branch && row.Id == asset && row.ClientUnitId != client, ct);

    private IQueryable<ExtinguisherAssetRow> Rows() => Rows(access.Unit);

    internal IQueryable<ExtinguisherAssetRow> Rows(AllowedUnit scope)
    {
        var company = scope.CompanyId;
        var branch = scope.BranchId;
        var profilesInBranch = db.ExtinguisherAssetProfiles.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);
        var inspections = FromInspections(db, company, branch);
        var clients = from unit in db.ClientUnits.AsNoTracking()
                      join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                      where unit.CompanyId == company && unit.BranchId == branch
                      select new { unit.Id, client.Name };
        return from item in db.Catalog.AsNoTracking()
               where item.CompanyId == company && item.BranchId == branch
               join profile in profilesInBranch on item.Id equals profile.Id into profiles
               from profile in profiles.DefaultIfEmpty()
               join client in clients on (Guid?)profile!.ClientUnitId equals (Guid?)client.Id into names
               from client in names.DefaultIfEmpty()
               select new ExtinguisherAssetRow
               {
                   Id = item.Id, Serial = item.Code, Name = item.Name, Site = item.Detail, Active = item.Active, Version = item.Version,
                   ClientUnitId = profile == null ? null : profile.ClientUnitId, Client = client == null ? null : client.Name,
                   Agent = profile == null ? null : profile.Agent, Capacity = profile == null ? null : profile.Capacity,
                   FireClass = profile == null ? null : profile.FireClass, SealNumber = profile == null ? null : profile.SealNumber,
                   Manufacturer = profile == null ? null : profile.Manufacturer, InitialReview = profile == null ? null : profile.InitialReview,
                   QrReference = profile == null ? null : profile.QrReference, Notes = profile == null ? null : profile.Notes,
                   NextReview = inspections.Any(row => row.AssetId == item.Id && (profile == null || row.ClientUnit == profile.ClientUnitId))
                       ? inspections.Where(row => row.AssetId == item.Id && (profile == null || row.ClientUnit == profile.ClientUnitId))
                           .OrderByDescending(row => row.Recorded).ThenByDescending(row => row.OrderSequence).ThenByDescending(row => row.ResultVersion)
                           .Select(row => row.NextReview).FirstOrDefault()
                       : profile == null ? null : profile.InitialReview,
                   InWorkshop = db.ExtinguisherReceiptItems.Any(r => r.CompanyId == company && r.BranchId == branch && r.AssetId == item.Id
                       && db.ExtinguisherReceipts.Any(receipt => receipt.CompanyId == company && receipt.BranchId == branch
                           && receipt.OrderId == r.OrderId && receipt.ReleasedOn == null))
               };
    }

    internal sealed record AssetInspection
    {
        public Guid AssetId { get; init; }
        public Guid OrderId { get; init; }
        public Guid ClientUnit { get; init; }
        public ushort OrderSequence { get; init; }
        public int ResultVersion { get; init; }
        public DateTimeOffset Recorded { get; init; }
        public DateOnly? NextReview { get; init; }
        public required string Result { get; init; }
    }

    internal static IQueryable<AssetInspection> FromInspections(TonniDb db, Guid company, Guid branch) =>
        from row in db.ExtinguisherInspections.AsNoTracking()
        join entry in db.WorkEvents.AsNoTracking() on row.EventId equals entry.Id
        join order in db.Orders.AsNoTracking() on row.OrderId equals order.Id
        where row.CompanyId == company && row.BranchId == branch && entry.CompanyId == company && entry.BranchId == branch && !entry.Held
            && order.CompanyId == company && order.BranchId == branch
        select new AssetInspection { AssetId = row.AssetId, OrderId = row.OrderId, ClientUnit = order.ClientUnitId, OrderSequence = order.SequenceNumber,
            ResultVersion = entry.ResultVersion, Recorded = entry.Created, NextReview = row.NextReview, Result = row.Result };

    private static string? EmptyToNull(string value) => value.Length == 0 ? null : value;
}
