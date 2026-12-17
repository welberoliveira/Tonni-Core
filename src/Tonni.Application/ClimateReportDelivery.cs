using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateReportDeliveryTestMode(bool Enabled);

public sealed class ClimateReportDelivery(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection,
    ClimateReportDeliveryTestMode testMode)
{
    public const string JobKind = "clima.relatorio_os_preparar_teste";
    private sealed record Request(Guid Order, Guid Closing, Guid Client, Guid Owner, Guid DeliveryRevision, string AddressDigest,
        ClimateReportLayout Layout);
    private readonly IDataProtector envelopes = protection.CreateProtector("Tonni.Climatizacao.RelatorioOs.Entrega.v1");

    internal async Task QueueAsync(WorkOrder order, WorkEvent closing, CancellationToken ct)
    {
        if (!testMode.Enabled || order.Archived || order.Closed is null) return;
        var policy = await ClimateReportPolicy.ForCompanyAsync(db, order.CompanyId, ct);
        if (policy?.DeliveryRevision is not Guid revision || policy.DeliveryOwner is not Guid owner) return;
        var address = await RecipientAsync(order.CompanyId, order.BranchId, order.ClientUnitId, ct);
        if (address is null)
        {
            audit.Log(order.Id, "clima.relatorio_os_sem_contato", result: "ignorado");
            return;
        }
        db.Jobs.Add(new() { CompanyId = order.CompanyId, BranchId = order.BranchId, Kind = JobKind, Available = DateTimeOffset.UtcNow,
            Payload = JsonSerializer.Serialize(new { order = order.Id, snapshot = envelopes.Protect(JsonSerializer.Serialize(
                new Request(order.Id, closing.Id, order.ClientUnitId, owner, revision, Digest(address), policy.Layout))) }) });
        audit.Log(order.Id, "clima.relatorio_os_enfileirar");
    }

    public async Task<Guid?> PrepareTestAsync(QueuedJob job, StageDocuments documents, CancellationToken ct)
    {
        if (!testMode.Enabled) return null;
        if (db.ProductSlug != "climatizacao" || job.Kind != JobKind) throw new MissingRecord();
        using var payload = JsonDocument.Parse(job.Payload);
        var snapshot = payload.RootElement.GetProperty("snapshot").GetString() ?? throw new MissingRecord();
        var request = JsonSerializer.Deserialize<Request>(envelopes.Unprotect(snapshot)) ?? throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct)) return null;
        var current = await ClimateReportPolicy.ForCompanyAsync(db, job.CompanyId, ct);
        if (current is null || current.DeliveryRevision != request.DeliveryRevision || current.DeliveryOwner != request.Owner)
            return await SkipAsync("configuração alterada", ct);

        try
        {
            await audit.ResolveBranchAutomationAsync(request.Owner, job.CompanyId, job.BranchId, ct, requireFinance: request.Layout.IncludesValue);
            ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersRead);
            access.Require(Permission.Clients);
        }
        catch (AccessDenied) { return await SkipAsync("responsável sem permissão", ct); }

        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == job.CompanyId
            && row.BranchId == job.BranchId && row.Id == request.Order && row.ClientUnitId == request.Client && !row.Archived && row.Closed != null, ct);
        if (order is null) return await SkipAsync("ordem indisponível", ct);
        var lastClosing = await db.WorkEvents.AsNoTracking().Where(row => row.OrderId == order.Id
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.ResultCompleted == true && !row.Held)
            .OrderByDescending(row => row.ResultVersion).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);
        if (lastClosing != request.Closing) return await SkipAsync("conclusão substituída", ct);
        var address = await RecipientAsync(job.CompanyId, job.BranchId, request.Client, ct);
        if (address is null || Digest(address) != request.AddressDigest) return await SkipAsync("contato alterado", ct);

        var overview = await documents.ReadAsync(order.Id, "historico", ct);
        if (overview.Options.SingleOrDefault()?.Source is not Guid source) return await SkipAsync("relatório indisponível", ct);
        var issue = await documents.IssueAsync(order.Id, new(ClimateReportLayout.DocumentKind, source), request.Layout, ct);
        var issued = await db.IssuedStageDocuments.AsNoTracking().SingleAsync(row => row.Id == issue.Id
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.OrderId == order.Id, ct);
        if (ClimateReportLayout.Read(issued.ClimateReportLayout)?.IncludesValue == true &&
            (!request.Layout.IncludesValue || !access.Unit.Can(Permission.Finance)))
            return await SkipAsync("relatório emitido contém valor protegido", ct);
        var file = await documents.DownloadAsync(order.Id, issue.Id, ct);
        if (file.Content.Length > 8 * 1024 * 1024) return await SkipAsync("PDF acima de 8 MB", ct);
        audit.Log(order.Id, "clima.relatorio_os_preparado_teste");
        await db.SaveChangesAsync(ct);
        return issue.Id;

        async Task<Guid?> SkipAsync(string reason, CancellationToken token)
        {
            db.Audit.Add(new Audit { CompanyId = job.CompanyId, BranchId = job.BranchId, EntityId = request.Order,
                ActorId = access.Account?.Id ?? Guid.Empty, Action = "clima.relatorio_os_envio_ignorar", Result = "ignorado",
                Detail = reason, Created = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(token);
            return null;
        }
    }

    private async Task<string?> RecipientAsync(Guid company, Guid branch, Guid client, CancellationToken ct)
    {
        var unit = await db.ClientUnits.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
            && row.Id == client && row.Active).Select(row => new { row.Email }).SingleOrDefaultAsync(ct);
        if (unit is null) return null;
        if (DocumentShareTokens.IsEmail(unit.Email?.Trim())) return unit.Email!.Trim();
        var addresses = await db.ClientContacts.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.CompanyId == company && row.BranchId == branch && row.ClientUnitId == client && row.Active)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => row.Email).ToArrayAsync(ct);
        return addresses.Select(value => value.Trim()).FirstOrDefault(DocumentShareTokens.IsEmail);
    }

    private static string Digest(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.ToLowerInvariant())));
}
