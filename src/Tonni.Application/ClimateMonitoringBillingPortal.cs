using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateMonitoringBilling
{
    public static string PortalPath(Guid client) => $"{ClimateCustomerSpace.Path}/{client:D}/cobrancas-monitoramento";

    public async Task<ClimateMonitoringBillingPortal> PortalAsync(Guid client, string? token, CancellationToken ct)
    {
        await using var transaction = await BeginAsync(ct);
        var (member, header) = await space.RequireSessionAsync(client, token, false, ct);
        if (member.PlaceId.HasValue) throw new AccessDenied();
        var rows = await Directory(member.CompanyId, member.BranchId).Where(row => row.ClientId == client && row.PayerId == member.Id)
            .OrderByDescending(row => row.Number).Take(25).ToArrayAsync(ct);
        var details = new List<ClimateMonitoringBillingDetail>();
        foreach (var row in rows) details.Add(await DetailsAsync(member.CompanyId, member.BranchId, row, ct));
        AuditPortal(member, client, "clima.monitoramento_cobranca_portal");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new(header, details);
    }

    public async Task RespondAsync(Guid client, string? token, Guid id, int version, string? decision, bool consent, CancellationToken ct)
    {
        await using var transaction = await BeginAsync(ct);
        var (member, _) = await space.RequireSessionAsync(client, token, true, ct);
        if (member.PlaceId.HasValue) throw new AccessDenied();
        var row = await Scoped(db.ClimateMonitoringSubscriptions, member.CompanyId, member.BranchId).SingleOrDefaultAsync(item =>
            item.Id == id && item.PayerAccessId == member.Id && item.ClientUnitId == client, ct) ?? throw new MissingRecord();
        if (row.Version != version || row.EndedAt.HasValue) throw new ConcurrentEdit("A proposta mudou. Confira os valores e a situação atual.");
        if (decision == "aceitar" && !row.AcceptedAt.HasValue)
        {
            if (!consent) throw new InvalidData("Confirme que aceita pagar diretamente ao Tonni o valor mensal pelos pontos selecionados.");
            var current = AvailablePoints(row.CompanyId, row.BranchId, client, id);
            var rows = Scoped(db.ClimateMonitoringSubscriptionPoints, row.CompanyId, row.BranchId).Where(point => point.SubscriptionId == id);
            if (await current.CountAsync(point => rows.Any(item => item.SensorId == point.Id), ct) != row.PointCount)
                throw new ConcurrentEdit("Os pontos mudaram. Solicite ao prestador uma proposta atualizada.");
            row.AcceptedAt = clock.GetUtcNow();
            row.FirstPeriod = ClimateMonitoringInvoices.PeriodAt(row.AcceptedAt.Value).AddMonths(1);
            row.Version++;
        }
        else if (decision == "recusar" && !row.AcceptedAt.HasValue) Close(row, version, Declined);
        else if (decision == "encerrar" && row.AcceptedAt.HasValue && consent) Close(row, version, Closed);
        else throw new InvalidData("Confira a ação e confirme a decisão para esta cobrança.");
        AuditPortal(member, row.Id, "clima.monitoramento_cobranca_" + decision);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    public async Task<ClimateMonitoringPayment> PaymentAsync(Guid client, string? token, Guid invoice, CancellationToken ct)
    {
        await using var transaction = await BeginAsync(ct);
        var (member, _) = await space.RequireSessionAsync(client, token, false, ct);
        if (member.PlaceId.HasValue) throw new AccessDenied();
        var file = await (from item in Scoped(db.ClimateMonitoringInvoices, member.CompanyId, member.BranchId).AsNoTracking()
                          join row in Scoped(db.ClimateMonitoringSubscriptions, member.CompanyId, member.BranchId).AsNoTracking()
                              on item.SubscriptionId equals row.Id
                          where item.Id == invoice && row.PayerAccessId == member.Id && row.ClientUnitId == client && row.AcceptedAt != null
                          select item).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var view = ClimateMonitoringInvoices.View(file, clock.GetUtcNow());
        var payload = view.Status == ClimateMonitoringInvoices.Open ? ClimateMonitoringInvoices.Payload(protection, file) : null;
        AuditPortal(member, invoice, "clima.monitoramento_fatura_consultar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new(view, payload);
    }

    private void AuditPortal(ClimateCustomerAccess member, Guid id, string action) => db.Audit.Add(new Audit
    {
        CompanyId = member.CompanyId, BranchId = member.BranchId, EntityId = id, ActorId = member.Id, Action = action,
        Result = "permitido", Created = clock.GetUtcNow()
    });
}
