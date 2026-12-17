using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstCertificateRegistrationFindsWorkersAndConfirmsOnceWithOriginalDocument()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var ordinary = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, ordinary);
        var keys = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product, keys);
        var verifier = new FileVerification(null, 0, false);
        var storage = new ArchiveTestStore();
        var certificates = Service(admin);
        var stamp = "Atestado fictício " + Guid.NewGuid().ToString("N")[..8];
        var today = SstTrainings.Today;
        const string cpf = "12345678909";
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new(stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Unidade teste", Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função teste", Sector = "Setor fictício" }, ct);
        var first = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Name = stamp + " Alfa", Code = "A" + stamp, Employment = "Próprio", LookupCpf = cpf }, ct);
        var second = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Name = stamp + " Beta", Code = "B" + stamp, Employment = "Próprio" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = site, Name = "Grupo de teste", Environment = "Operação", Roles = [role], Workers = [first] }, ct);

        await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).FindWorkersAsync(new(cpf, true), ct));
        Assert.Equal(first, Assert.Single(await certificates.FindWorkersAsync(new(stamp + " Alfa"), ct)).Id);
        Assert.Equal(second, Assert.Single(await certificates.FindWorkersAsync(new("B" + stamp), ct)).Id);
        Assert.Equal(first, Assert.Single(await certificates.FindWorkersAsync(new(stamp, Group: group), ct)).Id);
        var identified = Assert.Single(await certificates.FindWorkersAsync(new(cpf, true, employer, site), ct));
        Assert.Equal(first, identified.Id);
        Assert.DoesNotContain(cpf, identified.Label);
        Assert.Empty(await certificates.FindWorkersAsync(new(cpf, true, Site: Guid.NewGuid()), ct));
        await Assert.ThrowsAsync<InvalidData>(() => certificates.FindWorkersAsync(new("111", true), ct));
        Assert.Contains(await db.Audit.Where(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId)
            .Select(row => new { row.Action, row.Detail }).ToArrayAsync(ct), row => row.Action == "sst.atestado_buscar_trabalhador_cpf" && row.Detail is null);

        var original = PdfReport.Create("Documento fictício", ["Validação de anexo com atestado confirmado."]);
        using var content = new MemoryStream(original);
        var input = new SstCertificateInput(first, null, SstCertificates.Kinds[0], today.AddDays(-1), today, today, "Médica fictícia", true,
            null, null, Operation: Guid.NewGuid(), ConfirmRegistration: true);
        var registered = await certificates.SaveAsync(null, input, new("atestado-ficticio.pdf", content, content.Length), ct);
        Assert.Equal(registered, await certificates.SaveAsync(null, input, null, ct));
        var detail = await certificates.ReadAsync(registered, ct);
        Assert.Equal(SstCertificates.Registered, detail.Record.Status);
        Assert.NotNull(detail.Record.ConfirmedAt);
        Assert.Equal(original, (await certificates.DownloadAsync(registered, Assert.Single(detail.Files).Id, ct)).Content);
        Assert.Single(detail.History, entry => entry.Action == "sst.atestado_situacao" && entry.Detail == SstCertificates.Registered);
        Assert.Single(detail.History, entry => entry.Action == "sst.atestado_cadastrar");
        Assert.Single(storage.Files);

        var draftInput = input with { StartsOn = today, Classification = "m54", ClassificationGroup = "Grupo fictício",
            Operation = Guid.NewGuid(), ConfirmRegistration = false };
        var draft = await certificates.SaveAsync(null, draftInput, null, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => certificates.SaveAsync(null, draftInput with { ConfirmRegistration = true }, null, ct));
        Assert.Equal(SstCertificates.Draft, (await certificates.ReadAsync(draft, ct)).Record.Status);
        Assert.Equal(draft, await certificates.SaveAsync(draft, draftInput with
            { Version = 1, Operation = Guid.NewGuid(), ConfirmRegistration = true }, null, ct));
        Assert.Equal(SstCertificates.Registered, (await certificates.ReadAsync(draft, ct)).Record.Status);
        await certificates.SaveAsync(null, input with { Worker = second, Kind = SstCertificates.Kinds[1], CountsAsAbsence = false,
            Operation = Guid.NewGuid() }, null, ct);

        var report = await certificates.DashboardAsync(new(Site: site, From: today.AddDays(-1), To: today), "datas", false, ct);
        Assert.Equal((3, 1, 2, 1, 2, 2), (report.Certificates, report.Workers, report.CalendarDays, report.AbsentToday,
            report.WithoutClassification, report.WorkersWithCertificate));
        Assert.Equal(0.7m, report.AverageDaysPerCertificate);
        Assert.Equal("M54", Assert.Single(report.Codes).Label);
        Assert.Equal(first, Assert.Single(report.Ranking).Id);
        var oneWorker = await certificates.DashboardAsync(new(Site: site, Worker: first, From: today, To: today), "datas", false, ct);
        Assert.Equal((2, 1, 1), (oneWorker.Certificates, oneWorker.CalendarDays, oneWorker.WithoutClassification));
        var otherUnit = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outside = Service(await TestWithClinicalGrant(db, await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId)));
        Assert.Empty(await outside.FindWorkersAsync(new(cpf, true), ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(registered, ct));

        SstCertificates Service(Access scope)
        {
            var log = new AccessService(db, scope);
            var directory = new SstStructure(db, scope, log, product, keys);
            var encounters = new SstEncounters(db, scope, log, directory, new(db, scope, log, product), storage, verifier, keys);
            return new(db, scope, log, directory, encounters, storage, verifier);
        }
    }
}
