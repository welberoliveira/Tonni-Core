using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarHandoverShare(string Code, int Version, bool CanShare, bool HasLink, DateOnly? ExpiresOn,
    DateTimeOffset? RevokedAt, DateOnly SuggestedExpiry)
{
    public string Status => !HasLink ? "Sem link" : RevokedAt.HasValue ? "Revogado" : ExpiresOn < SolarEngineering.Today ? "Expirado"
        : CanShare ? "Ativo" : "Indisponível";
}

public sealed record SolarPublicHandover(string Code, DateOnly ExpiresOn);

public sealed partial class SolarEngineering
{
    public const string PublicHandoverPath = "/consultar-termo";
    public const string HandoverTermKind = "termo-entrega";

    public static string HandoverPublicAddress(string origin, string prefix, string code) => $"{origin.TrimEnd('/')}{prefix}{PublicHandoverPath}#acesso={code}";

    public async Task<SolarHandoverShare> HandoverShareAsync(Guid id, CancellationToken ct)
    {
        Require(manage: true);
        var row = await Handovers.AsNoTracking().Where(row => row.Id == id)
            .Select(row => new { row.Number, row.TermCode, row.TermShareVersion, row.TermShareHash, row.TermShareUntil, row.TermShareRevokedAt })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var days = (await ReadHandoverTermSettingsAsync(ct)).LinkDays ?? SolarHandoverTermDefaults.StandardLinkDays;
        return new(row.TermCode ?? DeliveryCode(row.Number), row.TermShareVersion, await ShareableHandovers(false).AnyAsync(row => row.Id == id, ct),
            row.TermShareHash is not null, row.TermShareUntil, row.TermShareRevokedAt, Today.AddDays(days));
    }

    public async Task ChangeHandoverShareAsync(Guid id, int version, string? action, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var row = await Handovers.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        CheckVersion(row.TermShareVersion, version);
        if (action == "revogar")
        {
            if (row.TermShareHash is null || row.TermShareRevokedAt.HasValue) return;
            row.TermShareRevokedAt = DateTimeOffset.UtcNow;
            row.TermShareSecret = null;
        }
        else if (action == "gerar")
        {
            if (!await ShareableHandovers(false).AnyAsync(row => row.Id == id, ct))
                throw new InvalidData("Emita o PDF do termo de entrega antes de gerar o link. A ordem e o cliente precisam estar disponíveis.");
            var days = (await ReadHandoverTermSettingsAsync(ct)).LinkDays ?? SolarHandoverTermDefaults.StandardLinkDays;
            var code = DocumentShareTokens.Create();
            row.TermShareHash = DocumentShareTokens.Hash(code);
            row.TermShareSecret = HandoverProtector(row.CompanyId, row.BranchId, id).Protect(code);
            row.TermShareUntil = Today.AddDays(days);
            row.TermShareRevokedAt = null;
        }
        else throw new InvalidData("Selecione uma ação válida para o link.");
        row.TermShareVersion++;
        audit.Log(id, action == "gerar" ? "solar.termo_link_gerar" : "solar.termo_link_revogar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<string> HandoverShareCodeAsync(Guid id, CancellationToken ct)
    {
        Require(manage: true);
        var row = await ShareableHandovers(false).SingleOrDefaultAsync(row => row.Id == id && row.Secret != null
            && row.Until >= Today && row.RevokedAt == null, ct) ?? throw new MissingRecord();
        var code = HandoverProtector(row.CompanyId, row.BranchId, id).Unprotect(row.Secret!);
        audit.Log(id, "solar.termo_link_exibir");
        await db.SaveChangesAsync(ct);
        return code;
    }

    public Task<SolarPublicHandover> OpenPublicHandoverAsync(string? code, CancellationToken ct) =>
        WithPublicHandoverAsync(code, "solar.termo_publico_acessar",
            (row, _) => Task.FromResult(new SolarPublicHandover(row.Code ?? DeliveryCode(row.Number), row.Until!.Value)), ct);

    public Task<SolarFile> DownloadPublicHandoverAsync(string? code, CancellationToken ct) =>
        WithPublicHandoverAsync(code, "solar.termo_publico_baixar", async (row, token) =>
        {
            var content = await db.IssuedStageDocuments.IgnoreQueryFilters().AsNoTracking()
                .Where(file => file.Id == row.FileId && file.CompanyId == row.CompanyId && file.BranchId == row.BranchId
                    && file.OrderId == row.OrderId && file.EventId == row.EventId && file.Kind == HandoverTermKind)
                .Select(file => file.Content).SingleOrDefaultAsync(token) ?? throw new MissingRecord();
            return new SolarFile((row.Code ?? DeliveryCode(row.Number)) + "-termo.pdf", "application/pdf", content);
        }, ct);

    private async Task<T> WithPublicHandoverAsync<T>(string? code, string action,
        Func<HandoverShareRow, CancellationToken, Task<T>> use, CancellationToken ct)
    {
        if (product.Slug != "energia-solar" || !DocumentShareTokens.IsCode(code)) throw new MissingRecord();
        var hash = DocumentShareTokens.Hash(code!);
        var matches = ShareableHandovers(true).Where(row => row.Hash == hash && row.RevokedAt == null && row.Until >= Today);
        var scope = await matches.Select(row => new { row.Id, row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, scope.CompanyId, scope.BranchId, ct, shared: true)) throw new MissingRecord();
        var delivery = await matches.SingleOrDefaultAsync(row => row.Id == scope.Id && row.CompanyId == scope.CompanyId
            && row.BranchId == scope.BranchId, ct) ?? throw new MissingRecord();
        var result = await use(delivery, ct);
        db.Audit.Add(new Audit { CompanyId = delivery.CompanyId, BranchId = delivery.BranchId, EntityId = delivery.Id,
            ActorId = Guid.Empty, Action = action, Result = "permitido", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    private sealed class HandoverShareRow
    {
        public Guid Id { get; init; }
        public Guid CompanyId { get; init; }
        public Guid BranchId { get; init; }
        public Guid OrderId { get; init; }
        public Guid EventId { get; init; }
        public Guid FileId { get; init; }
        public ushort Number { get; init; }
        public string? Code { get; init; }
        public string? Hash { get; init; }
        public string? Secret { get; init; }
        public DateOnly? Until { get; init; }
        public DateTimeOffset? RevokedAt { get; init; }
    }

    private IQueryable<HandoverShareRow> ShareableHandovers(bool anonymous)
    {
        var handovers = (anonymous ? db.SolarHandovers.IgnoreQueryFilters() : Handovers).AsNoTracking();
        var orders = (anonymous ? db.Orders.IgnoreQueryFilters() : VisibleOrders).AsNoTracking();
        var clients = (anonymous ? db.ClientUnits.IgnoreQueryFilters() : db.ClientUnits).AsNoTracking();
        var files = (anonymous ? db.IssuedStageDocuments.IgnoreQueryFilters() : db.IssuedStageDocuments).AsNoTracking();
        return from row in handovers
               join order in orders on new { row.CompanyId, row.BranchId, Id = row.OrderId }
                   equals new { order.CompanyId, order.BranchId, order.Id }
               join client in clients on new { order.CompanyId, order.BranchId, Id = order.ClientUnitId }
                   equals new { client.CompanyId, client.BranchId, client.Id }
               join file in files on new { row.CompanyId, row.BranchId, row.OrderId, Event = row.RegisteredEventId }
                   equals new { file.CompanyId, file.BranchId, file.OrderId, Event = (Guid?)file.EventId }
               where row.Active && !order.Archived && client.Active && file.Kind == HandoverTermKind
               select new HandoverShareRow
               {
                   Id = row.Id, CompanyId = row.CompanyId, BranchId = row.BranchId, OrderId = row.OrderId, EventId = file.EventId,
                   FileId = file.Id, Number = row.Number, Code = row.TermCode, Hash = row.TermShareHash, Secret = row.TermShareSecret, Until = row.TermShareUntil,
                   RevokedAt = row.TermShareRevokedAt
               };
    }

    private IDataProtector HandoverProtector(Guid company, Guid branch, Guid id) =>
        protection.CreateProtector("Tonni.EnergiaSolar.Termo.Link.v1", company.ToString("D"), branch.ToString("D"), id.ToString("D"));
}
