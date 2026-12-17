using System.Data;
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
    public async Task SstQuestionnaireSavesOnlyCollectiveCountsAndPreservesThemInThePublishedAssessment()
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

        var label = "Coleta fictícia " + Guid.NewGuid().ToString("N")[..8];
        var now = SstTrainings.Today;
        var employer = await new CompanyService(db, actor, audit).AddClientAsync(new(label, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Local fictício", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Setor fictício" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new() { Parent = site, Name = "Grupo fictício", Environment = "Operação", Roles = [role] }, ct);
        var professional = await people.SavePersonAsync(null, new("Pessoa fictícia", "Engenharia", label, "Ergonomia", now.AddDays(40), employer), ct);
        var evaluation = await ergonomics.SaveAsync(null, new() { Operation = Guid.NewGuid(), Group = group, Professional = professional,
            Title = label, Kind = SstErgonomics.Psychosocial, Day = now, Method = "Observação das condições de trabalho",
            Participation = "Consulta coletiva", Conclusion = "Registrar recomendações preventivas",
            Findings = [new(Hazard: "Organização de pausas", Category: "Psicossocial", Exposure: "Acompanhamento da atividade", Measure: "Rever a distribuição das pausas")] }, ct);

        var draft = new SstQuestionnaireDraft(Guid.NewGuid(), 0, evaluation, label, now.AddDays(3), 5,
            ["As pausas foram respeitadas?", "Os horários foram informados?"], [7, 4, 2, 1, 0]);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveAsync(null, draft with { Minimum = 1 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveAsync(null, draft with { Weights = [12, 4, 2, 1, 0] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveAsync(null, draft with { Weights = [5] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveAsync(null, draft with { Questions = ["Mesma pergunta", "Mesma pergunta"] }, ct));
        var survey = await surveys.SaveAsync(null, draft, ct);
        Assert.Equal(survey, await surveys.SaveAsync(null, draft, ct));
        var filtered = await surveys.ListAsync(label, evaluation, site, SstQuestionnaires.Draft, 1, ct, employer, group);
        var saved = Assert.Single(filtered.Rows);
        Assert.Equal(survey, saved.Id);
        Assert.Equal("Grupo fictício", saved.Group);
        Assert.Null(saved.OpenedAt);
        Assert.Empty((await surveys.ListAsync(label, evaluation, site, null, 1, ct, employer, Guid.NewGuid())).Rows);
        Assert.Empty((await surveys.ListAsync(label, evaluation, site, null, 1, ct, Guid.NewGuid(), group)).Rows);
        await surveys.SaveAsync(survey, draft with { Version = 1, Title = label + " revisada", Weights = null }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => surveys.SaveAsync(survey, draft with { Version = 1 }, ct));
        await surveys.ChangeStatusAsync(survey, new(2, SstQuestionnaires.Open), ct);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveAsync(survey, draft with { Version = 3 }, ct));
        var batch = new SstQuestionnaireBatch(Guid.NewGuid(), 3, 6);
        var codes = await surveys.IssueAsync(survey, batch, ct);
        Assert.Equal(codes, await surveys.IssueAsync(survey, batch, ct));
        Assert.Equal(6, codes.Distinct().Count());
        await Assert.ThrowsAsync<InvalidData>(() => participant.OpenAsync(survey, new string('0', 32), ct));
        for (var i = 0; i < 5; i++)
        {
            var form = await participant.OpenAsync(survey, codes[i], ct);
            Assert.Equal(2, form.Questions.Length);
            if (i == 0) await Assert.ThrowsAsync<InvalidData>(() => participant.RecordAsync(survey, form.Ticket, [0], ct));
            await participant.RecordAsync(survey, form.Ticket, [i, i == 0 ? 4 : 5], ct);
            await Assert.ThrowsAsync<InvalidData>(() => participant.RecordAsync(survey, form.Ticket, [i, 1], ct));
        }
        Assert.Equal([codes[5]], await surveys.DownloadCodesAsync(survey, batch.Operation, ct));
        var collecting = await surveys.DetailAsync(survey, ct);
        Assert.Equal(5, collecting.Row.Responses);
        Assert.NotNull(collecting.Row.OpenedAt);
        Assert.Null(collecting.Row.EndedAt);
        Assert.Equal(draft.Weights!, collecting.Weights);
        Assert.Empty(collecting.Results);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.ExportAsync(survey, ct));
        var climateFilter = new SstQuestionnaireClimateFilter(evaluation, site, employer, group);
        Assert.Empty((await surveys.ClimateReportAsync(climateFilter, false, ct)).Surveys);
        var tooSmall = await surveys.SaveAsync(null, draft with { Operation = Guid.NewGuid(), Title = label + " piloto", Weights = null }, ct);
        var selected = new SstQuestionnaireSelection(survey, collecting.Row.Version);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.CloseSelectedAsync([selected, selected], ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.CloseSelectedAsync([selected, new(tooSmall, 1)], ct));
        await surveys.ChangeStatusAsync(tooSmall, new(1, SstQuestionnaires.Open), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => surveys.CloseSelectedAsync([selected, new(tooSmall, 1)], ct));
        Assert.Equal(SstQuestionnaires.Open, (await surveys.DetailAsync(survey, ct)).Row.Status);
        await Assert.ThrowsAsync<MissingRecord>(() => surveys.CloseSelectedAsync([selected, new(Guid.NewGuid(), 1)], ct));
        var selection = new[] { selected, new SstQuestionnaireSelection(tooSmall, 2) };
        await surveys.CloseSelectedAsync(selection, ct);
        await surveys.CloseSelectedAsync(selection, ct);
        await Assert.ThrowsAsync<InvalidData>(() => participant.OpenAsync(survey, codes[5], ct));
        Assert.False(await db.SstQuestionnairePasses.AnyAsync(row => row.QuestionnaireId == survey && row.ProtectedCode != null, ct));
        var tallied = await surveys.DetailAsync(survey, ct);
        Assert.Equal(collecting.Row.OpenedAt, tallied.Row.OpenedAt);
        Assert.True(tallied.Row.EndedAt >= tallied.Row.OpenedAt);
        Assert.Equal(new[] { 1, 1, 1, 1, 1, 0 }, tallied.Results[0].Counts);
        Assert.Equal(2.8m, tallied.Results[0].Score);
        Assert.Null(tallied.Results[1].Counts);
        Assert.Null(tallied.Results[1].Score);
        Assert.True(tallied.MayInclude);

        var withheld = await surveys.DetailAsync(tooSmall, ct);
        Assert.Equal(SstQuestionnaires.DefaultWeights, withheld.Weights);
        Assert.Equal(tallied.Row.EndedAt, withheld.Row.EndedAt);
        Assert.False(withheld.MayInclude);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SetEvidenceAsync(tooSmall, new(withheld.Row.Version, withheld.AssessmentVersion, true), ct));
        var reports = await surveys.ExportSelectedAsync([survey, tooSmall], ct);
        Assert.Equal(2.8m, reports[0].Results[0].Score);
        Assert.Empty(reports[1].Results);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.ExportSelectedAsync([tooSmall], ct));

        var climate = await surveys.ClimateReportAsync(climateFilter, false, ct);
        Assert.Equal(now.AddDays(-29), climate.From);
        Assert.Equal(now, climate.To);
        Assert.Equal((2, 1, 1), (climate.Surveys.Count, climate.WithResults, climate.EligibleQuestions));
        var disclosed = climate.Surveys.Single(row => row.Survey.Id == survey);
        Assert.Equal(2.8m, disclosed.Results[0].Score);
        Assert.Null(disclosed.Results[1].Counts);
        Assert.Null(disclosed.Results[1].Score);
        Assert.Empty(climate.Surveys.Single(row => row.Survey.Id == tooSmall).Results);
        Assert.Empty((await surveys.ClimateReportAsync(climateFilter with { Employer = Guid.NewGuid() }, false, ct)).Surveys);
        Assert.Empty((await surveys.ClimateReportAsync(climateFilter with { Site = Guid.NewGuid() }, false, ct)).Surveys);
        Assert.Empty((await surveys.ClimateReportAsync(climateFilter with { Group = Guid.NewGuid() }, false, ct)).Surveys);
        Assert.Empty((await surveys.ClimateReportAsync(climateFilter with { Assessment = Guid.NewGuid() }, false, ct)).Surveys);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.ClimateReportAsync(climateFilter with { Period = "31" }, false, ct));

        var tracked = await db.SstQuestionnaires.SingleAsync(row => row.Id == tooSmall, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        var firstInstant = TimeZoneInfo.ConvertTimeToUtc(now.AddDays(-29).ToDateTime(TimeOnly.MinValue), zone);
        tracked.EndedAt = firstInstant.AddSeconds(-1);
        tracked.OpenedAt = firstInstant.AddHours(-2);
        await db.SaveChangesAsync(ct);
        Assert.Equal(survey, Assert.Single((await surveys.ClimateReportAsync(climateFilter, true, ct)).Surveys).Survey.Id);
        Assert.Equal(2, (await surveys.ClimateReportAsync(climateFilter with { Period = "60" }, false, ct)).Surveys.Count);
        tracked.EndedAt = firstInstant;
        await db.SaveChangesAsync(ct);
        Assert.Equal(2, (await surveys.ClimateReportAsync(climateFilter, false, ct)).Surveys.Count);
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "sst.psicossocial_exportar_clima" && row.ActorId == actor.User.Id
            && row.CompanyId == actor.CompanyId && row.BranchId == actor.BranchId, ct));

        var mixedDraft = draft with
        {
            Operation = Guid.NewGuid(),
            Title = label + " com regras",
            Questions = ["As pausas ocorreram?", "Houve carga excessiva?", "Como avalia a comunicação?"],
            Weights = null
        };
        var mixed = await surveys.SaveAsync(null, mixedDraft, ct);
        Assert.All((await surveys.ReadWeightsAsync(mixed, ct)).Questions, question => Assert.Equal(SstQuestionnaires.Scale, question.Kind));
        var binary = new SstQuestionnaireWeightInput(1, SstQuestionnaires.Binary, "Carga de trabalho", "Grave", null, [-7, 2]);
        var multiple = new SstQuestionnaireWeightInput(2, SstQuestionnaires.Multiple, "Comunicação", "Baixa",
            ["Adequada", "Confusa", "Instável"], [6, -4, -2]);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveWeightsAsync(mixed, new(1, [binary with { Weights = [-11, 2] }]), ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveWeightsAsync(mixed, new(1, [binary with { Category = "Desconhecida" }]), ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveWeightsAsync(mixed, new(1, [multiple with { Labels = ["Opção", "opção"] }]), ct));
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveWeightsAsync(mixed, new(1, [binary, binary]), ct));
        await surveys.SaveWeightsAsync(mixed, new(1, [binary, multiple]), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => surveys.SaveWeightsAsync(mixed, new(1, [binary]), ct));
        await surveys.SaveWeightsAsync(mixed, new(2, [new(0, null, null, "Alta", null, null),
            binary with { Severity = "Alta", Weights = [8, 8] }], true), ct);
        var reordered = new[] { mixedDraft.Questions![2], mixedDraft.Questions[0], mixedDraft.Questions[1] };
        await surveys.SaveAsync(mixed, mixedDraft with { Version = 3, Questions = reordered, Weights = [1, 2, 3, 4, 5] }, ct);
        var configured = await surveys.ReadWeightsAsync(mixed, ct);
        Assert.Equal(reordered, configured.Questions.Select(question => question.Question));
        Assert.Equal([-7, 2], configured.Questions[2].Options.Select(option => option.Weight));
        Assert.Equal("Alta", configured.Questions[2].Severity);
        Assert.Equal("Alta", configured.Questions[1].Severity);
        Assert.Equal([1, 2, 3, 4, 5], configured.Questions[1].Options.Select(option => option.Weight));
        await surveys.ChangeStatusAsync(mixed, new(4, SstQuestionnaires.Open), ct);
        await Assert.ThrowsAsync<InvalidData>(() => surveys.SaveWeightsAsync(mixed, new(5, [binary]), ct));
        var mixedPasses = await surveys.IssueAsync(mixed, new(Guid.NewGuid(), 5, 5), ct);
        for (var index = 0; index < mixedPasses.Length; index++)
        {
            var publicForm = await participant.OpenAsync(mixed, mixedPasses[index], ct);
            Assert.Equal(["Adequada", "Confusa", "Instável", SstQuestionnaires.Abstain], publicForm.Options[0]);
            Assert.Equal(["Sim", "Não", SstQuestionnaires.Abstain], publicForm.Options[2]);
            if (index == 0) await Assert.ThrowsAsync<InvalidData>(() => participant.RecordAsync(mixed, publicForm.Ticket, [1, 0, 3], ct));
            await participant.RecordAsync(mixed, publicForm.Ticket, [index == 0 ? 0 : 1, 0, 0], ct);
        }
        var mixedOpen = await surveys.DetailAsync(mixed, ct);
        await surveys.ChangeStatusAsync(mixed, new(mixedOpen.Row.Version, SstQuestionnaires.Closed), ct);
        var mixedReport = await surveys.ExportAsync(mixed, ct);
        Assert.Equal([-2m, 1m, -7m], mixedReport.Select(result => result.Score!.Value));
        Assert.Equal([1, 4, 0, 0], mixedReport[0].Counts);
        Assert.Equal("Comunicação", mixedReport[0].Category);
        Assert.Contains("Confusa 4", mixedReport[0].Distribution());
        Assert.Equal("Alta", mixedReport[2].Severity);
        var climateWithRules = await surveys.ClimateReportAsync(climateFilter, false, ct);
        Assert.Contains(climateWithRules.Surveys, item => item.Survey.Id == mixed && item.Results[0].Score == -2);

        var oldPreview = await ergonomics.PreviewAsync(evaluation, ct);
        await surveys.SetEvidenceAsync(survey, new(tallied.Row.Version, tallied.AssessmentVersion, true), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ergonomics.PublishAsync(evaluation, new(Guid.NewGuid(), oldPreview.Version, oldPreview.Fingerprint, true), ct));
        var preview = await ergonomics.PreviewAsync(evaluation, ct);
        Assert.Contains(preview.Report.Lines, line => line.StartsWith(draft.Questions![0], StringComparison.Ordinal));
        Assert.Contains(preview.Report.Lines, line => line.Contains("Pontuação média: 2,80", StringComparison.Ordinal));
        Assert.DoesNotContain(preview.Report.Lines, line => line.StartsWith(draft.Questions![1], StringComparison.Ordinal));
        await ergonomics.PublishAsync(evaluation, new(Guid.NewGuid(), preview.Version, preview.Fingerprint, true), ct);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString((await ergonomics.ExportAsync(evaluation, 1, false, ct)).Content));
        var published = await ergonomics.DetailAsync(evaluation, ct);
        var finding = Assert.Single(published.PublishedFindings);
        var risk = await ergonomics.LinkRiskAsync(evaluation, new(Assert.IsType<Guid>(finding.Id), null, Guid.NewGuid(), 1), ct);
        Assert.Equal(group, (await prevention.ReadAsync(SstPrevention.Risks, risk, ct)).GroupId);
        Assert.Equal(5, await db.SstQuestionnairePasses.CountAsync(row => row.QuestionnaireId == survey && row.Used, ct));

        var unit = actor.Units.First(row => row.CompanyId == actor.CompanyId && row.BranchId != actor.BranchId);
        var outside = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        var restricted = new SstQuestionnaires(db, outside, new(db, outside), product, protection);
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.DetailAsync(survey, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.ExportAsync(survey, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.ExportSelectedAsync([survey, tooSmall], ct));
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.CloseSelectedAsync(selection, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.ReadWeightsAsync(mixed, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.SaveWeightsAsync(mixed, new(1, [binary]), ct));
        Assert.Empty((await restricted.ClimateReportAsync(climateFilter, false, ct)).Surveys);
        var technician = await SignIn(db, "tecnico", actor.CompanyId, actor.BranchId);
        var denied = new SstQuestionnaires(db, technician, new(db, technician), product, protection);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.ClimateReportAsync(climateFilter, true, ct));
        await tx.RollbackAsync(ct);
    }
}
