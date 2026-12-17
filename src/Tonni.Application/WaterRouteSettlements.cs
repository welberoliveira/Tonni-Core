using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterSettlementInput(Guid Operation, DateOnly? Cutoff, string? Cash, string? Pix, string? Card,
    string? Other, string? OnAccount, string? Note);
public sealed record WaterSettlementLine(string Method, decimal Receipts, decimal Reversals, decimal Expected, decimal? Declared = null)
{
    public decimal? Difference => Declared - Expected;
}
public sealed record WaterSettlementOrder(int Position, Guid Id, string Code, string Client, decimal Delivered,
    Guid? ReceivableId, string? Receivable, decimal Billed, decimal Received, decimal Outstanding, string Status, bool BillingPending);
public sealed record WaterSettlementMovement(Guid Id, string Code, string Order, string Receivable, DateOnly Day, string Method, decimal Amount);
public sealed record WaterSettlementReport(string Route, DateOnly RouteDay, string Courier, string Company, string Branch, DateOnly Cutoff,
    decimal Delivered, decimal Billed, decimal Received, decimal Outstanding, int PendingBilling,
    IReadOnlyList<WaterSettlementOrder> Orders, IReadOnlyList<WaterSettlementLine> Methods, IReadOnlyList<WaterSettlementMovement> Movements,
    string? Note = null);
public sealed record WaterSettlementPreview(WaterSettlementReport Report, int Revision, string Fingerprint, bool CanConfirm);
public sealed record WaterSettlementRevision(int Revision, DateOnly Cutoff, DateTimeOffset ClosedAt, string Author,
    DateTimeOffset? ReopenedAt, string? ReopenedBy, string? ReopenReason);
public sealed record WaterSettlementDocument(WaterSettlementRevision Revision, WaterSettlementReport Report,
    [property: System.Text.Json.Serialization.JsonIgnore] int? WaterBrandVersion = null);
public sealed record WaterSettlementView(WaterRouteRow Route, WaterSettlementReport? Live, WaterSettlementDocument? Document,
    IReadOnlyList<WaterSettlementRevision> History, bool MayClose, bool MayReopen);

public sealed class WaterRouteSettlements(TonniDb db, Access access, AccessService audit, WaterDeliveryRouting routes)
{
    public const string Title = "Conciliação financeira da rota";
    private static readonly string[] PaymentMethods = ["Dinheiro", "Pix", "Cartão", "Outros meios"];

    public static bool CanRead(Product product, AllowedUnit unit) => product.Slug == "agua-e-gas"
        && unit.Can(Permission.Operations) && unit.Can(Permission.Finance);

    private IQueryable<WaterRouteSettlement> Records => db.WaterRouteSettlements.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private void Require(bool manage = false)
    {
        routes.Require(manage);
        access.Require(Permission.Finance);
    }

    public async Task<WaterSettlementView> ViewAsync(Guid route, int? revision, CancellationToken ct)
    {
        Require();
        var routeDetail = await routes.DetailAsync(route, ct);
        var history = await HistoryAsync(route, ct);
        var selected = revision ?? history.FirstOrDefault(row => !row.ReopenedAt.HasValue)?.Revision;
        if (selected.HasValue)
        {
            var record = await FindAsync(route, selected.Value, track: false, ct);
            await SaveAuditAsync(record.Id, "agua.rota_caixa_consultar", ct);
            return new(routeDetail.Route, null, Document(record), history, false,
                access.Unit.Administrator && !record.ReopenedAt.HasValue);
        }
        var report = routeDetail.Route.Completed.HasValue ? await ReadReportAsync(routeDetail, WaterPricing.Today, ct) : null;
        await SaveAuditAsync(route, "agua.rota_caixa_consultar", ct);
        return new(routeDetail.Route, report, null, history, access.Unit.Administrator && report is not null, false);
    }

    public async Task<WaterSettlementPreview> PreviewAsync(Guid route, WaterSettlementInput input, CancellationToken ct)
    {
        Require(manage: true);
        var routeDetail = await routes.DetailAsync(route, ct);
        return await BuildPreviewAsync(routeDetail, input, ct);
    }

    public async Task<int> CloseAsync(Guid route, WaterSettlementInput input, string? fingerprint, CancellationToken ct)
    {
        await LockAsync(ct);
        if (fingerprint?.Length != 64 || input.Operation == Guid.Empty)
            throw new InvalidData("Gere a prévia da conciliação antes de fechar a rota.");
        var routeDetail = await routes.DetailAsync(route, ct);
        var replay = await Records.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (replay is not null)
        {
            if (replay.RouteId == route && replay.AuthorId == access.User.Id && replay.Fingerprint == fingerprint && replay.Cutoff == input.Cutoff)
            {
                var previous = Document(replay).Report;
                if (previous.Note == Note(input) && previous.Methods.Select(row => row.Declared).SequenceEqual(DeclaredValues(input))) return replay.Revision;
            }
            throw new ConcurrentEdit("Identificador já utilizado em outra conciliação.");
        }
        var preview = await BuildPreviewAsync(routeDetail, input, ct);
        if (fingerprint != preview.Fingerprint) throw new ConcurrentEdit("Os valores ou os recebimentos mudaram. Gere uma nova prévia.");
        if (preview.Report.PendingBilling > 0) throw new InvalidData("Conclua o recebimento de todos os pedidos da rota antes de fechar.");
        if (!preview.CanConfirm) throw new InvalidData("Informe o motivo das diferenças antes de confirmar a conciliação.");
        db.WaterRouteSettlements.Add(new WaterRouteSettlement
        {
            Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId, RouteId = route,
            AuthorId = access.User.Id, Author = access.User.Name, Revision = preview.Revision, Cutoff = preview.Report.Cutoff,
            ClosedAt = DateTimeOffset.UtcNow, Fingerprint = fingerprint, Snapshot = JsonSerializer.Serialize(preview.Report),
            WaterBrandVersion = await WaterDocumentBrand.CurrentVersionAsync(db, access.CompanyId, ct)
        });
        await SaveAuditAsync(input.Operation, "agua.rota_caixa_fechar", ct);
        return preview.Revision;
    }

    public async Task ReopenAsync(Guid route, int revision, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var explanation = CompanyService.Text(reason, "Motivo da reabertura", 350);
        await routes.DetailAsync(route, ct);
        var record = await FindAsync(route, revision, track: true, ct);
        if (record.ReopenedAt.HasValue)
        {
            if (record.ReopenedById == access.User.Id && record.ReopenReason == explanation) return;
            throw new ConcurrentEdit("Esta revisão já foi reaberta.");
        }
        record.ReopenedAt = DateTimeOffset.UtcNow;
        record.ReopenedById = access.User.Id;
        record.ReopenedBy = access.User.Name;
        record.ReopenReason = explanation;
        await SaveAuditAsync(record.Id, "agua.rota_caixa_reabrir", ct);
    }

    public async Task<WaterSettlementDocument> ExportAsync(Guid route, int revision, CancellationToken ct)
    {
        Require();
        await routes.DetailAsync(route, ct);
        var record = await FindAsync(route, revision, track: false, ct);
        await SaveAuditAsync(record.Id, "agua.rota_caixa_exportar", ct);
        return Document(record);
    }

    public Task<ReportBrand?> ClosingBrandAsync(WaterSettlementDocument closing, CancellationToken ct)
    {
        Require();
        return WaterDocumentBrand.ForVersionAsync(db, access.CompanyId, closing.WaterBrandVersion, closing.Report.Company, ct);
    }

    private async Task<WaterSettlementPreview> BuildPreviewAsync(WaterRouteDetail route, WaterSettlementInput input, CancellationToken ct)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação de conciliação.");
        if (input.Cutoff is not DateOnly day) throw new InvalidData("Informe a data de conferência.");
        var history = await HistoryAsync(route.Route.Id, ct);
        if (history.Any(row => !row.ReopenedAt.HasValue)) throw new ConcurrentEdit("Já existe um fechamento ativo para esta rota.");
        var declared = DeclaredValues(input);
        var note = Note(input);
        var report = await ReadReportAsync(route, day, ct);
        report = report with { Methods = report.Methods.Select((row, index) => row with { Declared = declared[index] }).ToArray(), Note = note };
        var revision = (history.FirstOrDefault()?.Revision ?? 0) + 1;
        var fingerprint = AccessService.Hash(JsonSerializer.Serialize(new { route.Route.Id, route.Route.Version, input.Operation, revision, report }));
        var canConfirm = report.PendingBilling == 0 && (note.Length > 0 || report.Methods.All(row => row.Difference == 0));
        return new(report, revision, fingerprint, canConfirm);
    }

    private async Task<WaterSettlementReport> ReadReportAsync(WaterRouteDetail route, DateOnly cutoff, CancellationToken ct)
    {
        if (route.Route.Completed is not { } done) throw new InvalidData("Conclua as entregas da rota antes de conferir o caixa.");
        if (cutoff < ClimateAgenda.LocalDay(done) || cutoff > WaterPricing.Today)
            throw new InvalidData("Escolha uma data entre a conclusão da rota e hoje.");
        var deliveredStops = route.Stops.Where(row => row.Delivered).ToArray();
        var ids = deliveredStops.Select(row => row.OrderId).ToArray();
        var (company, branch) = (access.CompanyId, access.BranchId);
        var delivered = await db.Orders.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && ids.Contains(row.Id))
            .Select(row => new { row.Id, row.Amount }).ToDictionaryAsync(row => row.Id, row => row.Amount, ct);
        var titles = await db.WorkshopReceivables.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
                && row.OrderId.HasValue && ids.Contains(row.OrderId.Value) && row.IssuedOn <= cutoff)
            .Select(row => new { row.Id, row.OrderId, row.Amount, row.SequenceNumber, row.CancelledAt }).ToArrayAsync(ct);
        var ordersByTitle = titles.ToDictionary(row => row.Id, row => deliveredStops.Single(stop => stop.OrderId == row.OrderId));
        var titleCodes = titles.ToDictionary(row => row.Id, row => RecordCode.Format(row.SequenceNumber, WorkshopReceivables.Prefix));
        var titleIds = titles.Select(row => row.Id).ToArray();
        var payments = await db.WorkshopReceiptPayments.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
                && titleIds.Contains(row.ReceivableId) && row.ReceivedOn <= cutoff)
            .OrderBy(row => row.ReceivedOn).ThenBy(row => row.Created).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.SequenceNumber, row.ReceivableId, row.ReceivedOn, row.Method, row.Amount }).ToArrayAsync(ct);
        var byTitle = payments.ToLookup(row => row.ReceivableId);
        var byOrder = titles.ToDictionary(row => row.OrderId!.Value);
        var orders = deliveredStops.Select(stop =>
        {
            var total = delivered[stop.OrderId];
            var title = byOrder.GetValueOrDefault(stop.OrderId);
            var received = title is null ? 0 : byTitle[title.Id].Sum(row => row.Amount);
            var cancelled = title?.CancelledAt is { } cancellation && ClimateAgenda.LocalDay(cancellation) <= cutoff;
            var billed = title is null || cancelled ? 0 : title.Amount;
            var outstanding = billed - received;
            var pending = title is null || cancelled || billed != total || received < 0 || outstanding < 0;
            var status = title is null ? "Sem recebível na data" : cancelled ? "Recebível cancelado" : pending ? "Valores divergentes"
                : outstanding > 0 ? "Em aberto" : "Quitado";
            return new WaterSettlementOrder(stop.Position, stop.OrderId, stop.Order, stop.Client, total, title?.Id,
                title is null ? null : titleCodes[title.Id], billed, received, outstanding, status, pending);
        }).ToArray();
        var movements = payments.Select(row => new WaterSettlementMovement(row.Id, RecordCode.Format(row.SequenceNumber, WorkshopReceivables.ReceiptPrefix),
            ordersByTitle[row.ReceivableId].Order, titleCodes[row.ReceivableId], row.ReceivedOn, row.Method, row.Amount)).ToArray();
        var methods = PaymentMethods.Select(method =>
        {
            var selected = movements.Where(row => MethodGroup(row.Method) == method).ToArray();
            return new WaterSettlementLine(method, selected.Where(row => row.Amount > 0).Sum(row => row.Amount),
                -selected.Where(row => row.Amount < 0).Sum(row => row.Amount), selected.Sum(row => row.Amount));
        });
        var outstandingTotal = orders.Sum(row => row.Outstanding);
        return new(route.Route.Code, route.Route.Day, route.Route.Courier, access.Unit.Company, access.Unit.Branch, cutoff,
            orders.Sum(row => row.Delivered), orders.Sum(row => row.Billed), movements.Sum(row => row.Amount), outstandingTotal,
            orders.Count(row => row.BillingPending), orders, [.. methods, new("A prazo", 0, 0, outstandingTotal)], movements);
    }

    private Task<WaterSettlementRevision[]> HistoryAsync(Guid route, CancellationToken ct) => Records.AsNoTracking()
        .Where(row => row.RouteId == route).OrderByDescending(row => row.Revision)
        .Select(row => new WaterSettlementRevision(row.Revision, row.Cutoff, row.ClosedAt, row.Author, row.ReopenedAt, row.ReopenedBy, row.ReopenReason)).ToArrayAsync(ct);

    private async Task<WaterRouteSettlement> FindAsync(Guid route, int revision, bool track, CancellationToken ct) =>
        await (track ? Records : Records.AsNoTracking()).SingleOrDefaultAsync(row => row.RouteId == route && row.Revision == revision, ct)
        ?? throw new MissingRecord();

    private static WaterSettlementDocument Document(WaterRouteSettlement row) => new(
        new(row.Revision, row.Cutoff, row.ClosedAt, row.Author, row.ReopenedAt, row.ReopenedBy, row.ReopenReason),
        JsonSerializer.Deserialize<WaterSettlementReport>(row.Snapshot) ?? throw new InvalidOperationException("Conciliação sem relatório."),
        row.WaterBrandVersion);

    private async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task SaveAuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private static string MethodGroup(string method) => PaymentMethods.Take(3)
        .FirstOrDefault(known => known.Equals(method, StringComparison.OrdinalIgnoreCase)) ?? PaymentMethods[3];

    private static string Note(WaterSettlementInput input) => CompanyService.Text(input.Note, "Motivo das diferenças", 450, false);

    private static decimal?[] DeclaredValues(WaterSettlementInput input) =>
        [Money(input.Cash, "Dinheiro"), Money(input.Pix, "Pix"), Money(input.Card, "Cartão"), Money(input.Other, "Outros meios", optional: true),
         Money(input.OnAccount, "A prazo")];

    private static decimal Money(string? text, string field, bool optional = false)
    {
        if (optional && string.IsNullOrWhiteSpace(text)) return 0;
        if (!decimal.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || amount > 99_999_999_999_999m || decimal.Round(amount, 2) != amount)
            throw new InvalidData($"Informe um valor válido em {field}, com até duas casas decimais.");
        return amount;
    }
}
