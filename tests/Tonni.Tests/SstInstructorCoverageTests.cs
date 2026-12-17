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
    public async Task InstructorCoverageCombinesStateAndModelAndPreservesExistingClasses()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var actor = await SignIn(db, "admin");
        var audit = new AccessService(db, actor);
        var structure = new SstStructure(db, actor, audit, product);
        var store = new ArchiveTestStore();
        var verification = new FileVerification(null, 0, false);
        var people = new SstRelationships(db, structure, actor, audit, store, verification);
        var training = new SstTrainings(db, structure, actor, audit, store, verification, people);
        var company = new CompanyService(db, actor, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await company.AddClientAsync(new("Empregador QA " + stamp, null, "Rua fictícia", "", ""), ct);
        var otherEmployer = await company.AddClientAsync(new("Outro empregador QA " + stamp, null, "Rua fictícia", "", ""), ct);
        var (minas, minasWorker) = await Site(employer, "Oficina de Minas", " mg ", "01");
        var (saoPaulo, _) = await Site(employer, "Oficina de São Paulo", "SP", "02");
        var (unlocated, unlocatedWorker) = await Site(employer, "Oficina com UF vazia", null, "03");
        var (outsideSite, _) = await Site(otherEmployer, "Oficina de outro empregador", "MG", "04");
        var group = await training.SaveGroupAsync(null, new(minas, null, "Treinamentos fictícios"), ct);
        var safety = await training.SaveCourseAsync(null, new(group, "CURSO-A", "Operação de segurança", "Conteúdo fictício", 2, 12), ct);
        var materials = await training.SaveCourseAsync(null, new(group, "CURSO-B", "Manuseio de materiais", "Conteúdo fictício", 3, 12), ct);
        var otherStateGroup = await training.SaveGroupAsync(null, new(saoPaulo, null, "Treinamentos de São Paulo"), ct);
        var otherStateModel = await training.SaveCourseAsync(null, new(otherStateGroup, "CURSO-C", "Modelo em outro estado", "", 1, null), ct);
        var outsideGroup = await training.SaveGroupAsync(null, new(outsideSite, null, "Treinamentos de outro empregador"), ct);
        var outsideModel = await training.SaveCourseAsync(null, new(outsideGroup, "CURSO-D", "Modelo de outro empregador", "", 1, null), ct);
        var specialistInput = new SstProfessionalInput("Instrutora restrita fictícia", "Instrutor", "REG-" + stamp,
            "Atuação fictícia", null, employer, InstructorStates: ["MG", "mg"], InstructorCourses: [safety, otherStateModel, safety]);
        await Assert.ThrowsAsync<InvalidData>(() => people.SavePersonAsync(null, specialistInput with { InstructorStates = ["XX"] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => people.SavePersonAsync(null, specialistInput with { InstructorCourses = [outsideModel] }, ct));
        var specialist = await people.SavePersonAsync(null, specialistInput, ct);
        var unrestricted = await people.SavePersonAsync(null, new("Instrutor sem recorte fictício", "Instrutor", "", "Atuação fictícia", null, employer), ct);
        var view = await people.PersonAsync(specialist, ct);
        Assert.Equal("MG", Assert.Single(view.Instructor!.States));
        Assert.Equal(new[] { safety, otherStateModel }.Order(), view.Instructor.Courses.Order());
        Assert.Equal("MG", (await structure.GetAsync(SstStructure.Establishments, minas, ct)).Form.StateCode);
        var siteInput = (await structure.GetAsync(SstStructure.Establishments, minas, ct)).Form;
        await structure.SaveAsync(SstStructure.Establishments, minas, siteInput with { StateCode = null }, ct);
        Assert.Equal("MG", (await structure.GetAsync(SstStructure.Establishments, minas, ct)).Form.StateCode);
        await Assert.ThrowsAsync<InvalidData>(() => structure.SaveAsync(SstStructure.Establishments, minas,
            siteInput with { Version = siteInput.Version + 1, StateCode = "ZZ" }, ct));
        var today = SstTrainings.Today;
        Assert.Contains(await training.AvailableInstructorsAsync(minas, safety, today, ct), row => row.Id == specialist);
        Assert.DoesNotContain(await training.AvailableInstructorsAsync(minas, materials, today, ct), row => row.Id == specialist);
        Assert.DoesNotContain(await training.AvailableInstructorsAsync(saoPaulo, otherStateModel, today, ct), row => row.Id == specialist);
        Assert.DoesNotContain(await training.AvailableInstructorsAsync(minas, null, today, ct), row => row.Id == specialist);
        Assert.Contains(await training.AvailableInstructorsAsync(unlocated, null, today, ct), row => row.Id == unrestricted);
        Assert.DoesNotContain(await training.AvailableInstructorsAsync(unlocated, null, today, ct), row => row.Id == specialist);

        var plan = new SstTrainingInput(minas, safety, null, null, null, null, today, null, null, null, [minasWorker], null, InstructorId: specialist);
        var classId = await training.SaveAsync(null, SstTrainingMode.New, plan, null, ct);
        var saved = await training.ReadAsync(classId, ct);
        Assert.Equal(specialist, saved.InstructorId);
        var rejected = await Assert.ThrowsAsync<InvalidData>(() => training.SaveAsync(classId, SstTrainingMode.Edit,
            saved.ToInput() with { Course = materials }, null, ct));
        Assert.Contains("modelo de treinamento", rejected.Message);
        var unlocatedPlan = plan with { Site = unlocated, Course = null, Title = "Turma fictícia sem modelo", Hours = 2, Workers = [unlocatedWorker] };
        rejected = await Assert.ThrowsAsync<InvalidData>(() => training.SaveAsync(null, SstTrainingMode.New, unlocatedPlan, null, ct));
        Assert.Contains("Informe a UF", rejected.Message);

        await people.SavePersonAsync(specialist, specialistInput with { Version = view.Record.Version, InstructorStates = null,
            InstructorCourses = null }, ct);
        var preserved = await people.PersonAsync(specialist, ct);
        Assert.Equal("MG", Assert.Single(preserved.Instructor!.States));
        Assert.Equal(view.Instructor.Courses, preserved.Instructor.Courses);
        await people.SavePersonAsync(specialist, specialistInput with { Version = preserved.Record.Version, InstructorStates = ["SP"] }, ct);
        await training.SaveAsync(classId, SstTrainingMode.Edit, saved.ToInput() with { Title = "Correto no histórico" }, null, ct);
        var updated = await training.ReadAsync(classId, ct);
        Assert.Equal(saved.Record.Instructor, updated.Record.Instructor);
        rejected = await Assert.ThrowsAsync<InvalidData>(() => training.SaveAsync(classId, SstTrainingMode.Edit,
            updated.ToInput() with { Day = today.AddDays(1) }, null, ct));
        Assert.Contains("habilitado para a UF", rejected.Message);
        var latest = await people.PersonAsync(specialist, ct);
        await people.SavePersonAsync(specialist, specialistInput with { Version = latest.Record.Version, InstructorStates = [], InstructorCourses = [] }, ct);
        Assert.Contains(await training.AvailableInstructorsAsync(unlocated, null, today, ct), row => row.Id == specialist);

        var sibling = actor.Units.First(row => row.CompanyId == actor.CompanyId && row.BranchId != actor.BranchId);
        var outside = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideStructure = new SstStructure(db, outside, outsideAudit, product);
        var outsidePeople = new SstRelationships(db, outsideStructure, outside, outsideAudit, store, verification);
        Assert.DoesNotContain(await outsidePeople.InstructorChoicesAsync(specialist, ct), row => row.Id == specialist);
        Assert.DoesNotContain(await outsidePeople.InstructorModelsAsync([safety], ct), row => row.Id == safety);
        await Assert.ThrowsAsync<MissingRecord>(() => outsidePeople.PersonAsync(specialist, ct));
        await tx.RollbackAsync(ct);

        async Task<(Guid Site, Guid Worker)> Site(Guid client, string name, string? state, string suffix)
        {
            var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = client, Name = name,
                StateCode = state, Responsible = "Responsável fictício" }, ct);
            var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operação", Sector = "Teste" }, ct);
            var worker = await structure.SaveAsync(SstStructure.Workers, null, new() { Parent = site, Role = role, Name = "Pessoa fictícia",
                Code = stamp + suffix, Employment = "Próprio" }, ct);
            return (site, worker);
        }
    }
}
