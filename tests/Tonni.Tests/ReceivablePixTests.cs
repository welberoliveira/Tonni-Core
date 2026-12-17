using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Theory]
    [InlineData("agua-e-gas", "Tonni.AguaGas.Pix.v1", "Tonni.Extintores.Pix.v1")]
    [InlineData("extintores", "Tonni.Extintores.Pix.v1", "Tonni.AguaGas.Pix.v1")]
    public async Task ReceivablePixUsesOutstandingInstallmentsAndOnlyReceiptChangesTheCashJournal(string slug, string scope, string otherScope)
    {
        var product = Products.Find(slug)!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var pix = new ReceivablePix(db, admin, audit, product, receipts, protection);
        var today = WorkshopPayables.Today;
        var marker = "QA-PIX-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new(marker, null, "Endereço fictício", "", ""), ct);
        var title = await receipts.SaveAsync(null, new(client, marker, null, null, today, today, 160m,
            Parts: [new(today, 105.52m), new(today.AddDays(10), 54.48m)], Operation: Guid.NewGuid()), ct);
        var setup = await pix.SettingsAsync(ct);
        const string key = "qa-pix@example.invalid";
        var input = new ReceivablePixSettingsInput("EMAIL", key, "Recebedor fictício", "Belo Horizonte", true, setup.Version);
        await Assert.ThrowsAsync<InvalidData>(() => pix.SaveSettingsAsync(input with { Key = "chave com espaço" }, ct));
        await pix.SaveSettingsAsync(input, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pix.SaveSettingsAsync(input, ct));
        var settings = await pix.SettingsAsync(ct);
        Assert.True(settings.Enabled);
        Assert.Equal("Recebedor ficticio", settings.Receiver);
        var persisted = await db.ReceivablePixSettings.AsNoTracking().SingleAsync(row => row.BranchId == admin.BranchId, ct);
        Assert.DoesNotContain(key, persisted.ProtectedKey);
        var company = admin.CompanyId.ToString("D");
        var branchKey = admin.BranchId.ToString("D");
        Assert.Equal(key, protection.CreateProtector(scope, company, branchKey, "configuracao").Unprotect(persisted.ProtectedKey));
        Assert.Throws<System.Security.Cryptography.CryptographicException>(() =>
            protection.CreateProtector(otherScope, company, branchKey, "configuracao").Unprotect(persisted.ProtectedKey));
        var initial = (await receipts.GetAsync(title, ct)).Header;
        var request = new ReceivablePixRequest(1, initial.Version, settings.Version);
        await Assert.ThrowsAsync<MissingRecord>(() => pix.IssueAsync(title, request with { PartNumber = 7 }, ct));
        var charge = await pix.IssueAsync(title, request, ct);
        Assert.Equal(charge, await pix.IssueAsync(title, request, ct));
        Assert.Empty((await receipts.GetAsync(title, ct)).Payments);

        var view = await pix.ViewAsync(title, 1, charge, ct);
        var issued = Assert.IsType<ReceivablePixChargeView>(view.Selected);
        Assert.Equal(105.52m, issued.Amount);
        Assert.Equal(ReceivablePix.Current, issued.Status);
        Assert.Matches("^PX[A-F0-9]{23}$", issued.TransactionId);
        var payload = Assert.IsType<string>(issued.Payload);
        Assert.StartsWith($"00020126440014br.gov.bcb.pix0122{key}", payload);
        Assert.Contains("5204000053039865406105.525802BR", payload);
        Assert.Contains($"62290525{issued.TransactionId}6304", payload);
        ushort crc = 0xFFFF;
        foreach (var value in payload[..^4])
        {
            var mixed = (byte)(value ^ (crc >> 8));
            mixed ^= (byte)(mixed >> 4);
            crc = (ushort)((crc << 8) ^ (mixed << 12) ^ (mixed << 5) ^ mixed);
        }
        Assert.EndsWith(crc.ToString("X4"), payload);
        var stored = await db.ReceivablePixCharges.AsNoTracking().SingleAsync(row => row.Id == charge, ct);
        Assert.DoesNotContain(key, stored.ProtectedPayload);
        Assert.DoesNotContain(payload, stored.ProtectedPayload);
        Assert.Equal(payload, protection.CreateProtector(scope, company, branchKey, charge.ToString("D")).Unprotect(stored.ProtectedPayload));

        var reference = await pix.ReceiptReferenceAsync(title, 1, charge, ct);
        Assert.Contains(issued.TransactionId, reference);
        await Assert.ThrowsAsync<MissingRecord>(() => pix.ReceiptReferenceAsync(title, 2, charge, ct));
        await receipts.ReceiveAsync(title, new(Guid.NewGuid(), initial.Version, today, 20m, "Pix", reference, 1), ct);
        var after = await receipts.GetAsync(title, ct);
        Assert.Equal(85.52m, after.Parts[0].Balance);
        Assert.Equal(reference, Assert.Single(after.Payments).Reference);
        var old = Assert.IsType<ReceivablePixChargeView>((await pix.ViewAsync(title, 1, charge, ct)).Selected);
        Assert.Null(old.Payload);
        Assert.Equal("Parcela atualizada", old.Status);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pix.IssueAsync(title, request, ct));
        var replacement = await pix.IssueAsync(title, request with { ReceivableVersion = after.Header.Version }, ct);
        var updated = Assert.IsType<ReceivablePixChargeView>((await pix.ViewAsync(title, null, replacement, ct)).Selected);
        Assert.Equal(85.52m, updated.Amount);
        Assert.NotEqual(issued.TransactionId, updated.TransactionId);
        await pix.SaveSettingsAsync(input with { Enabled = false, Key = null, Version = settings.Version }, ct);
        Assert.Null((await pix.ViewAsync(title, 1, replacement, ct)).Selected!.Payload);
        var finalSettings = await pix.SettingsAsync(ct);
        Assert.False(finalSettings.Enabled);
        await Assert.ThrowsAsync<InvalidData>(() => pix.IssueAsync(title, new(1, after.Header.Version, finalSettings.Version), ct));

        var cash = await new WorkshopCash(db, admin, audit, product).ReportAsync(today, today, null, marker, false, ct);
        Assert.Equal(20m, Assert.Single(cash.Lines).Amount);
        var branch = admin.Units.First(unit => unit.Active && unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var other = new ReceivablePix(db, outside, outsideAudit, product, new(db, outside, outsideAudit, product), protection);
        await Assert.ThrowsAsync<MissingRecord>(() => other.ViewAsync(title, 1, charge, ct));
        var technician = await SignIn(db, "tecnico");
        var technicianAudit = new AccessService(db, technician);
        var restricted = new ReceivablePix(db, technician, technicianAudit, product, new(db, technician, technicianAudit, product), protection);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SettingsAsync(ct));
    }
}
