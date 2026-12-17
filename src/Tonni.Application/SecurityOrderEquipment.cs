using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityEquipmentConfiguration(bool TechnicianChanges, int Version, bool? ServicesWithoutEquipment = null);
public sealed record SecurityEquipmentReference(Guid Id, ushort Sequence, string Name, string? Serial, string Site)
{
    public string Label => RecordCode.Format(Sequence, "EQ") + " · " + Name;
}
public sealed record SecurityOrderEquipmentSelection(SecurityEquipmentReference? Primary,
    SecurityEquipmentReference[] Additional, bool CanEdit, Guid? SiteId, bool AllowsServicesWithoutEquipment, bool ServiceWithoutEquipment);

public sealed partial class WorkService
{
    public const string SecurityEquipmentSettingsPath = "/configuracao/equipamentos";
    private const string SecurityEquipmentStage = "equipamentos";
    public static Field SecurityServiceWithoutEquipmentField { get; } = new("sem_equipamento", "Atendimento sem equipamento", "check");

    public async Task<SecurityEquipmentConfiguration> ReadSecurityEquipmentConfigurationAsync(CancellationToken ct)
    {
        RequireSecurityWorkflowConfiguration();
        var current = await CurrentSettingsAsync(ct);
        var rules = ReadRules(current);
        return new(TechnicianCanChangeEquipment(rules), current?.Version ?? 1, AllowsServicesWithoutEquipment(rules));
    }

    public async Task SaveSecurityEquipmentConfigurationAsync(SecurityEquipmentConfiguration input, CancellationToken ct)
    {
        RequireSecurityWorkflowConfiguration();
        var current = await CurrentSettingsAsync(ct);
        if ((current?.Version ?? 1) != input.Version) throw new ConcurrentEdit();
        var rules = ReadRules(current);
        var allowServices = AllowsServicesWithoutEquipment(rules);
        if (TechnicianCanChangeEquipment(rules) == input.TechnicianChanges
            && (input.ServicesWithoutEquipment ?? allowServices) == allowServices) return;
        var stage = rules.GetValueOrDefault(SecurityEquipmentStage) ?? new FlowRule(null, [], false);
        rules[SecurityEquipmentStage] = stage with
        {
            AllowTechnicianAssetChanges = input.TechnicianChanges,
            AllowServicesWithoutEquipment = input.ServicesWithoutEquipment ?? stage.AllowServicesWithoutEquipment
        };
        await ConfigureAsync(new(rules, current?.DocumentTitle ?? product.CaseName, current?.DocumentRevisionId), ct, input.Version);
    }

    public async Task<(bool CanEdit, bool AllowsServicesWithoutEquipment)> ReadNewSecurityOrderEquipmentAsync(CancellationToken ct)
    {
        if (product.Slug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Operations);
        var rules = ReadRules(await CurrentSettingsAsync(ct));
        return (access.Unit.Administrator || TechnicianCanChangeEquipment(rules), AllowsServicesWithoutEquipment(rules));
    }

    private static bool TechnicianCanChangeEquipment(IReadOnlyDictionary<string, FlowRule> rules) =>
        rules.GetValueOrDefault(SecurityEquipmentStage)?.AllowTechnicianAssetChanges != false;

    private static bool AllowsServicesWithoutEquipment(IReadOnlyDictionary<string, FlowRule> rules) =>
        rules.GetValueOrDefault(SecurityEquipmentStage)?.AllowServicesWithoutEquipment != false;

    private static Stage DescribeSecurityEquipmentStage(Stage stage, bool serviceWithoutEquipment) =>
        stage.Key == SecurityEquipmentStage && serviceWithoutEquipment
            ? stage with { Fields = [SecurityServiceWithoutEquipmentField, .. stage.Fields.Where(field => field.Key is not ("equipamento" or "tipo"))] }
            : stage;

    private async Task<Stage> DescribeCurrentSecurityEquipmentStageAsync(Stage stage, WorkOrder order,
        IReadOnlyDictionary<string, FlowRule> rules, CancellationToken ct)
    {
        if (stage.Key != SecurityEquipmentStage || product.Slug != "seguranca" || !AllowsServicesWithoutEquipment(rules)
            || order.SecurityAssetId.HasValue) return stage;
        var quote = await SecurityQuotes.ForOrderAsync(db, order, ct);
        if (quote?.Equipment.Count > 0 || (quote is null && SecurityOrderContent.Read(order).Services.Length == 0)) return stage;
        var visit = await SecurityVisitsFor(order.Id).AsNoTracking().SingleOrDefaultAsync(ct);
        var equipment = await GetSecurityEquipmentAsync(order, visit, quote, rules, canEdit: false, ct);
        return DescribeSecurityEquipmentStage(stage, equipment.ServiceWithoutEquipment);
    }

    internal static IQueryable<SecurityOrderAsset> ActiveAdditionalAssets(TonniDb db, Guid company, Guid branch) =>
        db.SecurityOrderAssets.Where(row => row.CompanyId == company && row.BranchId == branch && row.RemovedAt == null);

    internal static SecurityEquipmentReference AdditionalReference(SecurityOrderAsset row) =>
        new(row.AssetId, row.SequenceNumber, row.Name, row.Serial, row.Site);

    private IQueryable<SecurityOccurrence> SecurityOrderOccurrences(Guid id) => db.SecurityOccurrences.AsNoTracking()
        .Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId
            && (item.OrderId == id || db.SecurityReopenings.Any(history => history.CompanyId == item.CompanyId && history.BranchId == item.BranchId
                && history.OccurrenceId == item.Id && history.OrderId == id)));

    private async Task<SecurityOrderEquipmentSelection> GetSecurityEquipmentAsync(WorkOrder order, SecurityVisit? visit,
        SecurityQuoteOrderOrigin? quote, IReadOnlyDictionary<string, FlowRule> rules, bool canEdit, CancellationToken ct)
    {
        var activeVisit = visit is { Cancelled: null };
        var visitAsset = activeVisit ? visit!.AssetId : null;
        var origin = !activeVisit || (order.SecurityAssetId ?? visitAsset) is null
            ? await SecurityOrderOccurrences(order.Id).Select(row => new { row.SiteId, row.AssetId }).SingleOrDefaultAsync(ct)
            : null;
        var primary = order.SecurityAssetId ?? visitAsset ?? origin?.AssetId;
        var site = activeVisit ? visit!.SiteId : origin?.SiteId;
        SecurityEquipmentReference? reference = null;
        if (primary is Guid assetId)
            reference = await SecurityOrderReports.AvailableEquipment(db, order.CompanyId, order.BranchId, retained: primary, assetId: assetId)
                .Select(row => new SecurityEquipmentReference(row.Id, row.Sequence, row.Name, row.Serial, row.Site)).SingleOrDefaultAsync(ct);
        var current = await ActiveAdditionalAssets(db, order.CompanyId, order.BranchId).AsNoTracking().Where(row => row.OrderId == order.Id)
            .OrderBy(row => row.SequenceNumber).ToArrayAsync(ct);
        var allowed = AllowsServicesWithoutEquipment(rules);
        var serviceWithoutEquipment = allowed && !primary.HasValue && current.Length == 0 && (quote?.Equipment.Count ?? 0) == 0
            && (quote is not null || SecurityOrderContent.Read(order).Services.Length > 0);
        return new(reference, current.Select(AdditionalReference).ToArray(), canEdit, site, allowed, serviceWithoutEquipment);
    }

    private async Task UpdateSecurityAdditionalAssetsAsync(WorkOrder order, Guid[]? input, Guid? site, Guid? originalPrimary, Guid? originPrimary, CancellationToken ct)
    {
        if (product.Slug != "seguranca")
        {
            if (input is not null) throw new InvalidData("A seleção de equipamentos pertence à Segurança Eletrônica.");
            return;
        }
        var existing = await db.SecurityOrderAssets.Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id).ToDictionaryAsync(row => row.AssetId, ct);
        var previous = existing.Values.Where(row => row.RemovedAt == null).Select(row => row.AssetId).ToHashSet();
        var selected = input ?? previous.ToArray();
        if (selected.Length > 20 || selected.Contains(Guid.Empty) || selected.Distinct().Count() != selected.Length)
            throw new InvalidData("Selecione até 20 equipamentos adicionais distintos.");
        var primary = order.SecurityAssetId ?? originPrimary;
        if (primary.HasValue && selected.Contains(primary.Value))
            throw new InvalidData("O equipamento principal já pertence à ordem.");
        var added = selected.Except(previous).ToArray();
        var removed = previous.Except(selected).ToArray();
        var changed = added.Length > 0 || removed.Length > 0 || originalPrimary != order.SecurityAssetId;
        if (changed)
        {
            if (!access.Unit.Administrator && !TechnicianCanChangeEquipment(ReadRules(await SettingsAsync(order.WorkflowVersion, ct))))
                throw new AccessDenied();
            if (await SecurityChecklistConfirmedAsync(order, ct))
                throw new InvalidData("Os equipamentos permanecem registrados após a confirmação do checklist.");
        }
        if (!primary.HasValue && selected.Length == 0 && SecurityOrderContent.Read(order).Services.Length > 0
            && !AllowsServicesWithoutEquipment(ReadRules(await SettingsAsync(order.WorkflowVersion, ct)))
            && !await SecurityQuotes.HasOrderEquipmentAsync(db, order, ct))
            throw new InvalidData("Selecione um equipamento para os serviços desta ordem.");
        if (selected.Length == 0 && !changed) return;
        var candidates = selected.Length == 0 ? [] : await SecurityOrderReports
            .EquipmentInBranch(db, order.CompanyId, order.BranchId).Where(row => row.ClientId == order.ClientUnitId
                && (!site.HasValue || row.SiteId == site) && selected.Contains(row.Id)).ToArrayAsync(ct);
        if (candidates.Length != selected.Length || candidates.Any(row => !row.Active && !previous.Contains(row.Id)))
            throw new InvalidData("Escolha equipamentos ativos do cliente na unidade vinculada à ordem.");

        var now = DateTimeOffset.UtcNow;
        foreach (var id in removed)
        {
            existing[id].RemovedAt = now;
            security.Log(order.Id, "seguranca.ordem_remover_equipamento", detail: AdditionalReference(existing[id]).Label);
        }
        foreach (var candidate in candidates.Where(row => added.Contains(row.Id)))
        {
            if (!existing.TryGetValue(candidate.Id, out var link))
            {
                link = new() { CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id, AssetId = candidate.Id };
                db.SecurityOrderAssets.Add(link);
            }
            link.SequenceNumber = candidate.Sequence;
            link.Name = candidate.Name;
            link.Serial = candidate.Serial;
            link.Site = candidate.Site;
            link.IncludedAt = now;
            link.RemovedAt = null;
            security.Log(order.Id, "seguranca.ordem_incluir_equipamento", detail: AdditionalReference(link).Label);
        }
    }
}
