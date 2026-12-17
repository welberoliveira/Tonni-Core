using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopCompanyLogoUsesTheCurrentCompanyAndPreservesQueuedDocuments()
    {
        var product = Products.Find("extintores")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var adminId = (await SignIn(db, "admin")).User.Id;
        var techId = (await SignIn(db, "tecnico")).User.Id;
        var id = Guid.NewGuid().ToString("N")[..8];
        var company = new Company { Name = "Empresa fictícia de marca " + id };
        var other = new Company { Name = "Outra empresa fictícia " + id };
        var headquarters = new Branch { CompanyId = company.Id, Name = "Matriz de teste", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial de teste" };
        var outside = new Branch { CompanyId = other.Id, Name = "Outra matriz", Headquarters = true };
        db.AddRange(company, other, headquarters, branch, outside,
            Link(headquarters, adminId, Roles.Administrator), Link(branch, adminId, Roles.Administrator),
            Link(branch, techId, Roles.Technician), Link(outside, adminId, Roles.Administrator));
        await db.SaveChangesAsync(ct);

        var keys = new EphemeralDataProtectionProvider();
        var verification = new FileVerification(null, 3310, false);
        var head = await SignIn(db, "admin", company.Id, headquarters.Id);
        var owner = Account(head);
        var original = await owner.ReadAsync(ct);
        Assert.Equal("admin", original.Login);
        Assert.Equal(company.Name, original.Company);
        Assert.True(original.Active);
        Assert.True(original.MayEditLogo);
        Assert.Null(original.LogoUrl);
        db.IdentityAudits.AddRange(new IdentityAudit { AccountId = adminId, Action = "entrada", Result = "permitida", Created = DateTimeOffset.UtcNow },
            new IdentityAudit { AccountId = adminId, Action = "entrada", Result = "recusada", Created = DateTimeOffset.UtcNow },
            new IdentityAudit { AccountId = techId, Action = "entrada", Result = "permitida", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        Assert.Equal(original.RecordedSignIns + 1, (await owner.ReadAsync(ct)).RecordedSignIns);

        using var bitmap = new SKBitmap(60, 40);
        bitmap.Erase(new SKColor(227, 119, 54));
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        var bytes = jpeg.ToArray();
        using (var invalid = new MemoryStream(new byte[64]))
            await Assert.ThrowsAsync<InvalidData>(() => owner.SaveLogoAsync(0, new("arquivo.jpg", invalid, invalid.Length), ct));
        await Save(owner, 0);
        var saved = await owner.ReadAsync(ct);
        Assert.Equal(1, saved.LogoVersion);
        Assert.NotNull(saved.LogoUrl);
        var png = await owner.LogoAsync(company.Id, saved.LogoVersion, ct);
        Assert.Equal("image/png", FileVerification.MediaType("marca.png", png));
        Assert.Null((await new AppearanceService(db, head, new(db, head), product, verification).ReadAsync(ct)).LogoPath);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => Save(owner, 0));

        var technician = await SignIn(db, "tecnico", company.Id, branch.Id);
        var field = Account(technician);
        Assert.Equal(saved.LogoUrl, (await field.ReadAsync(ct)).LogoUrl);
        Assert.False((await field.ReadAsync(ct)).MayEditLogo);
        await Assert.ThrowsAsync<AccessDenied>(() => field.RemoveLogoAsync(saved.LogoVersion, ct));
        var outsider = Account(await SignIn(db, "admin", other.Id, outside.Id));
        Assert.Null((await outsider.ReadAsync(ct)).LogoUrl);
        await Assert.ThrowsAsync<MissingRecord>(() => outsider.LogoAsync(company.Id, saved.LogoVersion, ct));
        Assert.Null(await WorkshopCompanyAccount.DocumentBrandAsync(db, company.Id, company.Name, ct));

        var admin = await SignIn(db, "admin", company.Id, branch.Id);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var directory = new CompanyService(db, admin, audit);
        var client = await directory.AddClientAsync(new("Cliente fictício " + id, null, "Rua de teste, 4", "", "marca@example.invalid"), ct);
        var day = ExtinguisherBoard.Today.AddDays(2);
        var order = await work.CreateAsync(new("Ordem com marca de teste", client, techId, day), ct);
        var agenda = new ExtinguisherSchedule(db, admin, audit, work, product);
        var appointment = await agenda.SaveAsync(null, new(Guid.NewGuid(), "Coleta", client, order, null, null, null, techId,
            day, new TimeOnly(11, 0), 15, null), ct);
        var documents = new ExtinguisherAgendaDocuments(db, admin, audit, product, keys);
        Assert.Contains("/Marca Do", Encoding.Latin1.GetString((await documents.PdfAsync(appointment, ct)).Content));
        var review = await documents.ReadAsync(appointment, ct);
        var recipient = Assert.Single(review.Email);
        var queued = await documents.QueueEmailAsync(appointment, new(Guid.NewGuid(), recipient.Id, recipient.Version, review.AppointmentVersion,
            review.OrderVersion, review.ClientVersion, review.UnitVersion), ct);
        var stored = await db.ExtinguisherAgendaDeliveries.AsNoTracking().Where(row => row.Id == queued).Select(row => row.Pdf).SingleAsync(ct);
        Assert.Contains("/Marca Do", Encoding.Latin1.GetString(stored));

        var counter = new WorkshopCounter(db, admin, audit, product);
        var sale = await counter.SaveAsync(null, new(Guid.NewGuid(), client, "Venda de teste", "Pix", null,
            [new(null, "Visita técnica", "1", "42,50")]), ct);
        await counter.PostAsync(sale, 1, ct);
        Assert.Contains("/Marca Do", Encoding.Latin1.GetString((await counter.ReceiptAsync(sale, ct)).Content));

        var cash = new WorkshopCash(db, admin, audit, product);
        var month = WorkshopCash.ThisMonth.AddMonths(-1);
        var close = await cash.PreviewAsync(month, ct);
        var closed = await cash.CloseAsync(month, Guid.NewGuid(), close.Fingerprint, ct);
        Assert.NotNull(await cash.ClosingBrandAsync((await cash.ClosingAsync(closed, false, ct)).Info, ct));
        var editor = Account(admin);
        await editor.RemoveLogoAsync(saved.LogoVersion, ct);
        Assert.Null((await editor.ReadAsync(ct)).LogoUrl);
        await Assert.ThrowsAsync<MissingRecord>(() => editor.LogoAsync(company.Id, saved.LogoVersion, ct));
        Assert.DoesNotContain("/Marca Do", Encoding.Latin1.GetString((await documents.PdfAsync(appointment, ct)).Content));
        Assert.Equal(stored, await db.ExtinguisherAgendaDeliveries.AsNoTracking().Where(row => row.Id == queued).Select(row => row.Pdf).SingleAsync(ct));
        Assert.DoesNotContain("/Marca Do", Encoding.Latin1.GetString((await counter.ReceiptAsync(sale, ct)).Content));
        await transaction.RollbackAsync(ct);

        static Membership Link(Branch unit, Guid actor, string role) => new()
        {
            CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = actor, Role = role, Permissions = Permission.Standard
        };
        WorkshopCompanyAccount Account(Access access) => new(db, access, new(db, access), verification, product,
            new(db, access, new(db, access), keys, TimeProvider.System));
        async Task Save(WorkshopCompanyAccount account, int version)
        {
            using var stream = new MemoryStream(bytes);
            await account.SaveLogoAsync(version, new("marca.jpg", stream, stream.Length), ct);
        }
    }
}
