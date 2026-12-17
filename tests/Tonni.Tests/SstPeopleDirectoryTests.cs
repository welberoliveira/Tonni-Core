using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstProfessionalBatchChecksEveryRecordBeforeChangingAnyStatus()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var (people, structure, audit) = Services(admin);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var courses = new SstTrainings(db, structure, admin, audit, storage, verifier, people);
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador lote fictício", null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Unidade fictícia", Responsible = "Equipe" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Atividade fictícia", Sector = "Serviços" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
        { Parent = site, Role = role, Name = "Trabalhador fictício", Code = Guid.NewGuid().ToString("N")[..8], Employment = "Próprio" }, ct);
        var first = await people.SavePersonAsync(null, Person("Profissional A", "Engenharia"), ct);
        var second = await people.SavePersonAsync(null, Person("Profissional B", "Técnico"), ct);
        var instructor = await people.SavePersonAsync(null, Person("Instrutor fictício", "Instrutor"), ct);
        await courses.SaveAsync(null, SstTrainingMode.New, new SstTrainingInput(site, null, "Turma fictícia", null, null, null,
            SstTrainings.Today, 1, null, null, [worker], null, InstructorId: instructor), null, ct);

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var (restricted, _, _) = Services(technician);
        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var (otherBranch, _, _) = Services(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        var outside = await otherBranch.SavePersonAsync(null, new("Outro contexto", "Técnico", "", "Atuação fictícia", null, null), ct);

        SstProfessionalSelection firstEntry = new(first, 1);
        SstProfessionalSelection secondEntry = new(second, 1);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SetPeopleActiveAsync([firstEntry], false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => people.SetPeopleActiveAsync([firstEntry, new(outside, 1)], false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => people.SetPeopleActiveAsync([firstEntry, firstEntry], false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => people.SetPeopleActiveAsync([], false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => people.SetPeopleActiveAsync([firstEntry, new(instructor, 1)], false, ct));
        await people.SavePersonAsync(second, Person("Profissional B revisado", "Técnico") with { Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => people.SetPeopleActiveAsync([firstEntry, secondEntry], false, ct));
        Assert.All(await people.PeopleAsync(null, null, employer, null, false, false, 1, ct), row => Assert.True(row.Record.Active));
        Assert.Empty(await people.PeopleAsync(null, null, employer, null, false, true, 1, ct));
        Assert.False(await db.Audit.AnyAsync(row => row.EntityId == first && row.Action == "sst.profissional_arquivar", ct));

        Assert.Equal(2, await people.SetPeopleActiveAsync([firstEntry, secondEntry with { Version = 2 }], false, ct));
        var archived = await people.PeopleAsync(null, null, employer, null, false, true, 1, ct);
        Assert.Equal(new[] { first, second }.Order(), archived.Select(row => row.Record.Id).Order());
        Assert.Equal(instructor, Assert.Single(await people.PeopleAsync(null, null, employer, null, false, false, 1, ct)).Record.Id);
        var restore = archived.Select(row => new SstProfessionalSelection(row.Record.Id, row.Record.Version)).ToArray();
        Assert.Equal(2, await people.SetPeopleActiveAsync(restore, true, ct));
        Assert.Equal(0, await people.SetPeopleActiveAsync(restore.Select(item => item with { Version = item.Version + 1 }).ToArray(), true, ct));
        var events = await db.Audit.Where(row => (row.EntityId == first || row.EntityId == second)
            && (row.Action == "sst.profissional_arquivar" || row.Action == "sst.profissional_restaurar")).ToArrayAsync(ct);
        Assert.Equal(4, events.Length);
        Assert.All(events, row => Assert.Equal(admin.User.Id, row.ActorId));
        Assert.True((await otherBranch.PersonAsync(outside, ct)).Record.Active);
        await transaction.RollbackAsync(ct);

        SstProfessionalInput Person(string name, string category) => new(name, category, "", "Atuação fictícia", null, employer);

        (SstRelationships People, SstStructure Structure, AccessService Audit) Services(Access actor)
        {
            var permissions = new AccessService(db, actor);
            var directory = new SstStructure(db, actor, permissions, product);
            return (new SstRelationships(db, directory, actor, permissions, new ArchiveTestStore(), new FileVerification(null, 0, false)),
                directory, permissions);
        }
    }

    [Fact]
    public async Task SstPeopleCategoriesReuseWorkersProfessionalsAndTrainingAssignments()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var actor = await SignIn(db, "admin");
        var audit = new AccessService(db, actor);
        var structure = new SstStructure(db, actor, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var people = new SstRelationships(db, structure, actor, audit, storage, verifier);
        var trainings = new SstTrainings(db, structure, actor, audit, storage, verifier, people);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, actor, audit).AddClientAsync(new("Empregador fictício " + stamp, null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Unidade fictícia", Responsible = "Equipe" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operação", Sector = "Serviços" }, ct);
        var lead = await Worker("Encarregado fictício", "01", true);
        var employee = await Worker("Trabalhador fictício", "02");
        var workerFilter = new SstWorkerDirectoryFilter(null, site, role, null, null, null, null, null, null, null, null, null);
        Assert.Equal(2, (await structure.WorkerDirectoryAsync(workerFilter, ct)).Total);
        var supervisors = workerFilter with { Supervisors = true };
        Assert.Equal(lead, Assert.Single((await structure.WorkerDirectoryAsync(supervisors, ct)).Items).Worker.Id);
        var original = (await structure.GetAsync(SstStructure.Workers, lead, ct)).Form;
        await structure.SaveAsync(SstStructure.Workers, lead, original with { Name = "Encarregado revisado", Supervisor = null }, ct);
        Assert.True((await structure.GetAsync(SstStructure.Workers, lead, ct)).Form.Supervisor);
        await structure.SaveAsync(SstStructure.Workers, lead, original with { Version = original.Version + 1, Supervisor = false }, ct);
        Assert.Empty((await structure.WorkerDirectoryAsync(supervisors, ct)).Items);
        Assert.Equal(2, (await structure.WorkerDirectoryAsync(workerFilter, ct)).Total);

        var doctor = await Professional("Médica fictícia", "Medicina");
        var nurse = await Professional("Enfermeira fictícia", "Enfermagem");
        var registered = await Professional("Instrutora fictícia", "Instrutor");
        var legacy = await Professional("Técnico instrutor anterior", "Técnico");
        var thirdParty = await Professional("Terceiro fictício", "Terceiro");
        var trainingInput = new SstTrainingInput(site, null, "Turma fictícia", null, null, null, SstTrainings.Today, 1, null,
            null, [employee], null, InstructorId: legacy);
        var training = await trainings.SaveAsync(null, SstTrainingMode.New, trainingInput, null, ct);
        Assert.Equal(legacy, (await trainings.ReadAsync(training, ct)).InstructorId);
        var nextTraining = await trainings.SaveAsync(null, SstTrainingMode.New, trainingInput with
        { Title = "Turma com instrutor cadastrado", InstructorId = registered }, null, ct);
        Assert.Equal(registered, (await trainings.ReadAsync(nextTraining, ct)).InstructorId);

        Assert.Equal(new[] { doctor, nurse }.Order(), (await List(SstRelationships.HealthView)).Select(row => row.Record.Id).Order());
        Assert.Equal(new[] { registered, legacy }.Order(), (await List(SstRelationships.InstructorsView)).Select(row => row.Record.Id).Order());
        Assert.Contains(await List(null), row => row.Record.Id == thirdParty);
        Assert.Equal(nurse, Assert.Single(await people.PeopleAsync(null, "Enfermagem", employer, null, false, false, 1, ct,
            SstRelationships.HealthView)).Record.Id);
        await Assert.ThrowsAsync<InvalidData>(() => List("equipe-inexistente"));
        Assert.False(await db.SstClinicalGrants.AnyAsync(row => row.ProfessionalId == nurse, ct));

        var sibling = actor.Units.First(unit => unit.CompanyId == actor.CompanyId && unit.BranchId != actor.BranchId);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherStructure = new SstStructure(db, other, otherAudit, product);
        var otherDirectory = new SstRelationships(db, otherStructure, other, otherAudit, storage, verifier);
        Assert.Empty(await otherDirectory.PeopleAsync(null, null, employer, null, false, false, 1, ct, SstRelationships.InstructorsView));
        Assert.Empty((await otherStructure.WorkerDirectoryAsync(supervisors, ct)).Items);
        await transaction.RollbackAsync(ct);

        Task<Guid> Worker(string name, string suffix, bool? supervisor = null) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = name, Code = stamp + suffix, Employment = "Próprio", Supervisor = supervisor }, ct);
        Task<Guid> Professional(string name, string category) => people.SavePersonAsync(null, new(name, category, "", "Atuação fictícia", null, employer), ct);
        Task<IReadOnlyList<SstProfessionalRow>> List(string? view) => people.PeopleAsync(null, null, employer, null, false, false, 1, ct, view);
    }
}
