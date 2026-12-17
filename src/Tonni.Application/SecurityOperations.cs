using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecuritySiteInput(Guid ClientUnitId, string Name, string? Address, string? Reference, string? Contact, string? BusinessHours,
    int Version = 0, SecuritySiteAddress? AddressDetails = null);
public sealed record SecuritySystemInput(Guid SiteId, string Name, string Kind, int? Points, string? Technology, string? Connection,
    DateOnly? WarrantyUntil, string? MonitoringReference, int Version = 0);
public sealed record OccurrenceInput(Guid SiteId, Guid? SystemId, string Category, string Priority, DateTimeOffset? Occurred, string? Description,
    int Version = 0, Guid? AssetId = null);
public sealed record TriageInput(Guid Technician, string Priority, DateTimeOffset Due, bool CreateOrder, string? Note, int Version);
public sealed record MonitoringInput(string Reference, string Protocol, string Environment, string Category, string Priority, DateTimeOffset? Occurred, string? Description);
public sealed record MonitoringResult(Guid OccurrenceId, bool Repeated);
public sealed record SiteRow
{
    public required SecuritySite Site { get; init; }
    public required string Client { get; init; }
    public int Systems { get; init; }
}
public sealed record SystemRow
{
    public required InstalledSecuritySystem System { get; init; }
    public required string Site { get; init; }
}
public sealed record OccurrenceRow
{
    public required SecurityOccurrence Occurrence { get; init; }
    public required string Site { get; init; }
    public string? System { get; init; }
    public string? Technician { get; init; }
    public string? Asset { get; init; }
    public string? AssetSerial { get; init; }
    public bool Reopened { get; init; }
    public bool RequiresNewOrder { get; init; }
}
public sealed record OccurrenceHistoryRow(DateTimeOffset Created, string Action, string Note, string? Author,
    Guid? PreviousOrderId, DateTimeOffset? PreviousResolution, DateTimeOffset? PreviousDeadline);
public sealed record SecurityOption(Guid Id, string Name, Guid? ParentId = null);
public sealed record MonitoringSource(string Reference, string Name);

public sealed class SecurityOperations(TonniDb db, Access access, AccessService audit, WorkService work, Product product)
{
    internal const string ReopenedAction = "Ocorrência reaberta";
    public static IReadOnlyList<string> Kinds { get; } = ["CFTV", "Alarme", "Cerca elétrica", "Controle de acesso", "Interfonia", "Portão", "Outro"];
    public static IReadOnlyList<string> Connections { get; } = ["IP", "Rede móvel", "Analógica", "Nuvem"];
    public static IReadOnlyList<string> Categories { get; } = ["Alarme", "Falha de imagem", "Acesso", "Incidente de instalação"];
    public static IReadOnlyList<string> Priorities { get; } = ["Normal", "Alta", "Crítica"];
    public static IReadOnlyList<string> States { get; } = ["Aberta", "Triagem", "Em atendimento", "Resolvida"];
    public static IReadOnlyList<string> Environments { get; } = ["Demonstração", "Homologação"];

    public void Require(bool admin = false)
    {
        if (product.Slug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (admin) access.RequireAdmin();
    }

    private IQueryable<SecuritySite> Sites => db.SecuritySites.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<InstalledSecuritySystem> Systems => db.SecuritySystems.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<SecurityOccurrence> Occurrences => db.SecurityOccurrences.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
        && (access.Unit.Administrator || row.AssigneeId == access.User.Id));
    private IQueryable<SecurityOccurrenceReopening> Reopenings => db.SecurityReopenings
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<IReadOnlyList<SiteRow>> SitesAsync(string? search, bool archived, int offset, int count, CancellationToken ct)
    {
        Require();
        var query = SiteRows().Where(item => item.Site.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(item => item.Site.Name.Contains(term) || item.Client.Contains(term) || item.Site.Address.Contains(term));
        }
        return await query.OrderBy(item => item.Site.Name).ThenBy(item => item.Site.Id).Skip(offset).Take(count).ToListAsync(ct);
    }

    public async Task<SiteRow> SiteAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await SiteRows().SingleOrDefaultAsync(item => item.Site.Id == id, ct) ?? throw new MissingRecord();
    }

    private IQueryable<SiteRow> SiteRows() => from site in Sites.AsNoTracking()
        join local in db.ClientUnits on site.ClientUnitId equals local.Id
        join client in db.Clients on local.ClientId equals client.Id
        select new SiteRow { Site = site, Client = client.Name, Systems = Systems.Count(system => system.Active && system.SiteId == site.Id) };

    public async Task<IReadOnlyList<SecurityOption>> SiteOptionsAsync(CancellationToken ct, bool includeArchived = false)
    {
        Require();
        return await SiteRows().Where(item => includeArchived || item.Site.Active).OrderBy(item => item.Site.Name)
            .Select(item => new SecurityOption(item.Site.Id, item.Site.Name + " · " + item.Client, item.Site.ClientUnitId)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SiteRow>> ActiveAssetSitesAsync(Guid? client, CancellationToken ct)
    {
        Require();
        var sites = SiteRows().Where(item => item.Site.Active);
        if (client is Guid customer) sites = sites.Where(item => item.Site.ClientUnitId == customer);
        return await sites.OrderBy(item => item.Site.Name).ThenBy(item => item.Site.Id).ToListAsync(ct);
    }

    public async Task<Guid> SaveSiteAsync(Guid? id, SecuritySiteInput input, CancellationToken ct, bool copiedFromClient = false)
    {
        Require();
        await LockAsync(ct);
        var row = id.HasValue ? await FindSiteAsync(id.Value, ct) : new SecuritySite { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue) Check(row.Version, input.Version, row.Active);
        if (id is null)
        {
            if (!await DbScope.ActiveClientAsync(db, row.CompanyId, row.BranchId, input.ClientUnitId, ct))
                throw new InvalidData("Escolha um cliente ativo nesta filial.");
            row.ClientUnitId = input.ClientUnitId;
        }
        else if (input.ClientUnitId != row.ClientUnitId) throw new InvalidData("O cliente da unidade é definido no cadastro.");
        row.Name = CompanyService.Text(input.Name, "Nome da unidade", 150);
        var structured = input.AddressDetails is { } supplied ? SecuritySiteLocations.Normalize(supplied, copiedFromClient) : null;
        if (structured is not null)
        {
            row.Address = CompanyService.Text(SecuritySiteLocations.Format(structured), "Endereço local", 250);
            row.AddressDetailsJson = JsonSerializer.Serialize(structured);
        }
        else
        {
            var address = CompanyService.Text(input.Address, "Endereço local", 250);
            if (input.AddressDetails is not null || address != row.Address) row.AddressDetailsJson = null;
            row.Address = address;
        }
        row.Reference = CompanyService.Text(input.Reference, "Referência", 250, false);
        row.Contact = CompanyService.Text(input.Contact, "Contato local", 150, false);
        row.BusinessHours = CompanyService.Text(input.BusinessHours, "Horário de atendimento", 160, false);
        if (id.HasValue) row.Version++;
        else db.SecuritySites.Add(row);
        audit.Log(row.Id, id.HasValue ? "seguranca.unidade_editar" : "seguranca.unidade_criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetSiteActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindSiteAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active && !await DbScope.ActiveClientAsync(db, row.CompanyId, row.BranchId, row.ClientUnitId, ct))
            throw new InvalidData("Restaure o cliente antes de restaurar esta unidade.");
        if (!active && (await DbScope.ActiveSecuritySystemsAsync(db, row.CompanyId, row.BranchId, id, ct)
            || await DbScope.OpenSecurityOccurrencesAsync(db, row.CompanyId, row.BranchId, id, false, ct)))
            throw new InvalidData("Resolva as ocorrências e arquive os sistemas da unidade antes de arquivá-la.");
        if (!active && await DbScope.ActiveSecurityScheduleAsync(db, row.CompanyId, row.BranchId, id, false, ct))
            throw new InvalidData("Finalize as visitas e arquive os planos ativos antes de arquivar a unidade.");
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "seguranca.unidade_restaurar" : "seguranca.unidade_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SystemRow>> SystemsAsync(string? search, Guid? site, bool archived, int offset, int count, CancellationToken ct)
    {
        Require();
        var query = SystemRows().Where(item => item.System.Active != archived);
        if (site.HasValue) query = query.Where(item => item.System.SiteId == site);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(item => item.System.Name.Contains(term) || item.System.Kind.Contains(term) || item.Site.Contains(term));
        }
        return await query.OrderBy(item => item.System.Name).ThenBy(item => item.System.Id).Skip(offset).Take(count).ToListAsync(ct);
    }

    private IQueryable<SystemRow> SystemRows() => from system in Systems.AsNoTracking()
        join site in Sites on system.SiteId equals site.Id select new SystemRow { System = system, Site = site.Name };

    public async Task<SystemRow> SystemAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await SystemRows().SingleOrDefaultAsync(item => item.System.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<SecurityOption>> SystemOptionsAsync(CancellationToken ct, bool includeArchived = false, Guid? client = null)
    {
        Require();
        var systems = SystemRows().Where(item => includeArchived || item.System.Active);
        if (client is Guid customer)
            systems = systems.Where(item => Sites.Any(site => site.Id == item.System.SiteId && site.Active && site.ClientUnitId == customer));
        return await systems.OrderBy(item => item.System.Name)
            .Select(item => new SecurityOption(item.System.Id, item.System.Name + " · " + item.Site, item.System.SiteId)).ToListAsync(ct);
    }

    public async Task<Guid> SaveSystemAsync(Guid? id, SecuritySystemInput input, CancellationToken ct, Guid? expectedClient = null)
    {
        Require();
        await LockAsync(ct);
        var site = await FindSiteAsync(input.SiteId, ct);
        if (expectedClient.HasValue && site.ClientUnitId != expectedClient)
            throw new InvalidData("Escolha uma unidade monitorada deste cliente.");
        if (!await DbScope.ActiveSecurityRecordAsync(db, site.CompanyId, site.BranchId, site.Id, false, ct))
            throw new InvalidData("Escolha uma unidade monitorada ativa.");
        var row = id.HasValue ? await FindSystemAsync(id.Value, ct) : new InstalledSecuritySystem { CompanyId = access.CompanyId, BranchId = access.BranchId, SiteId = site.Id };
        if (id.HasValue) Check(row.Version, input.Version, row.Active);
        if (site.Id != row.SiteId) throw new InvalidData("A unidade do sistema é definida no cadastro.");
        if (input.Points is < 1 or > 100000) throw new InvalidData("Informe de 1 a 100.000 pontos.");
        row.Name = CompanyService.Text(input.Name, "Identificação do sistema", 150);
        row.Kind = Choose(input.Kind, Kinds, "tipo de sistema");
        row.Points = input.Points;
        row.Technology = CompanyService.Text(input.Technology, "Tecnologia", 120, false);
        row.Connection = string.IsNullOrWhiteSpace(input.Connection) ? "" : Choose(input.Connection, Connections, "conexão");
        row.WarrantyUntil = input.WarrantyUntil;
        var reference = NormalizeReference(input.MonitoringReference, "Referência da central", false);
        row.MonitoringReference = reference.Length == 0 ? null : reference;
        if (id.HasValue) row.Version++;
        else db.SecuritySystems.Add(row);
        audit.Log(row.Id, id.HasValue ? "seguranca.sistema_editar" : "seguranca.sistema_criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetSystemActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindSystemAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active && !await DbScope.ActiveSecurityRecordAsync(db, row.CompanyId, row.BranchId, row.SiteId, false, ct))
            throw new InvalidData("Restaure a unidade antes de restaurar o sistema.");
        if (!active && await DbScope.OpenSecurityOccurrencesAsync(db, row.CompanyId, row.BranchId, id, true, ct))
            throw new InvalidData("Resolva as ocorrências do sistema antes de arquivá-lo.");
        if (!active && await DbScope.ActiveSecurityScheduleAsync(db, row.CompanyId, row.BranchId, id, true, ct))
            throw new InvalidData("Finalize as visitas e arquive os planos ativos antes de arquivar o sistema.");
        if (!active && await db.SecurityAssets.AnyAsync(asset => asset.CompanyId == row.CompanyId && asset.BranchId == row.BranchId
            && asset.SystemId == id && asset.Active, ct))
            throw new InvalidData("Arquive os equipamentos ativos antes de arquivar o sistema.");
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "seguranca.sistema_restaurar" : "seguranca.sistema_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<OccurrenceRow>> OccurrencesAsync(string? search, string? state, Guid? site, bool central, int offset, int count, CancellationToken ct)
    {
        Require(admin: central);
        var query = OccurrenceRows();
        if (central) query = query.Where(row => row.Occurrence.ExternalSource != null);
        if (!string.IsNullOrWhiteSpace(state))
        {
            Choose(state, States, "situação");
            query = query.Where(row => row.Occurrence.Status == state);
        }
        if (site.HasValue) query = query.Where(row => row.Occurrence.SiteId == site);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var sequence = RecordCode.Parse(term, "OC").GetValueOrDefault();
            query = query.Where(row => row.Occurrence.SequenceNumber == sequence || row.Site.Contains(term) || row.Occurrence.Category.Contains(term)
                || (row.Occurrence.ExternalProtocol != null && row.Occurrence.ExternalProtocol.Contains(term)));
        }
        return await query.OrderByDescending(row => row.Occurrence.Occurred).ThenByDescending(row => row.Occurrence.SequenceNumber)
            .Skip(offset).Take(count).ToListAsync(ct);
    }

    public async Task<OccurrenceRow> OccurrenceAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await OccurrenceRows().SingleOrDefaultAsync(item => item.Occurrence.Id == id, ct) ?? throw new MissingRecord();
    }

    private IQueryable<OccurrenceRow> OccurrenceRows() => from row in Occurrences.AsNoTracking()
        join site in Sites on row.SiteId equals site.Id
        join system in Systems on row.SystemId equals system.Id into installation
        from system in installation.DefaultIfEmpty()
        join asset in db.SecurityAssets.AsNoTracking() on row.AssetId equals asset.Id into equipment
        from asset in equipment.DefaultIfEmpty()
        join person in db.Accounts on row.AssigneeId equals person.Id into assigned
        from person in assigned.DefaultIfEmpty()
        select new OccurrenceRow { Occurrence = row, Site = site.Name, System = system == null ? null : system.Name, Technician = person == null ? null : person.Name,
            Asset = asset == null ? null : asset.Name, AssetSerial = asset == null ? null : asset.Serial,
            Reopened = Reopenings.Any(item => item.OccurrenceId == row.Id),
            RequiresNewOrder = row.OrderId == null && Reopenings.Any(item => item.OccurrenceId == row.Id && item.OrderId != null) };

    public async Task<IReadOnlyList<OccurrenceHistoryRow>> HistoryAsync(Guid id, CancellationToken ct)
    {
        Require();
        if (!await Occurrences.AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var visibleOrders = db.Orders.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && (access.Unit.Administrator || row.AssignedId == access.User.Id));
        return await (from action in db.SecurityActions.AsNoTracking()
                      where action.CompanyId == access.CompanyId && action.BranchId == access.BranchId && action.OccurrenceId == id
                      join person in db.Accounts on action.ActorId equals person.Id into actors
                      from person in actors.DefaultIfEmpty()
                      join reopening in Reopenings.AsNoTracking()
                          on new { action.OccurrenceId, action.OccurrenceVersion } equals new { reopening.OccurrenceId, reopening.OccurrenceVersion } into cycles
                      from reopening in cycles.DefaultIfEmpty()
                      join order in visibleOrders on reopening.OrderId equals order.Id into orders
                      from order in orders.DefaultIfEmpty()
                      orderby action.OccurrenceVersion
                      select new OccurrenceHistoryRow(action.Created, action.Action, action.Note, person == null ? null : person.Name,
                          order == null ? null : order.Id, reopening == null ? null : reopening.Resolved, reopening == null ? null : reopening.Due))
                      .ToListAsync(ct);
    }

    public async Task<Guid> SaveOccurrenceAsync(Guid? id, OccurrenceInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = id.HasValue ? await FindOccurrenceAsync(id.Value, ct) : NewOccurrence();
        if (id.HasValue) Check(row.Version, input.Version, row.Resolved == null);
        var preservesOrigin = row.OrderId.HasValue || (id.HasValue && await Reopenings.AnyAsync(item => item.OccurrenceId == row.Id, ct));
        var assetId = preservesOrigin ? input.AssetId ?? row.AssetId : input.AssetId;
        if (preservesOrigin && row.AssetId != assetId) throw new InvalidData("Mantenha o equipamento do atendimento original.");
        if (id.HasValue && (row.ExternalSource is not null || preservesOrigin)
            && (row.SiteId != input.SiteId || row.SystemId != input.SystemId)) throw new InvalidData("A unidade e o sistema já estão vinculados ao atendimento.");
        var site = await FindSiteAsync(input.SiteId, ct);
        if (!await DbScope.ActiveSecurityRecordAsync(db, site.CompanyId, site.BranchId, site.Id, false, ct))
            throw new InvalidData("Escolha uma unidade monitorada ativa.");
        if (input.SystemId.HasValue)
        {
            var system = await FindSystemAsync(input.SystemId.Value, ct);
            if (system.SiteId != site.Id || !await DbScope.ActiveSecurityRecordAsync(db, system.CompanyId, system.BranchId, system.Id, true, ct))
                throw new InvalidData("Escolha um sistema ativo da unidade selecionada.");
        }
        row.SiteId = site.Id;
        row.SystemId = input.SystemId;
        row.AssetId = (await SecurityAssets.ResolveAsync(db, access, site.Id, input.SystemId, assetId, assetId != row.AssetId, ct))?.Id;
        SetOccurrenceFields(row, input.Category, input.Priority, input.Occurred ?? row.Occurred, input.Description);
        if (id.HasValue) row.Version++;
        else db.SecurityOccurrences.Add(row);
        Note(row, id.HasValue ? "Dados atualizados" : "Ocorrência aberta", "", id.HasValue ? "editar" : "criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task<Guid?> TriageAsync(Guid id, TriageInput input, CancellationToken ct)
    {
        Require(admin: true);
        await LockAsync(ct);
        var row = await FindOccurrenceAsync(id, ct);
        Check(row.Version, input.Version, row.Resolved == null);
        if (input.Due < row.Occurred || input.Due.Year is < 2000 or > 2100) throw new InvalidData("Informe um prazo a partir da data da ocorrência.");
        var assignee = await db.Memberships.AnyAsync(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId
            && item.AccountId == input.Technician && item.Active && db.Accounts.Any(person => person.Id == item.AccountId && person.Active), ct);
        if (assignee)
        {
            var grant = await db.Memberships.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId && item.AccountId == input.Technician)
                .Select(item => item.Permissions).SingleAsync(ct);
            assignee = grant.Contains(Permission.Operations);
        }
        if (!assignee) throw new InvalidData("Escolha um responsável habilitado para esta filial.");
        var site = await FindSiteAsync(row.SiteId, ct);
        var note = CompanyService.Text(input.Note, "Resumo do encaminhamento", 2000, false);
        row.Priority = Choose(input.Priority, Priorities, "prioridade");
        row.Due = input.Due;
        row.AssigneeId = input.Technician;
        var dueDate = DateOnly.FromDateTime(input.Due.ToOffset(TimeSpan.FromHours(-3)).DateTime);
        if (row.OrderId is Guid orderId)
        {
            var linked = await work.GetAsync(orderId, false, ct);
            await work.EditAsync(orderId, new EditWork(linked.Order.Title, linked.Order.ClientUnitId, input.Technician, dueDate, linked.Order.Version), ct, throughTriage: true);
        }
        else if (input.CreateOrder) row.OrderId = await OpenOrderAsync(row, site, dueDate, ct);
        row.Status = row.OrderId.HasValue ? "Em atendimento" : "Triagem";
        row.Version++;
        Note(row, "Ocorrência encaminhada", note, "encaminhar");
        await db.SaveChangesAsync(ct);
        return row.OrderId;
    }

    public async Task ResolveAsync(Guid id, int version, string? note, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindOccurrenceAsync(id, ct);
        Check(row.Version, version, row.Resolved == null);
        if (row.OrderId is Guid orderId && (await work.GetAsync(orderId, false, ct)).Order.Closed is null)
            throw new InvalidData("Conclua a ordem vinculada antes de resolver a ocorrência.");
        if (row.OrderId == null && await Reopenings.AnyAsync(item => item.OccurrenceId == id && item.OrderId != null, ct))
            throw new InvalidData("Abra e conclua a ordem do novo atendimento antes de resolver a ocorrência.");
        var description = CompanyService.Text(note, "Resumo da resolução", 2000);
        row.Status = "Resolvida";
        row.Resolved = DateTimeOffset.UtcNow;
        row.Version++;
        Note(row, "Ocorrência resolvida", description, "resolver");
        await db.SaveChangesAsync(ct);
    }

    public async Task ReopenAsync(Guid id, int version, string? note, CancellationToken ct)
    {
        Require(admin: true);
        await LockAsync(ct);
        var row = await FindOccurrenceAsync(id, ct);
        var reason = CompanyService.Text(note, "Motivo da reabertura", 2000);
        if (row.Version != version)
        {
            if (version > 0 && version < row.Version)
            {
                var priorNote = await db.SecurityActions.Where(item => item.CompanyId == row.CompanyId && item.BranchId == row.BranchId &&
                    item.OccurrenceId == id && item.OccurrenceVersion == version + 1 && item.Action == ReopenedAction && item.ActorId == access.User.Id)
                    .Select(item => item.Note).SingleOrDefaultAsync(ct);
                if (string.Equals(priorNote, reason, StringComparison.Ordinal)) return;
            }
            throw new ConcurrentEdit();
        }
        if (row.Resolved is not { } resolved) throw new InvalidData("Selecione uma ocorrência resolvida para reabrir.");
        if (!await DbScope.ActiveSecurityRecordAsync(db, row.CompanyId, row.BranchId, row.SiteId, false, ct) ||
            row.SystemId is Guid system && !await DbScope.ActiveSecurityRecordAsync(db, row.CompanyId, row.BranchId, system, true, ct))
            throw new InvalidData("Restaure a unidade e o sistema vinculados antes de reabrir a ocorrência.");

        var now = DateTimeOffset.UtcNow;
        row.Version++;
        db.SecurityReopenings.Add(new SecurityOccurrenceReopening
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, OccurrenceId = row.Id, OccurrenceVersion = row.Version,
            OrderId = row.OrderId, AssigneeId = row.AssigneeId, Due = row.Due, Resolved = resolved, Reopened = now
        });
        row.OrderId = null;
        row.Due = null;
        row.Resolved = null;
        row.Status = "Aberta";
        Note(row, ReopenedAction, reason, "reabrir", now);
        await db.SaveChangesAsync(ct);
    }

    public async Task<MonitoringResult> ReceiveAsync(MonitoringInput input, CancellationToken ct)
    {
        Require(admin: true);
        await LockAsync(ct);
        var source = NormalizeReference(input.Reference, "Referência da central");
        var protocol = NormalizeReference(input.Protocol, "Protocolo");
        var environment = Choose(input.Environment, Environments, "ambiente");
        var existing = await DbScope.SecurityReceiptAsync(db, access.CompanyId, access.BranchId, source, environment, protocol, ct);
        if (existing.HasValue) return new MonitoringResult(existing.Value, true);
        var origin = await DbScope.FindMonitoringOriginAsync(db, access.CompanyId, access.BranchId, source, ct)
            ?? throw new InvalidData("A central precisa estar vinculada a um sistema ativo nesta filial.");
        if (!await DbScope.ActiveSecurityRecordAsync(db, access.CompanyId, access.BranchId, origin.Site, false, ct))
            throw new InvalidData("A unidade da central está arquivada.");
        var row = NewOccurrence();
        row.SiteId = origin.Site;
        row.SystemId = origin.System;
        row.ExternalSource = source;
        row.ExternalProtocol = protocol;
        row.SourceEnvironment = environment;
        SetOccurrenceFields(row, input.Category, input.Priority, input.Occurred ?? row.Occurred, input.Description);
        db.SecurityOccurrences.Add(row);
        Note(row, "Recebida da central", environment + " · " + protocol, "central_receber");
        await db.SaveChangesAsync(ct);
        return new MonitoringResult(row.Id, false);
    }

    public async Task<IReadOnlyList<MonitoringSource>> MonitoringSourcesAsync(CancellationToken ct)
    {
        Require(admin: true);
        return await SystemRows().Where(item => item.System.Active && item.System.MonitoringReference != null)
            .OrderBy(item => item.System.Name).Select(item => new MonitoringSource(item.System.MonitoringReference!, item.System.Name + " · " + item.Site)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SecurityOption>> TechniciansAsync(CancellationToken ct)
    {
        Require(admin: true);
        var team = await (from grant in db.Memberships
                          join person in db.Accounts on grant.AccountId equals person.Id
                          where grant.CompanyId == access.CompanyId && grant.BranchId == access.BranchId && grant.Active && person.Active
                          orderby person.Name
                          select new { person.Id, person.Name, grant.Permissions }).ToListAsync(ct);
        return team.Where(person => person.Permissions.Contains(Permission.Operations)).Select(person => new SecurityOption(person.Id, person.Name)).ToArray();
    }

    private async Task<Guid> OpenOrderAsync(SecurityOccurrence row, SecuritySite site, DateOnly due, CancellationToken ct) =>
        await OpenAttendanceAsync(site, row.SystemId is Guid system ? await FindSystemAsync(system, ct) : null,
            row.Number + " · " + site.Name, row.Category, string.IsNullOrWhiteSpace(row.Description) ? row.Number : row.Description,
            row.Priority, row.AssigneeId, due, ct, await SecurityAssets.ResolveAsync(db, access, row.SiteId, row.SystemId, row.AssetId, false, ct));

    internal async Task<Guid> OpenAttendanceAsync(SecuritySite site, InstalledSecuritySystem? system, string title, string category,
        string description, string priority, Guid? technician, DateOnly due, CancellationToken ct, InstalledSecurityAsset? asset = null)
    {
        var order = await work.CreateAsync(new NewWork(title, site.ClientUnitId, technician, due), ct);
        var inputs = new Dictionary<string, Dictionary<string, string?>>(StringComparer.Ordinal)
        {
            ["unidades"] = new() { ["local"] = site.Name, ["ponto"] = string.IsNullOrWhiteSpace(site.Reference) ? site.Address : site.Reference }
        };
        if (system is not null)
        {
            var equipment = asset is null ? system.MonitoringReference ?? system.Name
                : $"{asset.Name} · {asset.Serial ?? asset.Number}";
            inputs["equipamentos"] = new() { ["equipamento"] = equipment, ["tipo"] = system.Kind };
            inputs["ocorrencias"] = new() { ["classe"] = category, ["descricao"] = description };
            inputs["ordens"] = new() { ["prioridade"] = priority, ["janela"] = due.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
        }
        while (true)
        {
            var state = await work.GetAsync(order, false, ct);
            if (!state.CanAdvance || state.Next is null || !inputs.TryGetValue(state.Next.Key, out var values)) break;
            if (WorkflowFields.RequiresManualEntry(state.Next, values)) break;
            var result = await work.AdvanceAsync(order, new WorkAction(Guid.NewGuid(), state.Order.Version, state.Next.Key, values), false, ct);
            if (result.Step <= state.Order.Step) break;
        }
        return order;
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<SecuritySite> FindSiteAsync(Guid id, CancellationToken ct) => await Sites.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<InstalledSecuritySystem> FindSystemAsync(Guid id, CancellationToken ct) => await Systems.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<SecurityOccurrence> FindOccurrenceAsync(Guid id, CancellationToken ct) => await Occurrences.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private SecurityOccurrence NewOccurrence() => new() { CompanyId = access.CompanyId, BranchId = access.BranchId, Occurred = DateTimeOffset.UtcNow,
        AssigneeId = access.Unit.Administrator ? null : access.User.Id };

    private static void SetOccurrenceFields(SecurityOccurrence row, string category, string priority, DateTimeOffset occurred, string? description)
    {
        if (occurred.Year < 2000 || occurred > DateTimeOffset.UtcNow.AddMinutes(10)) throw new InvalidData("Informe uma data e hora de ocorrência válida.");
        row.Category = Choose(category, Categories, "categoria");
        row.Priority = Choose(priority, Priorities, "prioridade");
        row.Occurred = occurred;
        row.Description = CompanyService.Text(description, "Descrição", 2000, false);
    }

    private void Note(SecurityOccurrence row, string action, string note, string auditAction, DateTimeOffset? at = null)
    {
        db.SecurityActions.Add(new SecurityOccurrenceAction { CompanyId = row.CompanyId, BranchId = row.BranchId, OccurrenceId = row.Id,
            ActorId = access.User.Id, Created = at ?? DateTimeOffset.UtcNow, Action = action, Note = note, OccurrenceVersion = row.Version });
        audit.Log(row.Id, "seguranca.ocorrencia_" + auditAction);
    }

    private static string Choose(string? input, IReadOnlyList<string> items, string field) => input is not null && items.Contains(input)
        ? input : throw new InvalidData("Selecione " + field + " válido.");

    private static string NormalizeReference(string? input, string label, bool required = true) => CompanyService.Text(input, label, 100, required).ToUpperInvariant();

    private static void Check(int actual, int expected, bool active)
    {
        if (actual != expected) throw new ConcurrentEdit();
        if (!active) throw new InvalidData("Este registro está encerrado ou arquivado.");
    }
}
