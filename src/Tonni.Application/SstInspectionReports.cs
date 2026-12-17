using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstInspectionReportFilter(Guid? Establishment, string? Sector, Guid? Checklist, DateOnly? From, DateOnly? To,
    string? State, bool IncludeActions, string? ActionState, string? Kind = null);
public sealed record SstInspectionSector(Guid Establishment, string Name);
public sealed record SstInspectionReportOptions(IReadOnlyList<SstChoice> Establishments, IReadOnlyList<SstInspectionSector> Sectors,
    IReadOnlyList<SstChoice> Checklists);
public sealed record SstInspectionReportAction(string Code, string Title, string Responsible, string State, DateOnly DueOn, string Measure);
public sealed record SstInspectionReportItem(SstInspectionView Inspection, IReadOnlyList<SstInspectionReportAction> Actions);
public sealed record SstInspectionReport(string Establishment, string Sector, string? Checklist, DateOnly From, DateOnly To,
    string State, bool IncludeActions, string? ActionState, IReadOnlyList<SstInspectionReportItem> Inspections, string? Kind = null);

public sealed partial class SstInspections
{
    private const int InspectionReportLimit = 200;
    private const int InspectionReportActionLimit = 2000;
    public static IReadOnlyDictionary<string, string> ReportStates { get; } = new Dictionary<string, string>
    {
        ["em-andamento"] = "Em aberto", [ScheduledFilter] = "Programadas", ["desvios"] = "Com desvio",
        ["concluidas"] = "Concluídas", ["sem-desvio"] = "Concluídas sem desvio"
    };

    public async Task<SstInspectionReportOptions> ReportOptionsAsync(CancellationToken ct)
    {
        RequireReport();
        var sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        var siteIds = sites.Select(site => site.Id).ToArray();
        var sectors = await Local(db.SstRoles).AsNoTracking().Where(role => siteIds.Contains(role.EstablishmentId))
            .Select(role => new { role.EstablishmentId, role.Sector }).Distinct().OrderBy(item => item.Sector)
            .Select(item => new SstInspectionSector(item.EstablishmentId, item.Sector)).ToArrayAsync(ct);
        var templates = await Templates.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new SstChoice(item.Id, item.Name, null)).ToArrayAsync(ct);
        return new(sites, sectors, templates);
    }

    public async Task<SstInspectionReport> ReportAsync(SstInspectionReportFilter filter, bool export, CancellationToken ct)
    {
        RequireReport();
        var site = await structure.ActiveEstablishmentAsync(filter.Establishment, ct);
        var label = (await structure.OptionsAsync(SstStructure.Groups, ct)).FirstOrDefault(item => item.Id == site.Id)?.Label
            ?? throw new MissingRecord();
        var sector = CompanyService.Text(filter.Sector, "Setor", 150);
        var roles = Local(db.SstRoles).AsNoTracking().Where(role => role.EstablishmentId == site.Id && role.Sector == sector);
        if (!await roles.AnyAsync(ct)) throw new InvalidData("Selecione um setor do estabelecimento.");
        if (filter.From is not DateOnly from || filter.To is not DateOnly to) throw new InvalidData("Informe as duas datas do histórico.");
        if (!string.IsNullOrEmpty(filter.State) && !ReportStates.ContainsKey(filter.State))
            throw new InvalidData("Selecione uma situação de inspeção válida.");
        var actionState = filter.IncludeActions && !string.IsNullOrEmpty(filter.ActionState) ? filter.ActionState : null;
        if (actionState is not null && !SstPrevention.States.Contains(actionState))
            throw new InvalidData("Selecione uma situação de ação válida.");
        var templateName = filter.Checklist is Guid template
            ? await Templates.Where(item => item.Id == template).Select(item => item.Name).SingleOrDefaultAsync(ct)
                ?? throw new InvalidData("Selecione um checklist desta filial.")
            : null;

        var kind = string.IsNullOrEmpty(filter.Kind) ? null : Choice(filter.Kind, Kinds, "Selecione um tipo de inspeção válido.");
        var links = Local(db.SstGroupRoles).AsNoTracking();
        var views = FilterState(Filtered(site.Id, kind, archived: false, from, to), filter.State)
            .Where(view => links.Any(link => link.GroupId == view.Record.GroupId && roles.Any(role => role.Id == link.RoleId)));
        if (filter.Checklist.HasValue) views = views.Where(view => view.Record.ChecklistId == filter.Checklist);
        var rows = await views.OrderByDescending(view => view.Record.Day).ThenByDescending(view => view.Record.Number)
            .Take(InspectionReportLimit + 1).ToArrayAsync(ct);
        if (rows.Length > InspectionReportLimit)
            throw new InvalidData($"O recorte contém mais de {InspectionReportLimit} inspeções. Reduza o período ou aplique outros filtros.");
        var inspected = rows.Select(view => view.Record.Id).ToArray();
        var checklistIds = rows.Select(row => row.Record.ChecklistId).OfType<Guid>().Distinct().ToArray();
        var pinned = await (from inspection in Visible.AsNoTracking()
                            join revision in Revisions.AsNoTracking().Where(item => checklistIds.Contains(item.ChecklistId))
                                on new { inspection.ChecklistId, inspection.ChecklistRevision }
                                equals new { ChecklistId = (Guid?)revision.ChecklistId, ChecklistRevision = (int?)revision.Revision }
                            where inspected.Contains(inspection.Id)
                            select new { inspection.Id, Revision = revision }).ToDictionaryAsync(item => item.Id, item => item.Revision, ct);
        var evidence = await Files.AsNoTracking().Where(file => inspected.Contains(file.InspectionId))
            .OrderBy(file => file.Created).ThenBy(file => file.Id)
            .Select(file => new { file.InspectionId, File = new SstEvidenceRow(file.Id, file.Name, file.Author, file.Created) }).ToArrayAsync(ct);
        var actions = filter.IncludeActions
            ? await prevention.VisibleActions().AsNoTracking()
                .Where(action => action.Active && action.InspectionId.HasValue && inspected.Contains(action.InspectionId.Value)
                    && (actionState == null || action.Status == actionState)).OrderBy(action => action.Number)
                .Take(InspectionReportActionLimit + 1).ToArrayAsync(ct)
            : [];
        if (actions.Length > InspectionReportActionLimit)
            throw new InvalidData("O recorte contém muitas ações. Reduza o período ou selecione a situação das ações.");
        var filesByInspection = evidence.ToLookup(item => item.InspectionId, item => item.File);
        var actionsByInspection = actions.ToLookup(item => item.InspectionId!.Value, item => new SstInspectionReportAction(
            RecordCode.Format(item.Number, "AP"), item.Title, item.ResponsibleName, item.Status, item.DueOn, item.Measure));
        var result = rows.Select(view => new SstInspectionReportItem(view with
        {
            Checklist = pinned.GetValueOrDefault(view.Record.Id),
            Evidence = filesByInspection[view.Record.Id].ToArray()
        }, actionsByInspection[view.Record.Id].ToArray())).ToArray();
        await AuditAsync(site.Id, export ? "sst.inspecao_relatorio_exportar" : "sst.inspecao_relatorio_consultar", ct);
        return new(label, sector, templateName, from, to, ReportStates.GetValueOrDefault(filter.State ?? "", "Todas"),
            filter.IncludeActions, actionState, result, kind);
    }

    private void RequireReport()
    {
        Require();
        access.Require(Permission.Reports);
    }
}
