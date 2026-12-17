using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AccountNotice(string Kind, Guid Id, string Subject, string Branch, DateTimeOffset Received, string Path, bool Read = false);

public sealed class AccountNotices(TonniDb db, Access access, WorkService work, RentalReminders? rental = null, SstArchive? archive = null)
{
    public async Task<IReadOnlyList<AccountNotice>> ListAsync(string? status, CancellationToken ct)
    {
        var unit = access.Unit;
        if (status is not (null or "" or "nao-lidas" or "lidas")) throw new InvalidData("Selecione uma situação válida.");
        var recent = DateTimeOffset.UtcNow.AddDays(-90);
        var items = new List<AccountNotice>();
        if (unit.Can(Permission.Support))
        {
            var replies = await (from reply in db.Messages.AsNoTracking()
                join ticket in db.Tickets.AsNoTracking() on reply.TicketId equals ticket.Id
                where reply.CompanyId == unit.CompanyId && reply.BranchId == unit.BranchId
                    && ticket.AuthorId == access.User.Id && reply.Support && reply.Created >= recent
                orderby reply.Created descending, reply.Id
                select new { reply.Id, reply.TicketId, reply.Created, ticket.Subject }).Take(150).ToListAsync(ct);
            items.AddRange(replies.Select(reply => new AccountNotice("suporte", reply.Id, "Resposta do Suporte Técnico · " + reply.Subject,
                unit.Branch, reply.Created, $"/chamados/{reply.TicketId:D}")));
        }
        if (db.ProductSlug == "climatizacao" ? ClimatePermissions.CanOrder(unit, ClimatePermissions.OrdersRead) : unit.Can(Permission.Operations))
            items.AddRange(await work.AccountWorkNoticesAsync(recent, ct));
        if (rental is not null && db.ProductSlug == "locacao") items.AddRange(await rental.PanelNoticesAsync(recent, ct));
        if (archive is not null && db.ProductSlug == "sst" && SstArchive.CanUse(unit)) items.AddRange(await archive.DocumentNoticesAsync(recent, ct));
        if (items.Count == 0) return [];
        var ids = items.Select(item => item.Id).Distinct().ToArray();
        var read = (await db.NoticeReads.AsNoTracking().Where(row => row.BranchId == unit.BranchId && ids.Contains(row.SourceId))
            .Select(row => new { row.Kind, row.SourceId }).ToListAsync(ct)).Select(row => (row.Kind, row.SourceId)).ToHashSet();
        return items.Select(item => item with { Read = read.Contains((item.Kind, item.Id)) })
            .Where(item => status == "lidas" ? item.Read : status != "nao-lidas" || !item.Read)
            .OrderByDescending(item => item.Received).ThenBy(item => item.Id).ToArray();
    }

    public async Task MarkAsync(string? kind, Guid? id, CancellationToken ct)
    {
        var unit = access.Unit;
        if (!await DbScope.LockActiveBranchAsync(db, unit.CompanyId, unit.BranchId, ct)) throw new MissingRecord();
        var visible = await ListAsync(null, ct);
        if (id.HasValue)
        {
            var match = visible.SingleOrDefault(item => item.Kind == kind && item.Id == id.Value) ?? throw new MissingRecord();
            visible = [match];
        }
        var sql = $"SELECT * FROM `{db.Table("aviso_leitura")}` WHERE account_id = {{0}} AND company_id = {{1}} AND branch_id = {{2}} FOR SHARE";
        var committed = (await db.NoticeReads.FromSqlRaw(sql, access.User.Id.ToString(), unit.CompanyId.ToString(), unit.BranchId.ToString())
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).Select(row => (row.Kind, row.SourceId)).ToHashSet();
        var now = DateTimeOffset.UtcNow;
        db.NoticeReads.AddRange(visible.Where(item => !committed.Contains((item.Kind, item.Id))).Select(item => new NoticeRead
        {
            AccountId = access.User.Id, CompanyId = unit.CompanyId, BranchId = unit.BranchId, Kind = item.Kind, SourceId = item.Id, ReadAt = now
        }));
        await db.SaveChangesAsync(ct);
    }
}

public sealed partial class WorkService
{
    internal async Task<IReadOnlyList<AccountNotice>> AccountWorkNoticesAsync(DateTimeOffset recent, CancellationToken ct)
    {
        var unit = access.Unit;
        var user = access.User.Id;
        var headquarters = access.CanManageCompany;
        var layouts = await LayoutsAsync(ct);
        bool Allowed(int version, string stage) => layouts.TryGetValue(version, out var stages)
            && stages.Any(item => item.Key == stage && CanViewStage(unit, item));
        var orders = Visible().AsNoTracking();
        var reviews = await (from review in db.WorkApprovals.AsNoTracking()
            join order in orders on review.OrderId equals order.Id
            where review.CompanyId == unit.CompanyId && review.BranchId == unit.BranchId
                && ((review.RequesterId == user && review.Decided >= recent)
                    || (unit.Administrator && review.RequesterId != user && review.Approved == null && review.Requested >= recent
                        && (headquarters || !review.Headquarters) && order.Closed == null && !order.Archived))
            orderby (review.Decided ?? review.Requested) descending, review.Id
            select new { review.Id, review.OrderId, review.Requested, review.Decided, review.Approved, review.Stage, order.WorkflowVersion, order.Title })
            .Take(150).ToListAsync(ct);
        var confirmations = await (from item in db.WorkEvents.AsNoTracking()
            join order in orders on item.OrderId equals order.Id
            where item.CompanyId == unit.CompanyId && item.BranchId == unit.BranchId && item.ActorId == user
                && !item.Held && !item.Clinical && item.Created >= recent && item.Evidence.Contains("\"field\":")
            orderby item.Created descending, item.Id
            select new { item.Id, item.OrderId, order.Title, order.WorkflowVersion, item.Stage, item.Created }).Take(150).ToListAsync(ct);
        return [
            .. reviews.Where(item => Allowed(item.WorkflowVersion, item.Stage)).Select(item => new AccountNotice(
                item.Approved is null ? "aprovar" : "decisao", item.Id,
                (item.Approved is null ? "Aprovação aguardando revisão" : item.Approved.Value ? "Etapa aprovada" : "Etapa devolvida") + " · " + item.Title,
                unit.Branch, item.Decided ?? item.Requested, $"/ordens/{item.OrderId:D}")),
            .. confirmations.Where(item => Allowed(item.WorkflowVersion, item.Stage)).Select(item => new AccountNotice("campo", item.Id,
                "Etapa de campo registrada · " + item.Title, unit.Branch, item.Created, $"/ordens/{item.OrderId:D}"))
        ];
    }
}
