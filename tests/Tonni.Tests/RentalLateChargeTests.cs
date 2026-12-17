using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalLateChargesPreserveIssuedRatesAndReconcilePartialPaymentsAndReversals()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de encargos", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var client = await company.AddClientAsync(new("Cliente fictício de encargos", null, "Rua de Teste", "", ""), ct);
        var charges = new RentalLateCharges(db, admin, audit, product);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var cash = new WorkshopCash(db, admin, audit, product);
        var today = WorkshopPayables.Today;
        var due = today.AddDays(-10);
        var day = due.AddDays(5);
        var registration = new ReceivableInput(client, "Locação fictícia com encargos", "Encargos fictícios", null,
            due.AddDays(-10), due, 100m, Operation: Guid.NewGuid());

        Assert.Equal(new(0, 0, 0), await charges.ReadAsync(ct));
        var legacy = await receivables.SaveAsync(null, registration with { Description = "Cobrança anterior" }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => charges.SaveAsync(new(-1m, 0m), ct));
        await Assert.ThrowsAsync<InvalidData>(() => charges.SaveAsync(new(0.00001m, 3m), ct));
        Assert.Equal(new(2m, 3m, 1), await charges.SaveAsync(new(2m, 3m), ct));
        Assert.Null((await receivables.GetAsync(legacy, ct)).ChargeTerms);
        var title = await receivables.SaveAsync(null, registration with { Operation = Guid.NewGuid() }, ct);
        var before = await receivables.GetAsync(title, ct);
        Assert.Equal(new(today, 10, 100m, 2m, 1m), Assert.Single(before.Parts).Charges);

        await Assert.ThrowsAsync<ConcurrentEdit>(() => charges.SaveAsync(new(5m, 6m), ct));
        await charges.SaveAsync(new(5m, 6m, 1), ct);
        var newTitle = await receivables.SaveAsync(null, registration with { Operation = Guid.NewGuid(), Description = "Nova regra fictícia" }, ct);
        Assert.Equal(107m, Assert.Single((await receivables.GetAsync(newTitle, ct)).Parts).Charges!.Total);
        Assert.Equal(new(2m, 3m, 1), (await receivables.GetAsync(title, ct)).ChargeTerms);

        var penaltyOnly = new ReceivablePaymentInput(Guid.NewGuid(), before.Header.Version, day, 1m, "Pix", null);
        Assert.Equal(new(0m, 1m, 0m), (await receivables.PreviewPaymentAsync(title, penaltyOnly, ct)).Allocation);
        var first = await receivables.ReceiveAsync(title, penaltyOnly, ct);
        Assert.True((await receivables.ReceiveAsync(title, penaltyOnly, ct)).Repeated);
        var afterFirst = await receivables.GetAsync(title, ct);
        Assert.Equal(0m, afterFirst.Header.Received);
        await Assert.ThrowsAsync<InvalidData>(() => receivables.SetCancelledAsync(title, afterFirst.Header.Version, true, "Cancelar teste", ct));
        await Assert.ThrowsAsync<InvalidData>(() => receivables.PreviewPaymentAsync(title,
            penaltyOnly with { Version = afterFirst.Header.Version, ReceivedOn = day.AddDays(-1) }, ct));

        var partial = penaltyOnly with { Operation = Guid.NewGuid(), Version = afterFirst.Header.Version, Amount = 11.50m };
        Assert.Equal(new(10m, 1m, 0.50m), (await receivables.PreviewPaymentAsync(title, partial, ct)).Allocation);
        var second = await receivables.ReceiveAsync(title, partial, ct);
        var afterPartial = await receivables.GetAsync(title, ct);
        Assert.Equal(10m, afterPartial.Header.Received);
        Assert.Equal(new(today, 10, 90m, 0m, 0.45m), Assert.Single(afterPartial.Parts).Charges);
        var pastDue = Assert.Single(await receivables.AgingAsync(registration.Description, null, null, null, ct), row => row.Count > 0);
        Assert.Equal((90m, 0.45m), (pastDue.Balance, pastDue.LateCharges!.Value));
        var receipt = Encoding.Latin1.GetString((await receivables.ReceiptAsync(title, second.Id, ct)).Content);
        Assert.Contains("11,50", receipt);
        Assert.Contains("Principal:", receipt);
        Assert.Contains("Multa:", receipt);
        Assert.Contains("Juros:", receipt);

        var last = partial with { Operation = Guid.NewGuid(), Version = afterPartial.Header.Version, ReceivedOn = today, Amount = 90.45m };
        await Assert.ThrowsAsync<InvalidData>(() => receivables.ReceiveAsync(title, last with { Amount = 90.46m }, ct));
        await receivables.ReceiveAsync(title, last, ct);
        var settled = await receivables.GetAsync(title, ct);
        Assert.Equal(WorkshopPayables.Settled, settled.Header.Status);
        Assert.Equal(0m, Assert.Single(settled.Parts).Charges!.Total);

        var reversal = new PayableReversalInput(Guid.NewGuid(), settled.Header.Version, "Estorno fictício de multa");
        Assert.False((await receivables.ReverseAsync(title, first.Id, reversal, ct)).Repeated);
        Assert.True((await receivables.ReverseAsync(title, first.Id, reversal, ct)).Repeated);
        var reopened = await receivables.GetAsync(title, ct);
        Assert.Equal(new(0m, -1m, 0m), Assert.Single(reopened.Payments, item => item.Id == reversal.Operation).Allocation);
        Assert.Equal(100m, reopened.Header.Received);
        Assert.Equal(WorkshopPayables.Overdue, reopened.Header.Status);
        Assert.Equal(1m, Assert.Single(reopened.Parts).Charges!.Total);
        var open = await receivables.ListAsync(registration.Description, WorkshopPayables.Overdue, null, null, 1, 25, false, ct, byPart: true);
        Assert.Equal(title, Assert.Single(open).Id);
        var aged = Assert.Single(await receivables.AgingAsync(registration.Description, null, null, null, ct), row => row.Count > 0);
        Assert.Equal((0m, 1m), (aged.Balance, aged.LateCharges!.Value));
        await receivables.ReceiveAsync(title, last with { Operation = Guid.NewGuid(), Version = reopened.Header.Version, Amount = 1m }, ct);
        Assert.Equal(WorkshopPayables.Settled, (await receivables.GetAsync(title, ct)).Header.Status);
        var journal = await cash.ReportAsync(day, today, null, null, true, ct);
        Assert.Equal(102.95m, journal.Lines.Sum(line => line.Amount));

        var otherBranch = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var otherCharges = new RentalLateCharges(db, otherBranch, new(db, otherBranch), product);
        Assert.Equal(new(0m, 0m, 0), await otherCharges.ReadAsync(ct));
        var otherReceivables = new WorkshopReceivables(db, otherBranch, new(db, otherBranch), product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherReceivables.GetAsync(title, ct));
        var technician = await SignIn(db, "tecnico");
        var restricted = new RentalLateCharges(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(ct));
        await transaction.RollbackAsync(ct);
    }
}
