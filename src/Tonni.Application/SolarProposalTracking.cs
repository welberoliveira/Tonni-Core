using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarProposalTrackingSettings(string? GoogleAnalytics = null, string? TagManager = null,
    bool TagManagerWithoutScripts = false, string? MetaPixel = null, bool Enabled = false, int Version = 0);
public sealed record SolarProposalTrackingOverview(SolarProposalTrackingSettings Settings, int Views, int PdfRequests);
public sealed record SolarMeasurementChoice(SolarPublicProposal Proposal, string? Ticket, bool FallbackEnabled);
public sealed record SolarMeasurementFrame(SolarProposalTrackingSettings Configuration, string Event);

public sealed partial class SolarEngineering
{
    public const string TrackingSettingsPath = "/configuracao/rastreamento";
    public const string TrackingTitle = "Rastreamento de propostas";
    public const string MeasurementPath = "/medicao-proposta";
    public const string ViewMeasurementEvent = "proposta_visualizada";
    public const string PdfMeasurementEvent = "proposta_pdf_solicitado";
    private static readonly TimeSpan MeasurementLifetime = TimeSpan.FromMinutes(20);

    public async Task<SolarProposalTrackingOverview> TrackingOverviewAsync(CancellationToken ct)
    {
        Require(manage: true);
        var settings = await ReadTrackingSettingsAsync(Company, Branch, ct);
        var since = new DateTimeOffset(Today.AddDays(-29).ToDateTime(TimeOnly.MinValue), BrazilianOffset);
        var earliestConsent = since - MeasurementLifetime;
        var counts = await Within(db.SolarProposalMeasurements).AsNoTracking().Where(row => row.ConsentAt >= earliestConsent)
            .GroupBy(_ => 1).Select(group => new { Views = group.Count(row => row.ViewAt >= since), Pdf = group.Count(row => row.PdfAt >= since) })
            .SingleOrDefaultAsync(ct);
        return new(settings, counts?.Views ?? 0, counts?.Pdf ?? 0);
    }

    public async Task<SolarProposalTrackingSettings> SaveTrackingSettingsAsync(SolarProposalTrackingSettings input, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var unit = await db.Branches.SingleOrDefaultAsync(row => row.CompanyId == Company && row.Id == Branch && row.Active, ct)
            ?? throw new MissingRecord();
        var current = TrackingSettings(unit.SolarProposalTrackingJson);
        CheckVersion(current.Version, input.Version);
        var analytics = TrackingId(input.GoogleAnalytics, "G-", "Identificador do Google Analytics");
        var manager = TrackingId(input.TagManager, "GTM-", "Identificador do Google Tag Manager");
        var pixel = TrackingId(input.MetaPixel, null, "Identificador do Pixel da Meta");
        if (input.Enabled && analytics is null && manager is null && pixel is null)
            throw new InvalidData("Informe pelo menos um identificador para ativar o rastreamento.");
        if (input.TagManagerWithoutScripts && manager is null)
            throw new InvalidData("Informe o identificador do Google Tag Manager para habilitar a opção sem JavaScript.");
        var settings = new SolarProposalTrackingSettings(analytics, manager, input.TagManagerWithoutScripts, pixel, input.Enabled, current.Version + 1);
        unit.SolarProposalTrackingJson = JsonSerializer.Serialize(settings);
        unit.Version++;
        audit.Log(unit.Id, "solar.proposta_medicao_configurar");
        await db.SaveChangesAsync(ct);
        return settings;
    }

    public Task<SolarMeasurementChoice> ChooseProposalMeasurementAsync(string? code, bool agreed, string? previous, CancellationToken ct) =>
        WithPublicProposalAsync(code, null, async (revision, number, token) =>
        {
            var settings = await ReadTrackingSettingsAsync(revision.CompanyId, revision.BranchId, token);
            var proposal = PublicProposal(revision, number, settings);
            var now = DateTimeOffset.UtcNow;
            if (MeasurementId(previous) is Guid existing)
            {
                var prior = await PublicMeasurement(existing).SingleOrDefaultAsync(row => row.RevisionId == revision.Id
                    && row.CompanyId == revision.CompanyId && row.BranchId == revision.BranchId, token);
                if (prior is { RevokedAt: null })
                {
                    prior.RevokedAt = now;
                    AuditPublicProposal(revision, "solar.proposta_medicao_revogar", now);
                }
            }
            if (!agreed || !settings.Enabled) return new SolarMeasurementChoice(proposal, null, false);
            var consent = new SolarProposalMeasurement
            {
                CompanyId = revision.CompanyId, BranchId = revision.BranchId, OrderId = revision.OrderId, RevisionId = revision.Id,
                LinkHash = revision.ShareHash!, SettingsVersion = settings.Version, ConsentAt = now, ValidUntil = now + MeasurementLifetime
            };
            db.SolarProposalMeasurements.Add(consent);
            AuditPublicProposal(revision, "solar.proposta_medicao_permitir", now);
            var ticket = MeasurementProtector().Protect(consent.Id.ToString("D"), MeasurementLifetime);
            return new(proposal, ticket, settings.TagManagerWithoutScripts);
        }, ct, shared: false);

    public async Task<SolarMeasurementFrame?> UseProposalMeasurementAsync(string? ticket, string? eventName, bool fallback, CancellationToken ct)
    {
        if (MeasurementId(ticket) is not Guid id || eventName is not (ViewMeasurementEvent or PdfMeasurementEvent)
            || (fallback && eventName != ViewMeasurementEvent)) return null;
        var link = await PublicMeasurement(id).AsNoTracking().Select(row => row.LinkHash).SingleOrDefaultAsync(ct);
        if (link is null) return null;
        try
        {
            return await WithPublicProposalHashAsync<SolarMeasurementFrame?>(link, null, async (revision, _, token) =>
            {
                var row = await PublicMeasurement(id).SingleOrDefaultAsync(item => item.CompanyId == revision.CompanyId
                    && item.BranchId == revision.BranchId && item.OrderId == revision.OrderId && item.RevisionId == revision.Id, token);
                var now = DateTimeOffset.UtcNow;
                if (row is null || row.RevokedAt.HasValue || row.ValidUntil <= now) return null;
                var settings = await ReadTrackingSettingsAsync(revision.CompanyId, revision.BranchId, token);
                if (!settings.Enabled || settings.Version != row.SettingsVersion || (fallback && !settings.TagManagerWithoutScripts)) return null;
                if (eventName == ViewMeasurementEvent)
                {
                    if (row.ViewAt is not null) return null;
                    row.ViewAt = now;
                }
                else
                {
                    if (row.PdfAt is not null) return null;
                    row.PdfAt = now;
                }
                return new SolarMeasurementFrame(settings, eventName);
            }, ct, shared: false);
        }
        catch (MissingRecord) { return null; }
    }

    private IQueryable<SolarProposalMeasurement> PublicMeasurement(Guid id) =>
        db.SolarProposalMeasurements.IgnoreQueryFilters().Where(row => row.Id == id);

    private async Task<SolarProposalTrackingSettings> ReadTrackingSettingsAsync(Guid company, Guid branch, CancellationToken ct)
    {
        var json = await db.Branches.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company && row.Id == branch && row.Active)
            .Select(row => row.SolarProposalTrackingJson).SingleOrDefaultAsync(ct);
        return TrackingSettings(json);
    }

    private static SolarProposalTrackingSettings TrackingSettings(string? json) => json is null
        ? new() : JsonSerializer.Deserialize<SolarProposalTrackingSettings>(json) ?? new();

    private static string? TrackingId(string? value, string? prefix, string field)
    {
        var clean = CompanyService.Text(value, field, 30, false).ToUpperInvariant();
        if (clean.Length == 0) return null;
        if (prefix is null && clean is { Length: >= 5 and <= 25 } && clean.All(char.IsAsciiDigit)) return clean;
        if (prefix is not null && clean.StartsWith(prefix, StringComparison.Ordinal) && clean.Length > prefix.Length + 2
            && clean.Skip(prefix.Length).All(char.IsAsciiLetterOrDigit)) return clean;
        throw new InvalidData($"Informe um valor válido em {field}.");
    }

    private Guid? MeasurementId(string? ticket)
    {
        if (product.Slug != "energia-solar" || ticket is not { Length: > 0 and <= 1024 }) return null;
        try { return Guid.TryParseExact(MeasurementProtector().Unprotect(ticket), "D", out var id) ? id : null; }
        catch (CryptographicException) { return null; }
    }

    private ITimeLimitedDataProtector MeasurementProtector() =>
        protection.CreateProtector("Tonni.EnergiaSolar.Proposta.Medicao.v1").ToTimeLimitedDataProtector();
}
