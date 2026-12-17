using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarTermSeries(string? Prefix = null, int? NextNumber = null);

internal static class SolarTermNumbering
{
    public const int LastNumber = 999;

    private static IQueryable<SolarHandover> BranchDeliveries(TonniDb db, Guid company, Guid branch) =>
        db.SolarHandovers.Where(row => row.CompanyId == company && row.BranchId == branch);

    public static Task<string?> IssuedCodeAsync(TonniDb db, Guid company, Guid branch, Guid order, Guid source, CancellationToken ct) =>
        BranchDeliveries(db, company, branch).AsNoTracking().Where(row => row.OrderId == order && row.RegisteredEventId == source)
            .Select(row => row.TermCode).SingleOrDefaultAsync(ct);

    // The document issuer holds the filial lock until this assignment and the PDF are saved.
    public static async Task<string?> AssignAsync(TonniDb db, Guid company, Guid branch, Guid order, Guid source, CancellationToken ct)
    {
        var delivery = await BranchDeliveries(db, company, branch).SingleOrDefaultAsync(row => row.OrderId == order && row.RegisteredEventId == source, ct);
        if (delivery is null) return null;
        if (delivery.TermCode is not null) return delivery.TermCode;

        var json = await db.Branches.AsNoTracking().Where(row => row.CompanyId == company && row.Id == branch)
            .Select(row => row.SolarHandoverTermJson).SingleAsync(ct);
        var series = SolarEngineering.ParseHandoverTermSettings(json)?.Numbering;
        var used = await UsedAsync(db, company, branch, ct);
        delivery.TermCode = series?.Prefix is { } prefix
            ? InSeries(prefix, NextNumber(used, prefix, series.NextNumber ?? 1))
            : Automatic(used, delivery.Number);
        return delivery.TermCode;
    }

    public static async Task<HashSet<string>> UsedAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct)
    {
        var terms = await (from delivery in BranchDeliveries(db, company, branch).AsNoTracking()
                           join pdf in db.IssuedStageDocuments.AsNoTracking()
                               on new { delivery.CompanyId, delivery.BranchId, delivery.OrderId, Event = delivery.RegisteredEventId }
                               equals new { pdf.CompanyId, pdf.BranchId, pdf.OrderId, Event = (Guid?)pdf.EventId }
                           where pdf.Kind == SolarEngineering.HandoverTermKind
                           select new { delivery.TermCode, delivery.Number }).ToArrayAsync(ct);
        return terms.Select(row => row.TermCode ?? SolarEngineering.DeliveryCode(row.Number)).ToHashSet(StringComparer.Ordinal);
    }

    public static int NextNumber(IEnumerable<string> used, string prefix, int requested)
    {
        var issued = used.Where(code => code.StartsWith(prefix, StringComparison.Ordinal))
            .Select(code => int.Parse(code.AsSpan(2), CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();
        return Math.Max(issued + 1, requested);
    }

    private static string InSeries(string prefix, int number) => number <= LastNumber
        ? string.Create(CultureInfo.InvariantCulture, $"{prefix}{number:D3}")
        : throw new InvalidData("A série do termo de entrega está esgotada. Configure outro prefixo.");

    private static string Automatic(HashSet<string> used, ushort start)
    {
        for (var offset = 0; offset < ushort.MaxValue; offset++)
        {
            var number = (ushort)((start - 1 + offset) % ushort.MaxValue + 1);
            var code = SolarEngineering.DeliveryCode(number);
            if (!used.Contains(code)) return code;
        }
        throw new InvalidData("Os códigos automáticos de termo estão esgotados. Configure um prefixo.");
    }
}
