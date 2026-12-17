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
    public async Task SstQuestionnaireTextRequiresCollectiveThresholdAndKeepsVerbatimAnswersOutOfReports()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var product = Products.Find("sst")!;
        var audit = new AccessService(db, actor);
        var structure = new SstStructure(db, actor, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var people = new SstRelationships(db, structure, actor, audit, storage, verifier);
        var prevention = new SstPrevention(db, actor, audit, product, storage, verifier);
        var ergonomics = new SstErgonomics(db, actor, audit, product, prevention, new(db, actor, audit, product),
            new(db, actor, audit, structure, storage, verifier), verifier);
        var protection = new EphemeralDataProtectionProvider();
        var surveys = new SstQuestionnaires(db, actor, audit, product, protection);
        var participant = new SstQuestionnaireResponses(db, product, protection);

        var label = "Respostas fictícias " + Guid.NewGuid().ToString("N")[..8];
        var now = SstTrainings.Today;
        var employer = await new CompanyService(db, actor, audit).AddClientAsync(new(label, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Local fictício", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = site, Name = "Grupo fictício", Environment = "Operação", Roles = [role] }, ct);
        var professional = await people.SavePersonAsync(null, new("Pessoa fictícia", "Engenharia", label, "Ergonomia", now.AddDays(30), employer), ct);
        var evaluation = await ergonomics.SaveAsync(null, new() { Operation = Guid.NewGuid(), Group = group, Professional = professional,
            Title = label, Kind = SstErgonomics.Psychosocial, Day = now, Method = "Observação", Participation = "Consulta coletiva",
            Conclusion = "Acompanhar as condições de trabalho", Findings = [new(Hazard: "Organização", Category: "Psicossocial",
                Exposure: "Rotina de trabalho", Measure: "Acompanhar a rotina")] }, ct);

        var draft = new SstQuestionnaireDraft(Guid.NewGuid(), 0, evaluation, label, now.AddDays(1), 5,
            ["As pausas foram realizadas?", "Como foi a organização?", "Como foi a comunicação?"]);
        var id = await surveys.SaveAsync(null, draft, ct);
        var change = new SstQuestionnaireWeightChange(1, [new(1, SstQuestionnaires.Descriptive, "Organização do trabalho", "Alta", null, null),
            new(2, SstQuestionnaires.Descriptive, "Comunicação", "Baixa", null, null)]);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveWeightsAsync(id, new(1,
            [new(1, SstQuestionnaires.Descriptive, null, null, null, [3])]), ct));
        await surveys.SaveWeightsAsync(id, change, ct);
        var codes = await OpenWithCodes(id, 6);
        var reviewFilter = new SstQuestionnaireReviewFilter(evaluation, site, employer, group, id);
        const string marker = "Conteúdo fictício privativo";
        for (var index = 0; index < codes.Length; index++)
        {
            var form = await participant.OpenAsync(id, codes[index], ct);
            Assert.Equal(SstQuestionnaires.Choices, form.Options[0]);
            Assert.Empty(form.Options[1]);
            if (index == 0)
            {
                await Assert.ThrowsAsync<InvalidData>(() => participant.RecordAsync(id, form.Ticket, [0, 0, -1], new Dictionary<int, string?>(), ct));
                await Assert.ThrowsAsync<InvalidData>(() => participant.RecordAsync(id, form.Ticket, [0, -1, -1],
                    new Dictionary<int, string?> { [0] = marker }, ct));
                await Assert.ThrowsAsync<InvalidData>(() => participant.RecordAsync(id, form.Ticket, [0, -1, -1],
                    new Dictionary<int, string?> { [1] = new string('a', 1501) }, ct));
            }
            var text = new Dictionary<int, string?> { [1] = index < 5 ? $"{marker} {index}" : "   " };
            if (index < 2) text[2] = "Texto com amostra insuficiente";
            await participant.RecordAsync(id, form.Ticket, [0, -1, -1], text, ct);
            await Assert.ThrowsAsync<InvalidData>(() => participant.RecordAsync(id, form.Ticket, [0, -1, -1], text, ct));
        }
        var stored = await db.SstQuestionnaireTexts.AsNoTracking().Where(row => row.QuestionnaireId == id).ToArrayAsync(ct);
        Assert.Equal(7, stored.Length);
        Assert.All(stored, row => Assert.DoesNotContain(marker, row.ProtectedText));
        Assert.Empty((await surveys.ReviewListAsync(reviewFilter, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => surveys.ReviewTextAsync(stored.First().Id, new(1, 0), ct));
        var open = await surveys.DetailAsync(id, ct);
        await surveys.ChangeStatusAsync(id, new(open.Row.Version, SstQuestionnaires.Closed), ct);

        var available = await surveys.ReviewListAsync(reviewFilter, 1, ct);
        Assert.Equal((5, 5, 0, 0), (available.Total, available.Pending, available.Reviewed, available.Progress));
        Assert.All(available.Rows, row => Assert.Contains(marker, row.Text));
        Assert.Empty((await surveys.ReviewListAsync(reviewFilter with { Category = "Comunicação" }, 1, ct)).Rows);
        Assert.Empty((await surveys.ReviewListAsync(reviewFilter with { Group = Guid.NewGuid() }, 1, ct)).Rows);
        Assert.Empty((await surveys.ReviewListAsync(reviewFilter with { Employer = Guid.NewGuid() }, 1, ct)).Rows);
        Assert.Empty((await surveys.ReviewListAsync(reviewFilter with { Site = Guid.NewGuid() }, 1, ct)).Rows);
        Assert.Empty((await surveys.ReviewListAsync(reviewFilter with { Questionnaire = Guid.NewGuid() }, 1, ct)).Rows);
        var small = stored.First(row => row.Position == 2);
        await Assert.ThrowsAsync<MissingRecord>(() => surveys.ReviewTextAsync(small.Id, new(1, 0), ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.ReviewTextAsync(available.Rows[0].Id, new(1, null), ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.ReviewTextAsync(available.Rows[0].Id, new(1, 11), ct));

        var weights = new[] { -6, -4, 0, 2, 3 };
        await surveys.ReviewTextAsync(available.Rows[0].Id, new(1, weights[0]), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => surveys.ReviewTextAsync(available.Rows[0].Id, new(1, 3), ct));
        Assert.False((await surveys.DetailAsync(id, ct)).Results[1].IsDisclosed);
        Assert.Single((await surveys.ReviewListAsync(reviewFilter with { Status = SstQuestionnaires.Reviewed }, 1, ct)).Rows);
        for (var index = 1; index < weights.Length; index++)
            await surveys.ReviewTextAsync(available.Rows[index].Id, new(available.Rows[index].Version, weights[index]), ct);
        var reviewed = await surveys.ReviewListAsync(reviewFilter with { Status = SstQuestionnaires.PendingReview }, 1, ct);
        Assert.Empty(reviewed.Rows);
        Assert.Equal((5, 100), (reviewed.Reviewed, reviewed.Progress));
        var detail = await surveys.DetailAsync(id, ct);
        Assert.Equal(-1m, detail.Results[1].Score);
        Assert.Equal(5, detail.Results[1].ReviewedCount);
        Assert.False(detail.Results[2].IsDisclosed);
        var exported = System.Text.Json.JsonSerializer.Serialize(await surveys.ExportAsync(id, ct));
        Assert.DoesNotContain(marker, exported);
        Assert.DoesNotContain("Texto com amostra insuficiente", exported);
        var climate = await surveys.ClimateReportAsync(new(evaluation, site, employer, group), false, ct);
        Assert.Equal(2, climate.EligibleQuestions);
        Assert.Equal(5, Assert.Single(climate.Surveys).Results[1].ReviewedCount);
        await surveys.SetEvidenceAsync(id, new(detail.Row.Version, detail.AssessmentVersion, true), ct);
        var preview = await ergonomics.PreviewAsync(evaluation, ct);
        Assert.Contains(preview.Report.Lines, line => line.Contains("5 respostas revisadas") && line.Contains("-1,00"));
        Assert.DoesNotContain(preview.Report.Lines, line => line.Contains(marker));
        var reviewedIds = available.Rows.Select(answer => answer.Id).ToArray();
        Assert.Equal(5, await db.Audit.CountAsync(row => row.Action == "sst.psicossocial_avaliar_texto" && row.CompanyId == actor.CompanyId
            && reviewedIds.Contains(row.EntityId), ct));

        var canceled = await surveys.SaveAsync(null, draft with { Operation = Guid.NewGuid(), Title = label + " cancelada" }, ct);
        await surveys.SaveWeightsAsync(canceled, change, ct);
        var canceledCode = Assert.Single(await OpenWithCodes(canceled, 1));
        var canceledForm = await participant.OpenAsync(canceled, canceledCode, ct);
        await participant.RecordAsync(canceled, canceledForm.Ticket, [0, -1, -1], new Dictionary<int, string?> { [1] = marker }, ct);
        var beforeCancel = await surveys.DetailAsync(canceled, ct);
        await surveys.ChangeStatusAsync(canceled, new(beforeCancel.Row.Version, SstQuestionnaires.Canceled), ct);
        Assert.False(await db.SstQuestionnaireTexts.AnyAsync(row => row.QuestionnaireId == canceled, ct));

        var branch = actor.Units.First(unit => unit.CompanyId == actor.CompanyId && unit.BranchId != actor.BranchId);
        var outsider = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var restricted = new SstQuestionnaires(db, outsider, new(db, outsider), product, protection);
        Assert.Empty((await restricted.ReviewListAsync(reviewFilter, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.ReviewTextAsync(available.Rows[0].Id, new(2, 0), ct));
        var technician = await SignIn(db, "tecnico", actor.CompanyId, actor.BranchId);
        var denied = new SstQuestionnaires(db, technician, new(db, technician), product, protection);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.ReviewListAsync(reviewFilter, 1, ct));

        async Task<string[]> OpenWithCodes(Guid questionnaire, int count)
        {
            await surveys.ChangeStatusAsync(questionnaire, new(2, SstQuestionnaires.Open), ct);
            return await surveys.IssueAsync(questionnaire, new(Guid.NewGuid(), 3, count), ct);
        }
    }
}
