using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ErgonomicAssessmentPublishesStableRevisionsAndConnectsFactorsToInventoryAndActions()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var product = Products.Find("sst")!;
        var audit = new AccessService(db, actor);
        var structure = new SstStructure(db, actor, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new Tonni.Infrastructure.FileVerification(null, 0, false);
        var relationships = new SstRelationships(db, structure, actor, audit, storage, verifier);
        var prevention = new SstPrevention(db, actor, audit, product, storage, verifier);
        var templates = new DocumentTemplates(db, actor, audit, product);
        var ergonomics = new SstErgonomics(db, actor, audit, product, prevention, templates,
            new(db, actor, audit, structure, storage, verifier), verifier);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var today = SstTrainings.Today;
        var employer = await new CompanyService(db, actor, audit).AddClientAsync(new("Empregador de ergonomia " + stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Setor fictício" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new() { Parent = site, Name = "GHE da avaliação", Environment = "Operação interna", Roles = [role] }, ct);
        var otherGroup = await structure.SaveAsync(SstStructure.Groups, null, new() { Parent = site, Name = "Outro GHE", Environment = "Outra operação", Roles = [role] }, ct);
        var professional = await relationships.SavePersonAsync(null, new("Responsável fictício", "Engenharia", "Referência fictícia " + stamp, "Ergonomia",
            today.AddDays(10), employer, Operation: Guid.NewGuid()), ct);
        var expired = await relationships.SavePersonAsync(null, new("Responsável expirado", "Engenharia", "Referência vencida " + stamp, "Ergonomia",
            today.AddDays(-2), employer, Operation: Guid.NewGuid()), ct);
        var model = await templates.SaveAsync(null, new("Modelo ergonômico " + stamp, "Relatório", "Ergonomia de {{cliente}}", "Documento {{protocolo}}", null), true, ct);
        var template = (await templates.GetAsync(model, 1, ct)).Revision!;
        var initial = new SstErgonomicInput { Operation = Guid.NewGuid(), Title = "Avaliação fictícia " + stamp, Kind = SstErgonomics.Aep, Day = today,
            Group = group, Professional = professional, Template = template.Id, Method = "Observação da atividade",
            Participation = "Discussão coletiva com o grupo", Conclusion = "Ajustar a organização das tarefas",
            Findings = [new(Hazard: "Ritmo de trabalho " + stamp, Category: "Psicossocial", Exposure: "Períodos de pico",
                Probability: 3, Severity: 2, Measure: "Redefinir o rodízio"),
                new(Hazard: "Alcance de materiais " + stamp, Category: "Ergonômico", Exposure: "Bancada de montagem", Measure: "Aproximar os suportes")] };

        await Assert.ThrowsAsync<InvalidData>(() => ergonomics.SaveAsync(null, initial with { Professional = expired }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => ergonomics.SaveAsync(null, initial with { Kind = SstErgonomics.Psychosocial }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => ergonomics.SaveAsync(null, initial with { Preliminary = Guid.NewGuid(), Kind = SstErgonomics.Aet }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => ergonomics.SaveAsync(null, initial with { Findings = [initial.Findings[0] with { Severity = null }] }, ct));
        var id = await ergonomics.SaveAsync(null, initial, ct);
        Assert.Equal(id, await ergonomics.SaveAsync(null, initial, ct));
        var saved = await ergonomics.DetailAsync(id, ct);
        Assert.Equal(SstErgonomics.Draft, saved.Row.Status);
        Assert.Equal("ER", saved.Row.Code[..2]);
        Assert.Equal(group, saved.Scope.GroupId);
        var listed = await ergonomics.ListAsync(new(Employer: employer, Group: group, Status: SstErgonomics.Draft, From: today, To: today), 1, ct);
        Assert.Equal(1, listed.Drafts);
        Assert.Equal(id, Assert.Single(listed.Rows).Id);
        Assert.Equal(id, Assert.Single((await ergonomics.ListAsync(new(Search: "Operação interna", Group: group), 1, ct)).Rows).Id);
        Assert.Empty((await ergonomics.ListAsync(new(Group: otherGroup), 1, ct)).Rows);
        var before = await ergonomics.PreviewAsync(id, ct);
        Assert.Contains("Alto", string.Join('\n', before.Report.Lines));
        Assert.Contains("Modelo", string.Join('\n', before.Report.Lines));
        await ergonomics.SaveAsync(id, saved.Input with { Operation = Guid.NewGuid(), Method = "Observação e entrevista coletiva" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ergonomics.PublishAsync(id, new(Guid.NewGuid(), before.Version, before.Fingerprint, true), ct));
        var preview = await ergonomics.PreviewAsync(id, ct);
        var publish = new SstErgonomicPublication(Guid.NewGuid(), preview.Version, preview.Fingerprint, true);
        await Assert.ThrowsAsync<InvalidData>(() => ergonomics.PublishAsync(id, publish with { Confirmed = false }, ct));
        var edition = await ergonomics.PublishAsync(id, publish, ct);
        Assert.Equal(edition, await ergonomics.PublishAsync(id, publish, ct));
        var report = await ergonomics.ExportAsync(id, 1, false, ct);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(report.Content.AsSpan(0, 4)));
        Assert.Equal("PK", Encoding.ASCII.GetString((await ergonomics.ExportAsync(id, 1, true, ct)).Content.AsSpan(0, 2)));
        Assert.Equal("%PDF", Encoding.ASCII.GetString((await ergonomics.DashboardPdfAsync(new(Employer: employer), ct)).Content.AsSpan(0, 4)));

        var ready = await ergonomics.DetailAsync(id, ct);
        Assert.Equal(SstErgonomics.Published, ready.Row.Status);
        var first = ready.PublishedFindings[0];
        var wrongRisk = await prevention.SaveAsync(SstPrevention.Risks, null, new() { Source = otherGroup, Operation = Guid.NewGuid(),
            Name = "Outro grupo", Category = "Psicossocial" }, ct);
        var link = new SstErgonomicRiskAction(Assert.IsType<Guid>(first.Id), null, Guid.NewGuid(), 1);
        await Assert.ThrowsAsync<InvalidData>(() => ergonomics.LinkRiskAsync(id, link with { Risk = wrongRisk }, ct));
        var linked = await ergonomics.LinkRiskAsync(id, link, ct);
        Assert.Equal(linked, await ergonomics.LinkRiskAsync(id, link, ct));
        var risk = await prevention.ReadAsync(SstPrevention.Risks, linked, ct);
        Assert.Equal("Psicossocial", risk.Form.Category);
        Assert.Equal(group, risk.GroupId);
        var suggested = await ergonomics.ActionSuggestionAsync(id, linked, ct);
        Assert.Equal(first.Measure, suggested.Measure);
        var action = await prevention.SaveAsync(SstPrevention.Actions, null, new() { Source = linked, Operation = Guid.NewGuid(), Name = suggested.Hazard,
            Control = suggested.Measure, Assignee = actor.User.Id, Deadline = today.AddDays(5) }, ct);
        Assert.Equal(linked, (await prevention.ReadAsync(SstPrevention.Actions, action, ct)).Form.Source);
        var linkedDetail = await ergonomics.DetailAsync(id, ct);
        Assert.Equal(1, Assert.Single(linkedDetail.Risks).Open);
        var program = await prevention.SaveAsync(SstPrevention.Programs, null, new() { Source = group, Operation = Guid.NewGuid(),
            Responsible = "Responsável fictício", IncludeActions = true }, ct);
        var pgr = await prevention.PreviewAsync(program, ct);
        Assert.Contains(pgr.Risks, row => row.Id == linked);
        Assert.Contains(pgr.Actions, row => row.Id == action);
        var secondFinding = linkedDetail.PublishedFindings[1];
        var existingRisk = await prevention.SaveAsync(SstPrevention.Risks, null, new() { Source = group, Operation = Guid.NewGuid(),
            Name = "Risco ergonômico de teste", Category = "Ergonômico" }, ct);
        Assert.Equal(existingRisk, await ergonomics.LinkRiskAsync(id, new(Assert.IsType<Guid>(secondFinding.Id), existingRisk, Guid.NewGuid(), 1), ct));
        var aetId = await ergonomics.SaveAsync(null, initial with { Operation = Guid.NewGuid(), Kind = SstErgonomics.Aet, Preliminary = id }, ct);
        Assert.Equal(id, (await ergonomics.DetailAsync(aetId, ct)).Input.Preliminary);
        await Assert.ThrowsAsync<InvalidData>(() => ergonomics.SaveAsync(null, initial with { Operation = Guid.NewGuid(), Kind = SstErgonomics.Aet, Group = otherGroup, Preliminary = id }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => ergonomics.SaveAsync(id, linkedDetail.Input with { Operation = Guid.NewGuid(), Findings = [] }, ct));
        await ergonomics.SaveAsync(id, linkedDetail.Input with { Operation = Guid.NewGuid(), Conclusion = "Conclusão fictícia revisada" }, ct);
        var changed = await ergonomics.PreviewAsync(id, ct);
        await ergonomics.PublishAsync(id, new(Guid.NewGuid(), changed.Version, changed.Fingerprint, true), ct);
        var final = await ergonomics.DetailAsync(id, ct);
        Assert.Equal(2, final.Revisions.Count);
        Assert.Equal(report.Content, (await ergonomics.ExportAsync(id, 1, false, ct)).Content);
        await ergonomics.SetActiveAsync(id, final.Input.Version, false, ct);
        Assert.Equal(id, Assert.Single((await ergonomics.ListAsync(new(Search: final.Row.Code, Status: SstErgonomics.Archived), 1, ct)).Rows).Id);
        await ergonomics.SetActiveAsync(id, final.Input.Version + 1, true, ct);

        var other = actor.Units.First(row => row.CompanyId == actor.CompanyId && row.BranchId != actor.BranchId);
        var outsider = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsideAudit = new AccessService(db, outsider);
        var restricted = new SstErgonomics(db, outsider, outsideAudit, product,
            new(db, outsider, outsideAudit, product, storage, verifier), new(db, outsider, outsideAudit, product),
            new(db, outsider, outsideAudit, new(db, outsider, outsideAudit, product), storage, verifier), verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.DetailAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.ExportAsync(id, 1, false, ct));
        Assert.Empty((await restricted.ListAsync(new(Search: initial.Title), 1, ct)).Rows);
        Assert.Equal(2, await db.SstErgonomicRiskLinks.IgnoreQueryFilters().CountAsync(row => row.AssessmentId == id, ct));
        await transaction.RollbackAsync(ct);
    }
}
