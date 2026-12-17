using System.Data;
using System.IO.Compression;
using System.Text;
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
    public async Task SstPcmsoCatsKeepOfficialReceiptsUniqueAndReportOnlyTheRequestedScope()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, ordinary);
        var (pcmso, structure, relationships, audit) = Services(admin);
        var mark = Guid.NewGuid().ToString("N")[..10];
        var today = SstTrainings.Today;
        var old = today.AddYears(-1);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new($"Cliente fictício {mark}",
            null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = client, Name = "Sede fictícia", Responsible = "Pessoa fictícia" }, ct);
        var outsideSite = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = client, Name = "Outro local fictício", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var otherRole = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Outra função", Sector = "Operação" }, ct);
        var outsideRole = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = outsideSite, Name = "Função fora do recorte", Sector = "Operação" }, ct);
        var worker = await WorkerAsync(site, role, "A", SstStructure.DirectEmployment);
        var hiredByAnother = await WorkerAsync(site, role, "B", "Terceiro");
        var workerOutside = await WorkerAsync(outsideSite, outsideRole, "C", SstStructure.DirectEmployment);
        var doctor = await relationships.SavePersonAsync(null, new($"Médico fictício {mark}", "Medicina",
            $"CRM fictício {mark}", "Ocupacional", today.AddDays(60), client), ct);
        var program = await ProgramAsync(site, null);
        var roleScope = await ProgramAsync(site, role);
        var outsideProgram = await ProgramAsync(outsideSite, null);
        var receipt = Receipt();
        var input = new SstPcmsoCatInput(Guid.NewGuid(), worker, role, Receipt: receipt, IssuedOn: old,
            Communication: SstPcmso.CatInitial, Occurrence: SstPcmso.CatDisease, DiseaseCode: "m54.5", Confirmed: true);
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveCatAsync(program, null, input with { Confirmed = false }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveCatAsync(program, null, input with { Worker = hiredByAnother }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveCatAsync(program, null, input with { Worker = workerOutside }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveCatAsync(roleScope, null, input with { Role = otherRole }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveCatAsync(program, null, input with { DiseaseCode = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveCatAsync(program, null, input with { Receipt = "Protocolo sem recibo" }, ct));
        var initial = await pcmso.SaveCatAsync(roleScope, null, input, ct);
        Assert.Equal(initial, await pcmso.SaveCatAsync(program, null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pcmso.SaveCatAsync(program, null, input with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal("M545", (await pcmso.ReadCatAsync(program, initial, ct)).Record.DiseaseCode);
        Assert.DoesNotContain((await pcmso.CatOptionsAsync(program, mark, null, ct)).Workers, item => item.Id == hiredByAnother);
        await Assert.ThrowsAsync<MissingRecord>(() => pcmso.ReadCatAsync(outsideProgram, initial, ct));

        var reopenedInput = input with { Operation = Guid.NewGuid(), Receipt = Receipt(), InitialReceipt = receipt,
            IssuedOn = today, Communication = SstPcmso.CatReopened };
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveCatAsync(program, null, reopenedInput with { InitialReceipt = null }, ct));
        var reopened = await pcmso.SaveCatAsync(program, null, reopenedInput, ct);
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveCatAsync(program, initial, input with { Version = 1, IssuedOn = today,
            Communication = SstPcmso.CatDeath, InitialReceipt = Receipt() }, ct));
        await pcmso.SaveCatAsync(program, reopened, reopenedInput with { Version = 1, DiseaseCode = "M545" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pcmso.SaveCatAsync(program, reopened, reopenedInput with { Version = 1 }, ct));
        var commute = await pcmso.SaveCatAsync(program, null, input with { Operation = Guid.NewGuid(), Receipt = Receipt(), Role = otherRole,
            IssuedOn = today, Occurrence = "Trajeto" }, ct);
        Assert.Empty((await pcmso.ReadCatAsync(program, commute, ct)).Record.DiseaseCode);
        await Assert.ThrowsAsync<MissingRecord>(() => pcmso.ReadCatAsync(roleScope, commute, ct));
        var anotherSite = input with { Operation = Guid.NewGuid(), Receipt = Receipt(), Worker = workerOutside, Role = outsideRole, IssuedOn = today };
        await pcmso.SaveCatAsync(outsideProgram, null, anotherSite, ct);

        Assert.Equal(2, (await pcmso.ListCatsAsync(program, today, today, false, 1, ct)).Rows.Count);
        var summary = Assert.IsType<SstPcmsoClinicalSummary>((await pcmso.AnnualAsync(program, today, today, null, ct)).ClinicalResults);
        Assert.Equal(2, summary.Current.CatCount);
        Assert.Contains(new SstPcmsoCatCount(SstPcmso.CatReopened, SstPcmso.CatDisease, "M545", 1), summary.Current.Cats);
        Assert.Equal(new SstPcmsoCatCount(SstPcmso.CatInitial, SstPcmso.CatDisease, "M545", 1), Assert.Single(summary.Previous!.Cats));
        Assert.Equal(1, (await pcmso.AnnualAsync(roleScope, today, today, null, ct)).ClinicalResults!.Current.CatCount);
        await pcmso.SetCatActiveAsync(program, reopened, new(2, false), ct);
        Assert.Equal(reopened, Assert.Single((await pcmso.ListCatsAsync(program, today, today, true, 1, ct)).Rows).Record.Id);
        Assert.Equal(1, (await pcmso.AnnualAsync(program, today, today, null, ct)).ClinicalResults!.Current.CatCount);
        await pcmso.SetCatActiveAsync(roleScope, reopened, new(3, true), ct);
        var file = Encoding.Latin1.GetString((await pcmso.AnnualFileAsync(program, today, today, null, false, ct)).Content);
        Assert.Contains("CID M545", file);
        Assert.DoesNotContain(receipt, file);
        Assert.DoesNotContain($"Empregado fictício {mark}", file);
        using var word = new ZipArchive(new MemoryStream((await pcmso.AnnualFileAsync(program, today, today, null, true, ct)).Content));
        using var text = new StreamReader(word.GetEntry("word/document.xml")!.Open());
        Assert.Contains("CID M545", await text.ReadToEndAsync(ct));
        Assert.All(await db.Audit.Where(row => row.Action.StartsWith("sst.pcmso_cat_")).ToArrayAsync(ct), row => Assert.Null(row.Detail));

        var outside = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Active);
        var (outsidePcmso, _, _, _) = Services(await TestWithClinicalGrant(db, await SignIn(db, "admin", outside.CompanyId, outside.BranchId)));
        await Assert.ThrowsAsync<MissingRecord>(() => outsidePcmso.ListCatsAsync(program, null, null, false, 1, ct));
        var restricted = new Access();
        await new AccessService(db, restricted).ResolveLocalAsync(ordinary.User.Id, false, ordinary.CompanyId, ordinary.BranchId, ct);
        var (regularPcmso, _, _, _) = Services(restricted);
        await Assert.ThrowsAsync<AccessDenied>(() => regularPcmso.ReadCatAsync(program, initial, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => regularPcmso.SetCatActiveAsync(program, initial, new(1, false), ct));
        Assert.Null((await regularPcmso.AnnualAsync(program, today, today, null, ct)).ClinicalResults);
        await tx.RollbackAsync(ct);

        static string Receipt() => $"1.1.{Random.Shared.NextInt64(1, long.MaxValue):D19}";
        Task<Guid> WorkerAsync(Guid establishment, Guid function, string code, string employment) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = establishment, Role = function, Name = $"Empregado fictício {mark}", Code = code + mark, Employment = employment }, ct);
        async Task<Guid> ProgramAsync(Guid establishment, Guid? function)
        {
            var id = await pcmso.SaveAsync(null, new(establishment, null, function, doctor, "PCMSO fictício", today, today.AddDays(30),
                null, null, null, null, false, [new("Periódico", "Procedimento fictício", 12)]), ct);
            await pcmso.PublishAsync(id, new(1, Guid.NewGuid()), ct);
            return id;
        }
        (SstPcmso, SstStructure, SstRelationships, AccessService) Services(Access access)
        {
            var log = new AccessService(db, access);
            var hierarchy = new SstStructure(db, access, log, product);
            var verifier = new FileVerification(null, 0, false);
            var links = new SstRelationships(db, hierarchy, access, log, new ArchiveTestStore(), verifier);
            var exams = new SstExams(db, access, log, hierarchy, links, new WorkService(db, access, log, product));
            var notices = new SstExamNotices(db, access, log, new EphemeralDataProtectionProvider(), product);
            return (new SstPcmso(db, access, log, hierarchy, links, exams, notices, verifier), hierarchy, links, log);
        }
    }
}
