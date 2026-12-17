using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstExposureReview(Guid WorkerId, Guid ReportId, Guid EmployerId, string ReportCode, string Title, int Published,
    Guid? EventId, string Status)
{
    public bool NeedsReview => Status != SstExposureReviews.Confirmed;
}

internal static class SstExposureReviews
{
    public const string Confirmed = "Revisão com aceite";
    public const string NoReceipt = "Sem aceite registrado";
    public const string EarlierRevision = "Aceite de revisão anterior";
    public const string Unreadable = "Aceite a conferir";

    public static Task<SstExposureReview[]> ReadAsync(TonniDb db, Access access, IDataProtectionProvider protection,
        IQueryable<Guid> workerIds, string environment, CancellationToken ct) =>
        ReadReportsAsync(db, access, protection, SstEsocialSources.PublishedPpps(db, access)
            .Where(report => report.WorkerId != null && workerIds.Contains(report.WorkerId.Value)), environment, ct);

    internal static async Task<SstExposureReview[]> ReadReportsAsync(TonniDb db, Access access, IDataProtectionProvider protection,
        IQueryable<SstTechnicalReport> reports, string environment, CancellationToken ct)
    {
        access.Require(Permission.Operations);
        access.Require(Permission.Clinical);
        access.Require(Permission.Reports);
        if (!SstEsocialProfiles.Environments.Contains(environment)) throw new InvalidData("Selecione o ambiente do S-2240.");
        var company = access.CompanyId;
        var branch = access.BranchId;
        var revisions = SstEsocialProfiles.Scope(db.SstTechnicalRevisions.AsNoTracking(), company, branch);
        var accepted = SstEsocialProfiles.Scope(db.SstEsocialEventRevisions.AsNoTracking(), company, branch)
            .Where(row => row.Status == SstEsocialEvents.Accepted && row.Receipt != "");
        var events = SstEsocialEvents.VisibleEvents(db, access).AsNoTracking()
            .Where(row => row.Kind == SstEsocialSources.Exposure && row.Environment == environment);
        var rows = await (from report in reports
                          where report.WorkerId != null
                          join published in revisions on new { ReportId = report.Id, Number = report.Published }
                              equals new { published.ReportId, published.Number }
                          join entry in events on new { SourceId = report.Id, EmployerId = report.ClientUnitId }
                              equals new { entry.SourceId, entry.EmployerId } into matchedEvents
                          from entry in matchedEvents.DefaultIfEmpty()
                          join receipt in accepted on (Guid?)entry.Id equals (Guid?)receipt.EventId into receipts
                          from receipt in receipts.DefaultIfEmpty()
                          orderby report.SequenceNumber descending
                          select new
                          {
                              ReportId = report.Id, Worker = report.WorkerId!.Value, Employer = report.ClientUnitId,
                              report.SequenceNumber, report.Title, report.Published, Evidence = published.Id,
                              EventId = (Guid?)entry.Id, ReceiptRevision = (Guid?)receipt.Id, Snapshot = receipt.SourceSnapshot
                          }).ToArrayAsync(ct);
        return rows.GroupBy(row => row.ReportId).Select(group =>
        {
            var report = group.First();
            var status = NoReceipt;
            foreach (var receipt in group)
            {
                if (receipt.ReceiptRevision is not Guid revision) continue;
                try
                {
                    var source = SstEsocialEvents.Snapshot(protection, new SstEsocialEventRevision
                    {
                        Id = revision, CompanyId = company, BranchId = branch, SourceSnapshot = receipt.Snapshot
                    });
                    if (source.Employer == report.Employer && source.Evidence == report.Evidence && source.Version == report.Published)
                    {
                        status = Confirmed;
                        break;
                    }
                    if (status != Unreadable) status = EarlierRevision;
                }
                catch (Exception error) when (error is CryptographicException or JsonException or MissingRecord)
                {
                    status = Unreadable;
                }
            }
            return new SstExposureReview(report.Worker, report.ReportId, report.Employer, RecordCode.Format(report.SequenceNumber, "LT"),
                report.Title, report.Published, report.EventId, status);
        }).ToArray();
    }
}
