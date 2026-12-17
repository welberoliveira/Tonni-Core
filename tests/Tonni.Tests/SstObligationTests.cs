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
    public async Task SstObligationPortfolioKeepsExactDeadlineBandsAndScopedRecentResolutions()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var today = SstAgenda.Today;
        var stamp = "Carteira fictícia " + Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new(stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = stamp, Responsible = "Teste" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operador", Sector = "Operação" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Name = "Trabalhador exclusivo " + stamp, Code = stamp, Employment = "Próprio" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = site, Name = "Grupo demonstrativo", Environment = "Operação", Roles = [role], Workers = [worker] }, ct);
        var portfolio = For(admin);
        var filter = new SstAgendaFilter(Site: site, Employer: employer, Group: group, Kind: "Convocação");
        var overdue = await ScheduleAsync(-1, admin.User.Id);
        var dueToday = await ScheduleAsync(0, tech.User.Id);
        var seventh = await ScheduleAsync(7, tech.User.Id);
        var eighth = await ScheduleAsync(8, admin.User.Id);
        var thirtieth = await ScheduleAsync(30, admin.User.Id);
        var following = await ScheduleAsync(31, admin.User.Id);
        var ignored = await ScheduleAsync(-2, admin.User.Id);
        await portfolio.DismissAsync(new(SstAgenda.Manual, ignored, today.AddDays(-2), 0, true, "Teste do prazo ignorado"), ct);

        Assert.Equal([overdue], Ids(await ReadAsync(SstAgenda.Overdue)));
        Assert.Equal([dueToday, seventh], Ids(await ReadAsync(SstAgenda.NextSeven)));
        Assert.Equal([eighth, thirtieth], Ids(await ReadAsync(SstAgenda.DaysEightToThirty)));
        Assert.Equal([overdue, dueToday, seventh], Ids(await ReadAsync("sete")));
        Assert.Equal([overdue, dueToday, seventh, eighth, thirtieth], Ids(await ReadAsync("trinta")));
        Assert.Equal([ignored], Ids(await ReadAsync("ignoradas")));
        Assert.Equal([overdue, dueToday, seventh, eighth, thirtieth, following], Ids(await ReadAsync("abertas")));
        Assert.Equal(new(1, 2, 2), (await ReadAsync("ignoradas")).Counts);
        Assert.Equal(new(0, 1, 0), (await portfolio.ObligationsAsync(filter with { From = today.AddDays(1), To = today.AddDays(7) }, 1, 25, ct)).Counts);
        Assert.Equal(6, (await portfolio.ObligationsAsync(filter with { Search = "Trabalhador exclusivo" }, 1, 25, ct)).Total);
        Assert.Equal(0, (await portfolio.ObligationsAsync(filter with { Group = Guid.NewGuid() }, 1, 25, ct)).Total);
        Assert.Equal(0, (await portfolio.ObligationsAsync(filter with { Employer = Guid.NewGuid() }, 1, 25, ct)).Total);
        Assert.Equal([dueToday, seventh], Ids(await For(tech).ObligationsAsync(filter with { Mine = true }, 1, 25, ct)));
        Assert.Equal([overdue, eighth, thirtieth, following], Ids(await portfolio.ObligationsAsync(filter with { Mine = true }, 1, 25, ct)));
        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var empty = await For(outside).ObligationsAsync(filter, 1, 25, ct);
        Assert.Empty(empty.Rows);
        Assert.Equal(new(0, 0, 0), empty.Counts);

        var resolved = await ScheduleAsync(-120, admin.User.Id);
        var older = await ScheduleAsync(-121, admin.User.Id);
        await portfolio.ChangeAsync(resolved, new(1, SstAgenda.Held, null), ct);
        await portfolio.ChangeAsync(older, new(1, SstAgenda.Held, null), ct);
        (await db.SstAgendaActivities.SingleAsync(row => row.Id == older, ct)).ClosedAt = DateTimeOffset.UtcNow.AddDays(-100);
        await db.SaveChangesAsync(ct);
        Assert.Equal([resolved], Ids(await ReadAsync(SstAgenda.RecentlyResolved)));
        Assert.Equal([older, resolved], Ids(await ReadAsync("resolvidas")));
        await portfolio.ChangeAsync(resolved, new(2, SstAgenda.Planned, "Reabertura fictícia"), ct);
        Assert.Empty((await ReadAsync(SstAgenda.RecentlyResolved)).Rows);

        var prevention = new SstPrevention(db, admin, audit, product, storage, verifier);
        var risk = await prevention.SaveAsync(SstPrevention.Risks, null, new()
            { Source = group, Name = "Risco fictício", Category = SstPrevention.Categories[0] }, ct);
        var actionInput = new SstPreventionInput
            { Source = risk, Name = "Ação fictícia", Assignee = admin.User.Id, Deadline = today.AddDays(-120) };
        var action = await prevention.SaveAsync(SstPrevention.Actions, null, actionInput, ct);
        await prevention.SaveAsync(SstPrevention.Actions, action, actionInput with { Version = 1, State = "Em andamento" }, ct);
        await prevention.SaveAsync(SstPrevention.Actions, action, actionInput with { Version = 2, State = "Concluído", Control = "Medida fictícia" }, ct);
        var recentActions = filter with { Kind = "Ação preventiva", Status = SstAgenda.RecentlyResolved };
        Assert.Equal([action], Ids(await portfolio.ObligationsAsync(recentActions, 1, 25, ct)));
        await prevention.SaveAsync(SstPrevention.Actions, action, actionInput with { Version = 3, State = "Em andamento" }, ct);
        Assert.Empty((await portfolio.ObligationsAsync(recentActions, 1, 25, ct)).Rows);

        var assessment = today.AddYears(-2);
        var programInput = new SstPreventionInput
        {
            Source = group, Responsible = "Equipe fictícia", Program = new()
            { RiskAssessmentOn = assessment, ManagementCertificateUntil = assessment.AddYears(3).AddDays(-1) }
        };
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveAsync(SstPrevention.Programs, null,
            programInput with { Program = new() { RiskAssessmentOn = today.AddDays(1) } }, ct));
        var program = await prevention.SaveAsync(SstPrevention.Programs, null, programInput, ct);
        var review = filter with { Kind = SstAgenda.RiskReviewKind, From = today.AddDays(-1), To = today.AddYears(3).AddDays(1) };
        Assert.Empty((await portfolio.ObligationsAsync(review, 1, 25, ct)).Rows);
        var preview = await prevention.PreviewAsync(program, ct);
        Assert.Equal(assessment.AddYears(2), preview.RiskReviewDueOn);
        var firstEdition = await prevention.IssueAsync(program, Guid.NewGuid(), preview.Fingerprint, ct);
        var deadline = Assert.Single((await portfolio.ObligationsAsync(review, 1, 25, ct)).Rows);
        Assert.Equal(program, deadline.Id);
        Assert.Equal(SstAgenda.RiskReview, deadline.Source);
        Assert.Equal(assessment, deadline.LegalReferenceDay);
        Assert.Equal(preview.RiskReviewDueOn, deadline.Day);
        Assert.False(portfolio.MayManageObligation(deadline));
        Assert.Empty((await For(outside).ObligationsAsync(review, 1, 25, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => portfolio.DismissAsync(
            new(SstAgenda.RiskReview, program, deadline.Day, 0, true, "Tentativa fictícia de ignorar"), ct));

        var reevaluated = today.AddDays(-1);
        programInput = programInput with { Program = new() { RiskAssessmentOn = reevaluated, ManagementCertificateUntil = reevaluated.AddYears(3) } };
        await prevention.SaveAsync(SstPrevention.Programs, program, programInput with { Version = 1 }, ct);
        Assert.Equal(deadline.Day, Assert.Single((await portfolio.ObligationsAsync(review, 1, 25, ct)).Rows).Day);
        preview = await prevention.PreviewAsync(program, ct);
        await prevention.IssueAsync(program, Guid.NewGuid(), preview.Fingerprint, ct);
        deadline = Assert.Single((await portfolio.ObligationsAsync(review, 1, 25, ct)).Rows);
        Assert.Equal(reevaluated.AddYears(3), deadline.Day);
        Assert.Equal(reevaluated, deadline.LegalReferenceDay);
        Assert.Equal(assessment.AddYears(2), (await prevention.RevisionsAsync(program, ct)).Single(row => row.Id == firstEdition).RiskReviewDueOn);
        await prevention.SaveAsync(SstPrevention.Programs, program,
            programInput with { Version = 2, Responsible = "Equipe atualizada", Program = new() }, ct);
        preview = await prevention.PreviewAsync(program, ct);
        Assert.Null(preview.RiskReviewDueOn);
        await prevention.IssueAsync(program, Guid.NewGuid(), preview.Fingerprint, ct);
        Assert.Equal(deadline.Day, Assert.Single((await portfolio.ObligationsAsync(review, 1, 25, ct)).Rows).Day);

        var accidentService = new SstAccidents(db, structure, prevention, admin, audit, storage, verifier);
        var incidentTime = new DateTimeOffset(today.AddDays(-1).ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero);
        var accident = await accidentService.SaveAsync(null, new(site, worker, group, admin.User.Id, incidentTime,
            "Descrição fictícia reservada à investigação", null, SstAccidents.Open, AccidentType: "Típico"), null, ct);
        var unrelated = await accidentService.SaveAsync(null, new(site, worker, null, admin.User.Id, incidentTime.AddHours(1),
            "Fora do grupo de exposição", null, SstAccidents.Open, AccidentType: "Típico"), null, ct);
        var notice = new SstPgrReviewInput(Guid.NewGuid(), today, "Mudança que afeta os riscos", "Mudança de processo fictícia.");
        var manual = await prevention.RegisterReviewAsync(program, notice, ct);
        Assert.Equal(manual, await prevention.RegisterReviewAsync(program, notice, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => prevention.RegisterReviewAsync(program, notice with { Note = "Outro evento fictício." }, ct));
        var canceled = await prevention.RegisterReviewAsync(program,
            notice with { Operation = Guid.NewGuid(), Reason = "Mudança de requisito legal" }, ct);
        await prevention.CancelReviewAsync(program, canceled, "Registro fictício em duplicidade", ct);
        var pending = await prevention.ReviewOccurrencesAsync(program, ct);
        Assert.Equal(4, pending.Count);
        Assert.DoesNotContain(pending, item => item.SourceId == unrelated);
        Assert.Contains(pending, item => item.SourceId == accident && item.Note is null);
        Assert.Contains(pending, item => item.SourceId == action && item.Source == SstPrevention.ActionReview);
        Assert.Contains(pending, item => item.EventId == canceled && item.CancellationReason is not null);
        var eventFilter = filter with { Kind = SstAgenda.ReviewOccurrenceKind, From = today.AddDays(-1), To = today };
        Assert.Equal(3, (await portfolio.ObligationsAsync(eventFilter, 1, 25, ct)).Total);
        Assert.Empty((await For(outside).ObligationsAsync(eventFilter, 1, 25, ct)).Rows);
        Assert.Empty((await For(tech).ObligationsAsync(eventFilter, 1, 25, ct)).Rows);
        var techPrevention = new SstPrevention(db, tech, new AccessService(db, tech), product, storage, verifier);
        await Assert.ThrowsAsync<AccessDenied>(() => techPrevention.ReviewOccurrencesAsync(program, ct));
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SetActiveAsync(SstPrevention.Programs, program, 3, false, ct));
        await prevention.SaveAsync(SstPrevention.Programs, program,
            programInput with { Version = 3, Program = new() { RiskAssessmentOn = today } }, ct);
        var stale = await prevention.PreviewAsync(program, ct);
        Assert.Equal(3, stale.PendingReviews!.Count);
        var ciparequest = await prevention.RegisterReviewAsync(program, notice with { Operation = Guid.NewGuid(),
            Reason = "Solicitação justificada de trabalhadores ou da CIPA" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => prevention.IssueAsync(program, Guid.NewGuid(), stale.Fingerprint, ct, confirmReviews: true));
        preview = await prevention.PreviewAsync(program, ct);
        Assert.True(preview.PendingReviews!.All(preview.CoversReview));
        await Assert.ThrowsAsync<InvalidData>(() => prevention.IssueAsync(program, Guid.NewGuid(), preview.Fingerprint, ct));
        var operation = Guid.NewGuid();
        var legalEdition = await prevention.IssueAsync(program, operation, preview.Fingerprint, ct, confirmReviews: true);
        Assert.Equal(legalEdition, await prevention.IssueAsync(program, operation, preview.Fingerprint, ct, confirmReviews: true));
        Assert.Empty((await portfolio.ObligationsAsync(eventFilter, 1, 25, ct)).Rows);
        var resolvedReviews = await portfolio.ObligationsAsync(eventFilter with { Status = SstAgenda.RecentlyResolved }, 1, 25, ct);
        Assert.Equal(4, resolvedReviews.Total);
        Assert.All(resolvedReviews.Rows, item => { Assert.Equal(program, item.RelatedProgram); Assert.Equal("Revisão 4", item.Subject); });
        var linked = await prevention.ReviewOccurrencesAsync(program, ct);
        Assert.Equal(legalEdition, linked.Single(row => row.EventId == ciparequest).RevisionId);
        Assert.Equal(legalEdition, linked.Single(row => row.SourceId == action).RevisionId);
        Assert.Equal(legalEdition, linked.Single(row => row.SourceId == accident).RevisionId);
        var pdf = System.Text.Encoding.Latin1.GetString((await prevention.IssuedPdfAsync(program, legalEdition, ct)).Content);
        Assert.Contains("Ocorrências tratadas nesta revisão", pdf);
        Assert.DoesNotContain("reservada à investigação", pdf);
        Assert.DoesNotContain("Mudança de processo fictícia.", pdf);
        await Assert.ThrowsAsync<InvalidData>(() => prevention.CancelReviewAsync(program, manual, "Tentativa fictícia de cancelar", ct));

        for (var day = 40; day < 61; day++) await ScheduleAsync(day, admin.User.Id);
        var first = await ReadAsync("abertas");
        Assert.Equal(28, first.Total);
        Assert.Equal(25, first.Rows.Count);
        Assert.True(first.HasNext);
        var next = await portfolio.ObligationsAsync(filter, 2, 25, ct);
        Assert.Equal(3, next.Rows.Count);
        Assert.False(next.HasNext);
        Assert.Empty(Ids(first).Intersect(Ids(next)));
        Assert.Equal(28, (await portfolio.ObligationsAsync(filter, 1, 50, ct)).Rows.Count);
        await Assert.ThrowsAsync<InvalidData>(() => portfolio.ObligationsAsync(filter, 1, 9, ct));
        await Assert.ThrowsAsync<InvalidData>(() => portfolio.ObligationsAsync(filter with { Status = "desconhecida" }, 1, 25, ct));

        SstAgenda For(Access actor)
        {
            var scopedAudit = new AccessService(db, actor);
            var scopedStructure = new SstStructure(db, actor, scopedAudit, product);
            var prevention = new SstPrevention(db, actor, scopedAudit, product, storage, verifier);
            return new(db, scopedStructure, prevention, new(db, scopedStructure, prevention, actor, scopedAudit, storage, verifier), actor, scopedAudit);
        }

        Task<Guid> ScheduleAsync(int offset, Guid owner) => portfolio.SaveAsync(null, new(site, worker, group, owner, "Convocação",
            $"Prazo fictício {offset}", today.AddDays(offset), null, null), ct);
        Task<SstObligationPage> ReadAsync(string status) => portfolio.ObligationsAsync(filter with { Status = status }, 1, 25, ct);
        static Guid[] Ids(SstObligationPage result) => result.Rows.Select(row => row.Id).ToArray();
    }
}
