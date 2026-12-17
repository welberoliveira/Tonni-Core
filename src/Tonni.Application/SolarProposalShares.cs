using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarProposalShare(string ProposalCode, int Revision, int Version, bool CanShare, bool HasLink,
    DateOnly? ExpiresOn, DateTimeOffset? RevokedAt, DateOnly SuggestedExpiry)
{
    public string Status => !HasLink ? "Sem link" : RevokedAt.HasValue ? "Revogado" : ExpiresOn < SolarEngineering.Today ? "Expirado"
        : CanShare ? "Ativo" : "Indisponível";
}

public sealed record SolarPublicProposal(string Code, int Revision, DateOnly ExpiresOn, string? MeasurementProviders = null);

public sealed partial class SolarEngineering
{
    public const string PublicProposalPath = "/consultar-proposta";
    public const string PublicProposalPolicy = "proposta-solar-publica";
    private const string ProposalPdfKind = "proposta-solar";

    public static string ProposalPublicAddress(string origin, string prefix, string code) => $"{origin.TrimEnd('/')}{prefix}{PublicProposalPath}#acesso={code}";

    public async Task<SolarProposalShare> ProposalShareAsync(Guid id, CancellationToken ct)
    {
        RequireProposalShare();
        var row = await ProposalRows().SingleOrDefaultAsync(item => item.Revision.Id == id, ct) ?? throw new MissingRecord();
        var revision = row.Revision;
        var defaults = await ReadProposalDefaultsAsync(ct);
        return new(RecordCode.Format(row.Sequence, "PS"), revision.Number, revision.Version,
            await ShareableProposals(false).AnyAsync(item => item.Id == id, ct), revision.ShareHash is not null,
            revision.ShareUntil, revision.ShareRevokedAt, ShareExpiry(revision.ValidUntil, defaults.LinkDays));
    }

    public async Task ChangeProposalShareAsync(Guid id, int version, string? action, CancellationToken ct)
    {
        RequireProposalShare();
        await LockAsync(ct, manage: true);
        var revision = await ProposalRevisions.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        CheckVersion(revision.Version, version);
        if (action == "revogar")
        {
            if (revision.ShareHash is null || revision.ShareRevokedAt.HasValue) return;
            revision.ShareRevokedAt = DateTimeOffset.UtcNow;
            revision.ShareSecret = null;
        }
        else if (action == "gerar")
        {
            if (!await ShareableProposals(false).AnyAsync(row => row.Id == id, ct))
                throw new InvalidData("Emita o PDF da revisão publicada e vigente antes de gerar o link.");
            var defaults = await ReadProposalDefaultsAsync(ct);
            var secret = DocumentShareTokens.Create();
            revision.ShareHash = DocumentShareTokens.Hash(secret);
            revision.ShareSecret = ShareProtector(revision).Protect(secret);
            revision.ShareUntil = ShareExpiry(revision.ValidUntil, defaults.LinkDays);
            revision.ShareRevokedAt = null;
        }
        else throw new InvalidData("Selecione uma ação válida para o link.");
        revision.Version++;
        audit.Log(id, action == "gerar" ? "solar.proposta_link_gerar" : "solar.proposta_link_revogar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<string> ProposalShareCodeAsync(Guid id, CancellationToken ct)
    {
        RequireProposalShare();
        var revision = await ShareableProposals(false).SingleOrDefaultAsync(row => row.Id == id && row.ShareUntil >= Today
            && row.ShareRevokedAt == null && row.ShareSecret != null, ct) ?? throw new MissingRecord();
        var secret = ShareProtector(revision).Unprotect(revision.ShareSecret!);
        audit.Log(id, "solar.proposta_link_exibir");
        await db.SaveChangesAsync(ct);
        return secret;
    }

    public Task<SolarPublicProposal> OpenPublicProposalAsync(string? code, CancellationToken ct) =>
        WithPublicProposalAsync(code, "solar.proposta_publica_acessar", async (revision, number, token) =>
        {
            var settings = await ReadTrackingSettingsAsync(revision.CompanyId, revision.BranchId, token);
            return PublicProposal(revision, number, settings);
        }, ct);

    private static SolarPublicProposal PublicProposal(SolarProposalRevision revision, ushort number, SolarProposalTrackingSettings settings)
    {
        var providers = settings.Enabled ? string.Join(", ", new[]
        {
            settings.GoogleAnalytics is not null ? "Google Analytics" : null,
            settings.TagManager is not null ? "Google Tag Manager" : null,
            settings.MetaPixel is not null ? "Meta" : null
        }.OfType<string>()) : null;
        return new(RecordCode.Format(number, "PS"), revision.Number, revision.ShareUntil!.Value, providers);
    }

    public Task<SolarFile> DownloadPublicProposalAsync(string? code, CancellationToken ct) =>
        WithPublicProposalAsync(code, "solar.proposta_publica_baixar",
            async (revision, number, token) =>
            {
                var file = await db.IssuedStageDocuments.IgnoreQueryFilters().AsNoTracking()
                    .Where(row => row.CompanyId == revision.CompanyId && row.BranchId == revision.BranchId
                        && row.OrderId == revision.OrderId && row.EventId == revision.RegisteredEventId && row.Kind == ProposalPdfKind)
                    .Select(row => row.Content).SingleOrDefaultAsync(token) ?? throw new MissingRecord();
                return new SolarFile($"{RecordCode.Format(number, "PS")}-rev{revision.Number}.pdf", "application/pdf", file);
            }, ct);

    private Task<T> WithPublicProposalAsync<T>(string? code, string? action,
        Func<SolarProposalRevision, ushort, CancellationToken, Task<T>> open, CancellationToken ct, bool shared = true)
    {
        if (product.Slug != "energia-solar" || !DocumentShareTokens.IsCode(code)) throw new MissingRecord();
        return WithPublicProposalHashAsync(DocumentShareTokens.Hash(code!), action, open, ct, shared);
    }

    private async Task<T> WithPublicProposalHashAsync<T>(string hash, string? action,
        Func<SolarProposalRevision, ushort, CancellationToken, Task<T>> open, CancellationToken ct, bool shared)
    {
        var matches = ShareableProposals(true).Where(row => row.ShareHash == hash && row.ShareRevokedAt == null && row.ShareUntil >= Today);
        var scope = await matches.Select(row => new { row.Id, row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, scope.CompanyId, scope.BranchId, ct, shared: shared)) throw new MissingRecord();
        var revision = await matches.SingleOrDefaultAsync(row => row.Id == scope.Id && row.CompanyId == scope.CompanyId
            && row.BranchId == scope.BranchId, ct) ?? throw new MissingRecord();
        var number = await db.SolarProposals.IgnoreQueryFilters().Where(row => row.Id == revision.ProposalId
            && row.CompanyId == revision.CompanyId && row.BranchId == revision.BranchId && row.OrderId == revision.OrderId)
            .Select(row => (ushort?)row.Number).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var result = await open(revision, number, ct);
        if (action is not null) AuditPublicProposal(revision, action, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    private void AuditPublicProposal(SolarProposalRevision revision, string action, DateTimeOffset now) =>
        db.Audit.Add(new Audit { CompanyId = revision.CompanyId, BranchId = revision.BranchId, EntityId = revision.Id, ActorId = Guid.Empty,
            Action = action, Result = "permitido", Created = now });

    private IQueryable<SolarProposalRevision> ShareableProposals(bool anonymous)
    {
        var revisions = (anonymous ? db.SolarProposalRevisions.IgnoreQueryFilters() : ProposalRevisions).AsNoTracking();
        var orders = (anonymous ? db.Orders.IgnoreQueryFilters() : VisibleOrders).AsNoTracking();
        var clients = (anonymous ? db.ClientUnits.IgnoreQueryFilters() : db.ClientUnits).AsNoTracking();
        var files = (anonymous ? db.IssuedStageDocuments.IgnoreQueryFilters() : db.IssuedStageDocuments).AsNoTracking();
        var today = Today;
        return from revision in revisions
               join order in orders on new { revision.CompanyId, revision.BranchId, Id = revision.OrderId }
                   equals new { order.CompanyId, order.BranchId, order.Id }
               join client in clients on new { order.CompanyId, order.BranchId, Id = order.ClientUnitId }
                   equals new { client.CompanyId, client.BranchId, client.Id }
               where !order.Archived && client.Active && revision.Active && revision.ValidUntil >= today
                   && revision.PublishedAt != null && revision.RegisteredEventId != null
                   && !revisions.Any(newer => newer.CompanyId == revision.CompanyId && newer.BranchId == revision.BranchId
                       && newer.ProposalId == revision.ProposalId && newer.OrderId == revision.OrderId && newer.Number > revision.Number
                       && newer.Active && newer.PublishedAt != null)
                   && files.Any(file => file.CompanyId == revision.CompanyId && file.BranchId == revision.BranchId
                       && file.OrderId == revision.OrderId && file.EventId == revision.RegisteredEventId && file.Kind == ProposalPdfKind)
               select revision;
    }

    private void RequireProposalShare()
    {
        RequireComparison();
        access.RequireAdmin();
    }

    private static DateOnly ShareExpiry(DateOnly proposalUntil, int? days)
    {
        var configured = Today.AddDays(days ?? SolarProposalDefaults.StandardLinkDays);
        return configured < proposalUntil ? configured : proposalUntil;
    }

    private IDataProtector ShareProtector(SolarProposalRevision revision) =>
        protection.CreateProtector("Tonni.EnergiaSolar.Proposta.Link.v1", revision.CompanyId.ToString("D"),
            revision.BranchId.ToString("D"), revision.Id.ToString("D"));
}
