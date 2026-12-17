using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class WorkService
{
    private IQueryable<SolarOrderIntake> SolarIntakes(WorkOrder order) => db.SolarOrderIntakes
        .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id);

    private async Task<SolarOrderSource?> SolarSourceAsync(WorkOrder order, CancellationToken ct)
    {
        if (product.Slug != "energia-solar") return null;
        var source = await (from intake in SolarIntakes(order).AsNoTracking()
                            join opportunity in db.SolarOpportunities.AsNoTracking() on intake.OpportunityId equals opportunity.Id
                            where opportunity.CompanyId == order.CompanyId && opportunity.BranchId == order.BranchId
                            select new { intake.OpportunityId, intake.Snapshot, opportunity.ResponsibleId }).SingleOrDefaultAsync(ct);
        if (source is null) return null;
        var snapshot = JsonSerializer.Deserialize<SolarIntakeSnapshot>(source.Snapshot)!;
        if (!access.Unit.Can(Permission.Finance)) snapshot = snapshot with { Premise = null };
        var selected = await db.SolarSizingScenarios.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.Selected && row.Active && row.Confirmed != null)
            .Select(row => new { row.Id, row.Number, row.Version, row.Snapshot }).SingleOrDefaultAsync(ct);
        SolarStageSizing? sizing = null;
        SolarStageLayout? layout = null;
        SolarStageComparison? comparison = null;
        if (selected is not null)
        {
            var scenario = JsonSerializer.Deserialize<SolarSizingSnapshot>(selected.Snapshot)!;
            sizing = new(selected.Id, RecordCode.Format(selected.Number, "DM"), selected.Version, scenario.PowerKwp, scenario.AnnualKwh,
                scenario.Source.Values.SourceVersion);
            var arrangement = await db.SolarLayouts.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
                && row.OrderId == order.Id && row.SizingId == selected.Id && row.Selected && row.Active && row.ApprovedAt != null)
                .Select(row => new { row.Id, row.Number, row.Version, row.Name, row.Snapshot }).SingleOrDefaultAsync(ct);
            if (arrangement is not null)
            {
                var design = JsonSerializer.Deserialize<SolarLayoutSnapshot>(arrangement.Snapshot)!;
                if (design.SizingRevision == selected.Version)
                    layout = new(arrangement.Id, RecordCode.Format(arrangement.Number, "AR"), arrangement.Version, arrangement.Name,
                        design.InverterCode + " · " + design.InverterName, design.InverterCount, design.ModuleCount);
            }
            if (access.Unit.Can(Permission.Finance))
            {
                var linked = await db.SolarComparisons.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
                    && row.OrderId == order.Id && row.ChosenSizingId == selected.Id && row.Selected && row.Active && row.Confirmed != null)
                    .Select(row => new { row.Id, row.Number, row.Version, row.Snapshot }).SingleOrDefaultAsync(ct);
                if (linked is not null)
                {
                    var projection = JsonSerializer.Deserialize<SolarComparisonSnapshot>(linked.Snapshot)!;
                    var choice = projection.Options.Single(option => option.Id == selected.Id);
                    comparison = new(linked.Id, RecordCode.Format(linked.Number, "CS"), linked.Version, choice.Code, choice.Investment,
                        choice.MonthlyEconomy, projection.Basis.Years);
                }
            }
        }
        SolarStageProposal? proposal = null;
        SolarStageAcceptance? acceptance = null;
        if (access.Unit.Can(Permission.Finance))
        {
            var current = await (from revision in SolarEngineering.PublishedProposals(db, order).AsNoTracking()
                join contract in db.SolarProposals.AsNoTracking() on revision.ProposalId equals contract.Id
                orderby revision.Number descending
                select new { revision.Id, contract.Number, Revision = revision.Number, revision.Title, revision.ValidUntil, revision.Total,
                    revision.RegisteredEventId, revision.AcceptedEventId }).FirstOrDefaultAsync(ct);
            if (current is not null)
            {
                proposal = new(current.Id, RecordCode.Format(current.Number, "PS"), current.Revision, current.Title, current.ValidUntil, current.Total,
                    current.RegisteredEventId.HasValue, current.AcceptedEventId.HasValue);
                var record = await SolarAcceptanceRows(order).AsNoTracking().Where(row => row.ProposalRevisionId == current.Id)
                    .Select(row => new { row.Id, row.Number, row.Responsible, row.Day, row.EventId }).SingleOrDefaultAsync(ct);
                if (record is not null)
                    acceptance = new(record.Id, RecordCode.Format(record.Number, "AC"), record.Responsible, record.Day, record.EventId.HasValue);
            }
        }
        var savedProject = await SolarProjectRows(order).AsNoTracking()
            .Select(row => new { row.Id, row.Number, row.ResponsibleId, row.Responsible, row.Due, row.Scope, row.RegisteredEventId }).SingleOrDefaultAsync(ct);
        SolarStageProject? project = null;
        if (savedProject is not null)
        {
            var scope = SolarEngineering.ReadProjectScope(savedProject.Scope);
            project = new(savedProject.Id, RecordCode.Format(savedProject.Number, "PF"), savedProject.ResponsibleId, savedProject.Responsible,
                savedProject.Due, scope.ProposalCode, scope.Revision, savedProject.RegisteredEventId.HasValue);
        }
        return new(source.OpportunityId, access.Unit.Administrator || source.ResponsibleId == access.User.Id, snapshot, sizing, layout, comparison, proposal,
            acceptance, project);
    }

    public static string? SolarOriginField(SolarOrderSource? source, string stage, string key) =>
        (stage, key) switch
        {
            ("oportunidades", "unidade") => source?.Snapshot.Code,
            ("oportunidades", "distribuidora") => source?.Snapshot.Distributor,
            ("consumo", "consumo") => source?.Snapshot.Premise?.Values.MonthlyUsage.ToString(CultureInfo.InvariantCulture),
            ("consumo", "tarifa") => source?.Snapshot.Premise?.Values.Tariff.ToString(CultureInfo.InvariantCulture),
            ("dimensionamento", "potencia") => source?.Sizing?.PowerKwp.ToString(CultureInfo.InvariantCulture),
            ("dimensionamento", "geracao") => source?.Sizing?.AnnualKwh.ToString(CultureInfo.InvariantCulture),
            ("dimensionamento", "fonte") when source?.Sizing is { } sizing => $"{sizing.Code} · revisão {sizing.Version} · {sizing.Source}",
            ("propostas", "valor") => source?.Proposal?.Total.ToString("0.00", CultureInfo.InvariantCulture),
            ("propostas", "revisao") => source?.Proposal?.Revision.ToString(CultureInfo.InvariantCulture),
            ("propostas", "validade") => source?.Proposal?.ValidUntil.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ("aceite", "data") => source?.Acceptance?.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ("projetos", "responsavel") => source?.Project?.Responsible,
            ("projetos", "referencia") => source?.Project?.Reference ?? source?.Layout?.Reference,
            _ => null
        };

    public static string? SolarProposalEstimate(SolarOrderSource? source, string stage, string key) =>
        stage == "propostas" && key == "valor" ? source?.Comparison?.Investment.ToString("0.00", CultureInfo.InvariantCulture) : null;

    private async Task FillSolarSourceAsync(WorkOrder order, Stage stage, IDictionary<string, string?> values, CancellationToken ct)
    {
        if (product.Slug != "energia-solar" || stage.Key is not ("oportunidades" or "consumo" or "dimensionamento" or "propostas" or "aceite" or "projetos")) return;
        var source = await SolarSourceAsync(order, ct);
        if (source is null) return;
        if (stage.Key == "consumo" && source.Snapshot.Premise is null)
            throw new InvalidData("Vincule as premissas conferidas na oportunidade antes de registrar o consumo.");
        if (stage.Key == "propostas" && source.Sizing is not null && source.Layout is null)
            throw new InvalidData("Aprove e vincule o arranjo técnico do dimensionamento antes de registrar a proposta.");
        if (stage.Key == "propostas" && source.Proposal is null && await db.SolarProposalRevisions.AsNoTracking()
            .AnyAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id
                && row.Active && row.PublishedAt == null, ct))
            throw new InvalidData("Publique o rascunho da proposta antes de registrar a etapa.");
        if (SolarProposalEstimate(source, stage.Key, "valor") is { } estimate
            && (!values.TryGetValue("valor", out var amount) || string.IsNullOrWhiteSpace(amount)))
            values["valor"] = estimate;
        foreach (var field in stage.Fields)
            if (SolarOriginField(source, stage.Key, field.Key) is { } value) values[field.Key] = value;
        if (stage.Key is "propostas" or "aceite")
            await VerifySolarProposalStageAsync(order, stage.Key, values, ct);
        if (stage.Key == "projetos")
            await VerifySolarProjectStageAsync(order, values, ct);
    }

    private IQueryable<SolarAcceptance> SolarAcceptanceRows(WorkOrder order) =>
        db.SolarAcceptances.Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id);

    private IQueryable<SolarProject> SolarProjectRows(WorkOrder order) =>
        db.SolarProjects.Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id);

    internal async Task PrepareSolarProposalRegistrationAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "energia-solar") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.Require(Permission.Finance);
        if (!await Infrastructure.DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var order = await Visible().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        await RequireSolarOpportunityAsync(order, ct);
        if (order.Archived || order.Closed.HasValue || await HasPendingApprovalAsync(id, ct)) throw new ConcurrentEdit();
        var rules = ReadRules(await SettingsAsync(order.WorkflowVersion, ct));
        var layout = WorkflowStages.Layout(product, rules);
        if (order.Step >= layout.Length) throw new ConcurrentEdit();
        var current = EffectiveStage(layout[order.Step], rules);
        if (!MayAdvance(order, current, rules)) throw new AccessDenied();
        if (current.Key != "propostas")
        {
            if (current.Key != "aceite" || order.Step == 0 || layout[order.Step - 1].Key != "propostas")
                throw new InvalidData("A revisão pode ser reapresentada quando o aceite vier logo após a proposta no fluxo da operação.");
            order.Step--;
            security.Log(order.Id, "solar.proposta_reabrir_etapa");
        }
        order.Version++;
    }

    private async Task<SolarProposalRevision?> VerifySolarProposalStageAsync(WorkOrder order, string stage,
        IDictionary<string, string?> values, CancellationToken ct)
    {
        var revision = await SolarEngineering.PublishedProposals(db, order).OrderByDescending(row => row.Number).FirstOrDefaultAsync(ct);
        if (revision is null) return null;
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);
        if (stage == "propostas")
        {
            if (revision.RegisteredEventId.HasValue || revision.ValidUntil < today)
                throw new InvalidData("Publique uma nova revisão válida antes de registrar a proposta.");
            if (!values.TryGetValue("revisao", out var number) || number != revision.Number.ToString(CultureInfo.InvariantCulture)
                || !values.TryGetValue("validade", out var validity) || validity != revision.ValidUntil.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                || !values.TryGetValue("valor", out var amount) || amount != revision.Total.ToString("0.00", CultureInfo.InvariantCulture))
                throw new ConcurrentEdit("Os dados devem corresponder à revisão publicada da proposta.");
        }
        else
        {
            access.Require(Permission.Finance);
            if (!revision.RegisteredEventId.HasValue || revision.AcceptedEventId.HasValue)
                throw new InvalidData("Registre a revisão publicada da proposta antes de confirmar o aceite.");
            var published = DateOnly.FromDateTime(revision.PublishedAt!.Value.ToOffset(TimeSpan.FromHours(-3)).Date);
            if (!values.TryGetValue("aceito", out var accepted) || accepted is not ("true" or "on")
                || !values.TryGetValue("data", out var date) || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                || day < published || day > revision.ValidUntil || day > today)
                throw new InvalidData("Confirme o aceite com data entre a publicação da revisão e a validade da proposta.");
            if (!await SolarAcceptanceRows(order).AnyAsync(row => row.ProposalRevisionId == revision.Id && row.Day == day && row.EventId == null, ct))
                throw new InvalidData("Prepare o aceite da revisão com responsável, data e comprovante, quando houver, antes de confirmar a etapa.");
        }
        return revision;
    }

    private async Task RecordSolarProposalStageAsync(WorkOrder order, Stage stage, WorkEvent entry, Dictionary<string, string> values, CancellationToken ct)
    {
        if (product.Slug != "energia-solar" || stage.Key is not ("propostas" or "aceite")) return;
        var current = await VerifySolarProposalStageAsync(order, stage.Key, values.ToDictionary(item => item.Key, item => (string?)item.Value), ct);
        if (current is null) return;
        if (stage.Key == "propostas") current.RegisteredEventId = entry.Id;
        else
        {
            var acceptance = await SolarAcceptanceRows(order).SingleAsync(row => row.ProposalRevisionId == current.Id && row.EventId == null, ct);
            current.AcceptedEventId = entry.Id;
            acceptance.EventId = entry.Id;
            acceptance.Version++;
            security.Log(acceptance.Id, "solar.aceite_confirmar");
        }
        current.Version++;
        security.Log(current.Id, stage.Key == "propostas" ? "solar.proposta_registrar" : "solar.proposta_aceitar");
    }

    private async Task<SolarProject?> VerifySolarProjectStageAsync(WorkOrder order, IDictionary<string, string?> values, CancellationToken ct)
    {
        var project = await SolarProjectRows(order).SingleOrDefaultAsync(ct);
        if (project is null)
        {
            if (await SolarAcceptanceRows(order).AnyAsync(row => row.EventId != null, ct))
                throw new InvalidData("Converta o aceite em projeto antes de registrar a etapa técnica.");
            return null;
        }
        var source = SolarEngineering.ReadProjectScope(project.Scope);
        var reference = $"{RecordCode.Format(project.Number, "PF")} · {source.ProposalCode} revisão {source.Revision}";
        if (project.RegisteredEventId.HasValue || order.AssignedId != project.ResponsibleId || order.Due != DueAt(project.Due)
            || !values.TryGetValue("referencia", out var entered) || entered != reference
            || !values.TryGetValue("responsavel", out var responsible) || responsible != project.Responsible)
            throw new ConcurrentEdit("Confira o plano do projeto e a referência do aceite convertido.");
        return project;
    }

    private async Task RecordSolarProjectStageAsync(WorkOrder order, Stage stage, WorkEvent entry, Dictionary<string, string> values, CancellationToken ct)
    {
        if (product.Slug != "energia-solar" || stage.Key != "projetos") return;
        var project = await VerifySolarProjectStageAsync(order, values.ToDictionary(item => item.Key, item => (string?)item.Value), ct);
        if (project is null) return;
        project.RegisteredEventId = entry.Id;
        project.Version++;
        security.Log(project.Id, "solar.projeto_registrar");
    }

    private async Task<SolarOpportunity?> RequireSolarOpportunityAsync(WorkOrder order, CancellationToken ct)
    {
        if (product.Slug != "energia-solar") return null;
        var source = await SolarIntakes(order).AsNoTracking().Select(row => (Guid?)row.OpportunityId).SingleOrDefaultAsync(ct);
        if (source is not Guid id) return null;
        var row = await db.SolarOpportunities.SingleAsync(item => item.Id == id && item.CompanyId == order.CompanyId && item.BranchId == order.BranchId, ct);
        if (row.State == SolarSales.Lost) throw new InvalidData("Reabra a oportunidade antes de registrar etapas na operação.");
        return row;
    }

    private async Task ApplySolarCommercialStateAsync(SolarOpportunity? row, Stage stage, WorkEvent entry, CancellationToken ct)
    {
        if (row is null || row.State == SolarSales.Won) return;
        var next = stage.Key switch
        {
            "propostas" when row.State == SolarSales.Qualified => SolarSales.Proposal,
            "aceite" => SolarSales.Won,
            _ => null
        };
        if (next is null) return;
        if (next == SolarSales.Won && !await db.WorkEvents.AsNoTracking().AnyAsync(other => other.CompanyId == row.CompanyId
            && other.BranchId == row.BranchId && other.OrderId == entry.OrderId && other.Stage == "propostas" && !other.Held, ct))
            throw new InvalidData("Registre a proposta antes de confirmar o aceite.");
        row.State = next;
        row.Version++;
        db.SolarOpportunityEvents.Add(new() { CompanyId = row.CompanyId, BranchId = row.BranchId, OpportunityId = row.Id, ActorId = entry.ActorId,
            State = next, Note = next == SolarSales.Won ? "Aceite confirmado na operação." : "Proposta registrada na operação.", Created = entry.Created });
        security.Log(row.Id, next == SolarSales.Won ? "solar.oportunidade_ganha" : "solar.oportunidade_proposta");
    }
}
