using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarOpportunityInput(Guid Operation, Guid Unit, string? Title, string? Origin, string? Contact, string? Need,
    Guid Responsible, DateOnly? FollowUp, decimal? Estimate, int Version = 0, Guid? CampaignRevision = null);
public sealed record SolarOpportunityFilter(string? Search = null, string? State = null, string? Origin = null, Guid? Responsible = null,
    Guid? Unit = null, int Page = 1, DateOnly? From = null, DateOnly? Until = null, Guid? Campaign = null);
public sealed class SolarOpportunityView
{
    public Guid Id { get; init; }
    public Guid Unit { get; init; }
    public string UnitCode { get; init; } = "";
    public string UnitName { get; init; } = "";
    public string Title { get; init; } = "";
    public string Client { get; init; } = "";
    public string Origin { get; init; } = "";
    public Guid? CampaignRevision { get; init; }
    public string? CampaignName { get; init; }
    public int? CampaignNumber { get; init; }
    public string Contact { get; init; } = "";
    public string Need { get; init; } = "";
    public string State { get; init; } = "";
    public string ResponsibleName { get; init; } = "";
    public Guid Responsible { get; init; }
    public DateOnly? FollowUp { get; init; }
    public decimal? Estimate { get; init; }
    public DateTimeOffset Created { get; init; }
    public ushort Number { get; init; }
    public int Version { get; init; }
    public Guid? Order { get; init; }
    public bool HasOrder { get; init; }
    public string Code => RecordCode.Format(Number, "OP");
}
public sealed record SolarOpportunityChange(string State, string Note, string Actor, DateTimeOffset Created);
public sealed record SolarOpportunityTotal(string State, int Count, decimal? Estimate);
public sealed record SolarResponsible(Guid Id, string Name);
public sealed record SolarPremiseSnapshot(Guid Id, string Code, int Version, SolarPremiseValues Values);
public sealed record SolarIntakeSnapshot(Guid Unit, string Code, string Distributor, string Site, string City, string State, SolarPremiseSnapshot? Premise);
public sealed record SolarOrderSource(Guid Opportunity, bool CanOpenOpportunity, SolarIntakeSnapshot Snapshot, SolarStageSizing? Sizing = null,
    SolarStageLayout? Layout = null, SolarStageComparison? Comparison = null, SolarStageProposal? Proposal = null,
    SolarStageAcceptance? Acceptance = null, SolarStageProject? Project = null);

public sealed partial class SolarSales
{
    public const string Qualified = "Qualificação";
    public const string Proposal = "Em proposta";
    public const string Negotiating = "Em negociação";
    public const string Won = "Ganha";
    public const string Lost = "Perdida";
    public static IReadOnlyList<string> States { get; } = [Qualified, Proposal, Negotiating, Won, Lost];
    public static IReadOnlyList<string> Origins { get; } = ["Indicação", "Formulário", "Telefone", "WhatsApp", "Campanha", "Visita", "Prospecção", "Outro"];
    private IQueryable<SolarOpportunity> Visible => Local(db.SolarOpportunities)
        .Where(row => Administrator || row.ResponsibleId == Actor);

    public async Task<IReadOnlyList<SolarEngineeringOption>> CampaignsAsync(Guid? historical, CancellationToken ct)
    {
        Require();
        var rows = await SolarEngineering.PublishedCommercial(db, Company, Branch, SolarEngineering.Campaign, historical)
            .OrderBy(row => row.Name).ThenByDescending(row => row.Number)
            .Select(row => new { row.Id, row.Name, row.Number }).ToListAsync(ct);
        return rows.Select(row => new SolarEngineeringOption(row.Id, $"{row.Name} · revisão {row.Number}")).ToArray();
    }

    public async Task<IReadOnlyList<SolarResponsible>> PeopleAsync(CancellationToken ct)
    {
        Require();
        if (!Administrator) return [new(Actor, access.User.Name)];
        var people = await (from link in Local(db.Memberships).AsNoTracking()
                            join account in db.Accounts.AsNoTracking() on link.AccountId equals account.Id
                            where link.Active && account.Active orderby account.Name
                            select new { account.Id, account.Name, link.Permissions }).ToListAsync(ct);
        return people.Where(row => row.Permissions.Contains(Permission.Operations))
            .Select(row => new SolarResponsible(row.Id, row.Name)).ToArray();
    }

    private IQueryable<SolarOpportunityView> Opportunities(SolarOpportunityFilter filter)
    {
        var privileged = Administrator;
        var actor = Actor;
        var finance = Finance;
        var query = from row in Visible.AsNoTracking()
                    join consumer in Units() on row.UnitId equals consumer.Id
                    join person in db.Accounts.AsNoTracking() on row.ResponsibleId equals person.Id
                    join source in Local(db.SolarOrderIntakes).AsNoTracking() on row.Id equals source.OpportunityId into linked
                    from source in linked.DefaultIfEmpty()
                    join order in Local(db.Orders).AsNoTracking().Where(order => privileged || order.AssignedId == actor)
                        on source.OrderId equals order.Id into connections
                    from order in connections.DefaultIfEmpty()
                    join campaign in Local(db.SolarCommercialRevisions).AsNoTracking() on row.CampaignRevisionId equals (Guid?)campaign.Id into campaigns
                    from campaign in campaigns.DefaultIfEmpty()
                    select new SolarOpportunityView
                    {
                        Id = row.Id, Unit = row.UnitId, UnitCode = consumer.Code, UnitName = consumer.Name, Client = consumer.Client ?? "",
                        Number = row.Number, Version = row.Version, Title = row.Title, Origin = row.Origin, Contact = row.Contact, Need = row.Need,
                        CampaignRevision = row.CampaignRevisionId, CampaignName = campaign == null ? null : campaign.Name,
                        CampaignNumber = campaign == null ? null : (int?)campaign.Number,
                        State = row.State, Responsible = row.ResponsibleId, ResponsibleName = person.Name, FollowUp = row.FollowUp,
                        Estimate = finance ? row.Estimate : null, Created = row.Created, Order = order == null ? null : (Guid?)order.Id, HasOrder = source != null
                    };
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "OP");
            query = query.Where(row => row.Number == number || row.Client.Contains(term) || row.UnitCode.Contains(term) || row.Title.Contains(term));
        }
        if (States.Contains(filter.State)) query = query.Where(row => row.State == filter.State);
        if (Origins.Contains(filter.Origin)) query = query.Where(row => row.Origin == filter.Origin);
        if (filter.Responsible.HasValue) query = query.Where(row => row.Responsible == filter.Responsible);
        if (filter.Unit.HasValue) query = query.Where(row => row.Unit == filter.Unit);
        if (filter.Campaign.HasValue) query = query.Where(row => row.CampaignRevision == filter.Campaign);
        if (filter.From > filter.Until || filter.From is { Year: < 2000 or > 2100 } || filter.Until is { Year: < 2000 or > 2100 })
            throw new InvalidData("Informe um período válido para a próxima atividade.");
        if (filter.From is DateOnly start) query = query.Where(row => row.FollowUp >= start);
        if (filter.Until is DateOnly end) query = query.Where(row => row.FollowUp <= end);
        return query;
    }

    public async Task<SolarPage<SolarOpportunityView>> ListOpportunitiesAsync(SolarOpportunityFilter filter, CancellationToken ct)
    {
        Require();
        return await PageAsync(Opportunities(filter).OrderBy(row => row.FollowUp == null).ThenBy(row => row.FollowUp)
            .ThenByDescending(row => row.Number), filter.Page, ct);
    }

    public async Task<IReadOnlyList<SolarOpportunityTotal>> TotalsAsync(SolarOpportunityFilter filter, CancellationToken ct)
    {
        Require();
        var totals = await Opportunities(filter).GroupBy(row => row.State)
            .Select(bucket => new SolarOpportunityTotal(bucket.Key, bucket.Count(), bucket.Sum(row => row.Estimate))).ToListAsync(ct);
        return States.Select(state => totals.SingleOrDefault(row => row.State == state) is { } found ? found with { Estimate = Finance ? found.Estimate : null }
            : new SolarOpportunityTotal(state, 0, Finance ? 0m : null)).ToArray();
    }

    public async Task<SolarOpportunityView> ReadOpportunityAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Opportunities(new()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<SolarOpportunityChange>> HistoryAsync(Guid id, CancellationToken ct)
    {
        await ReadOpportunityAsync(id, ct);
        return await (from row in Local(db.SolarOpportunityEvents).AsNoTracking()
                      join actor in db.Accounts.AsNoTracking() on row.ActorId equals actor.Id
                      where row.OpportunityId == id orderby row.Created descending, row.Id
                      select new SolarOpportunityChange(row.State, row.Note, actor.Name, row.Created)).Take(100).ToListAsync(ct);
    }

    public async Task<Guid> SaveOpportunityAsync(Guid? id, SolarOpportunityInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Informe um identificador da operação.");
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && row is null || row is null && await Local(db.SolarOpportunities).AnyAsync(item => item.Id == key, ct))
            throw new MissingRecord();
        var title = CompanyService.Text(input.Title, "Potencial cliente ou assunto", 150);
        var origin = CompanyService.Text(input.Origin, "Origem", 80, false);
        if (origin.Length != 0 && !Origins.Contains(origin)) throw new InvalidData("Selecione a origem do contato.");
        var campaign = input.CampaignRevision ?? (id.HasValue && origin == SolarEngineering.Campaign ? row?.CampaignRevisionId : null);
        if (campaign == Guid.Empty) campaign = null;
        if (campaign.HasValue) origin = SolarEngineering.Campaign;
        var contact = CompanyService.Text(input.Contact, "Contato local", 160, false);
        var need = CompanyService.Text(input.Need, "Necessidade", 1500, false);
        if (input.FollowUp.HasValue) Date(input.FollowUp, "a data da próxima atividade");
        if (!Finance && input.Estimate.HasValue) throw new AccessDenied();
        var estimate = input.Estimate.HasValue ? Number(input.Estimate, 0, 999_999_999_999m, 2, "o valor estimado") : (decimal?)null;
        var responsible = Administrator ? input.Responsible : Actor;
        if (responsible == Guid.Empty) throw new InvalidData("Selecione o responsável pela oportunidade.");
        var details = new { input.Unit, title, origin, contact, need, input.FollowUp, estimate, responsible };
        var fingerprint = campaign.HasValue ? Hash(new { details, campaign }) : Hash(details);
        if (row is not null && !id.HasValue)
        {
            if (row.CreateHash == fingerprint) return key;
            throw new ConcurrentEdit("O identificador da oportunidade já está em uso.");
        }
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (row is not null && (row.State is Won or Lost || row.UnitId != input.Unit))
            throw new InvalidData("Mantenha a unidade consumidora original. A edição está disponível em oportunidades abertas.");
        if (campaign is Guid selected && selected != row?.CampaignRevisionId
            && !await SolarEngineering.PublishedCommercial(db, Company, Branch, SolarEngineering.Campaign, null).AnyAsync(item => item.Id == selected, ct))
            throw new InvalidData("Selecione uma campanha publicada e vigente da filial.");
        await ActiveUnitAsync(input.Unit, ct);
        await work.ValidateAssignmentAsync(responsible, ct);
        if (row is null)
        {
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, UnitId = input.Unit, State = Qualified, Created = DateTimeOffset.UtcNow,
                CreateHash = fingerprint };
            db.SolarOpportunities.Add(row);
            AddHistory(row, Actor, "Oportunidade cadastrada.");
        }
        else
        {
            row.Version++;
            AddHistory(row, Actor, row.ResponsibleId == responsible ? "Dados da oportunidade atualizados." : "Responsável pela oportunidade alterado.");
        }
        row.Title = title;
        row.Origin = origin;
        row.CampaignRevisionId = campaign;
        row.Contact = contact;
        row.Need = need;
        row.ResponsibleId = responsible;
        row.FollowUp = input.FollowUp;
        if (Finance) row.Estimate = estimate;
        audit.Log(key, id.HasValue ? "solar.oportunidade_editar" : "solar.oportunidade_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task MoveAsync(Guid id, int version, string action, string? note, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        var description = CompanyService.Text(note, "Observação", 400, required: action == "perder");
        switch (action)
        {
            case "negociar" when row.State == Proposal: row.State = Negotiating; break;
            case "perder" when row.State is Qualified or Proposal or Negotiating: row.BeforeLoss = row.State; row.State = Lost; break;
            case "reabrir" when row.State == Lost:
                await ActiveUnitAsync(row.UnitId, ct);
                row.State = row.BeforeLoss ?? Qualified; row.BeforeLoss = null; break;
            default: throw new InvalidData("Esta mudança de situação não está disponível para a oportunidade.");
        }
        row.Version++;
        AddHistory(row, Actor, description);
        audit.Log(id, "solar.oportunidade_" + action);
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> OpenWorkAsync(Guid id, int version, Guid? premise, DateOnly? due, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var existing = await Local(db.SolarOrderIntakes).AsNoTracking().SingleOrDefaultAsync(item => item.OpportunityId == id, ct);
        if (existing is not null) { await work.GetAsync(existing.OrderId, false, ct); return existing.OrderId; }
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.State is Lost or Won) throw new InvalidData("Abra a operação a partir de uma oportunidade ativa.");
        var unit = await ActiveUnitAsync(row.UnitId, ct);
        var source = premise is Guid selected ? await ConfirmedSnapshotAsync(unit.Id, selected, ct) : null;
        var deadline = due.HasValue ? Date(due, "o prazo da operação") : Today.AddDays(14);
        var order = await work.CreateAsync(new(row.Title, unit.ClientId!.Value, row.ResponsibleId, deadline), ct);
        var snapshot = new SolarIntakeSnapshot(unit.Id, unit.Code, unit.Distributor, unit.Site!, unit.City!, unit.State!, source);
        db.SolarOrderIntakes.Add(new() { OrderId = order, OpportunityId = row.Id, UnitId = unit.Id, CompanyId = Company, BranchId = Branch,
            Snapshot = JsonSerializer.Serialize(snapshot), PremiseId = source?.Id });
        row.Version++;
        AddHistory(row, Actor, "Operação fotovoltaica vinculada.");
        audit.Log(row.Id, "solar.oportunidade_operacao");
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task AttachPremiseAsync(Guid opportunity, int version, Guid premise, CancellationToken ct)
    {
        await LockAsync(ct, financial: true);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == opportunity, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.State is Lost or Won) throw new InvalidData("Confira a situação da oportunidade antes de vincular o cenário.");
        var source = await Local(db.SolarOrderIntakes).SingleOrDefaultAsync(item => item.OpportunityId == opportunity, ct) ?? throw new MissingRecord();
        if (!await CanAttachPremiseAsync(source.OrderId, ct))
            throw new InvalidData("As premissas da operação já foram registradas ou estão em aprovação.");
        var snapshot = await ConfirmedSnapshotAsync(row.UnitId, premise, ct);
        var before = JsonSerializer.Deserialize<SolarIntakeSnapshot>(source.Snapshot)!;
        if (before.Premise == snapshot) return;
        source.PremiseId = premise;
        source.Snapshot = JsonSerializer.Serialize(before with { Premise = snapshot });
        row.Version++;
        AddHistory(row, Actor, $"Premissas {snapshot.Code} · revisão {snapshot.Version} vinculadas à operação.");
        audit.Log(opportunity, "solar.oportunidade_premissas");
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> CanAttachPremiseAsync(Guid order, CancellationToken ct)
    {
        Require(financial: true);
        var operation = await work.GetAsync(order, false, ct);
        return !operation.Order.Archived && !operation.Order.Closed.HasValue
            && !operation.History.Any(entry => entry.Stage == "consumo" && !entry.Held)
            && operation.Approvals?.Any(entry => entry.Stage == "consumo" && entry.Pending) != true;
    }

    private void AddHistory(SolarOpportunity row, Guid actor, string note) => db.SolarOpportunityEvents.Add(new()
    {
        CompanyId = row.CompanyId, BranchId = row.BranchId, OpportunityId = row.Id, ActorId = actor, State = row.State,
        Note = note, Created = DateTimeOffset.UtcNow
    });
}
