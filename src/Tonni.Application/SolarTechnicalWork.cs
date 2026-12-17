using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarTechnicalStageContext(Guid Project, IReadOnlyList<SolarTechnicalReference> Documents);

public sealed partial class WorkService
{
    private const string SolarDocumentRecord = "__solar_documentos";

    public async Task<SolarTechnicalStageContext?> SolarTechnicalStageAsync(Guid orderId, CancellationToken ct)
    {
        if (product.Slug != "energia-solar") return null;
        var order = await Visible().AsNoTracking().SingleOrDefaultAsync(row => row.Id == orderId, ct) ?? throw new MissingRecord();
        return await CurrentSolarTechnicalDocumentsAsync(order, ct);
    }

    private async Task<SolarTechnicalStageContext?> CurrentSolarTechnicalDocumentsAsync(WorkOrder order, CancellationToken ct)
    {
        var project = await RegisteredSolarProjectAsync(order, ct);
        if (project is null) return null;
        var documents = db.SolarTechnicalDocuments.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.ProjectId == project);
        var published = db.SolarTechnicalRevisions.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.Published != null);
        var revisions = await (from document in documents join revision in published on document.Id equals revision.DocumentId
                               where !published.Any(row => row.DocumentId == document.Id && row.Number > revision.Number)
                               orderby document.Number
                               select new { document.Number, revision.Id, Revision = revision.Number, revision.Title, revision.Kind, revision.ExternalRevision })
            .ToListAsync(ct);
        return new(project.Value, revisions.Select(row => new SolarTechnicalReference(row.Id, RecordCode.Format(row.Number, "DT"), row.Revision,
            row.Title, row.Kind, row.ExternalRevision)).ToArray());
    }

    private async Task CaptureSolarTechnicalDocumentsAsync(WorkOrder order, Dictionary<string, string> values, CancellationToken ct)
    {
        if (await CurrentSolarTechnicalDocumentsAsync(order, ct) is { Documents.Count: > 0 } package)
            values[SolarDocumentRecord] = JsonSerializer.Serialize(package.Documents);
    }

    public static IReadOnlyList<SolarTechnicalReference> SolarTechnicalDocumentsAt(WorkEvent entry) =>
        Parse(entry.Values).TryGetValue(SolarDocumentRecord, out var references)
            ? JsonSerializer.Deserialize<SolarTechnicalReference[]>(references) ?? [] : [];
}
