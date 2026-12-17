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
    public async Task CipaElectionProtectsVotesAndPreservesQuorumResultsAndMandate()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var audit = new AccessService(db, actor);
        var store = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var structure = new SstStructure(db, actor, audit, product);
        var clock = new CipaTestClock();
        var day = new DateOnly(2026, 11, 18);
        clock.Set(day.AddDays(-2), 10);
        var protection = new EphemeralDataProtectionProvider();
        var ballotBox = new SstCipaBallotBox(db, product, protection, clock);
        var cipa = new SstCipa(db, actor, product, audit, ballotBox, store, verifier);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, actor, audit).AddClientAsync(new("Empregador de CIPA " + stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Estabelecimento de CIPA", Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Setor fictício" }, ct);
        var workers = new Guid[7];
        for (var index = 0; index < workers.Length; index++)
            workers[index] = await structure.SaveAsync(SstStructure.Workers, null, new() { Parent = site, Role = role, Code = $"{stamp}{index}",
                Name = $"Pessoa fictícia {index}", Employment = "Próprio", AdmittedOn = new DateOnly(2020, 1, 1).AddMonths(index) }, ct);
        var external = await structure.SaveAsync(SstStructure.Workers, null, new() { Parent = site, Role = role, Code = stamp + "X",
            Name = "Pessoa terceirizada fictícia", Employment = "Terceiro" }, ct);
        var input = new SstCipaInput { Operation = Guid.NewGuid(), Title = "Eleição fictícia " + stamp, Establishment = site, Commission = "Comissão de demonstração",
            NoticeDay = day.AddDays(-19), RegistrationStart = day.AddDays(-18), RegistrationEnd = day.AddDays(-4), ElectionDay = day,
            Opens = new(8, 0), Closes = new(17, 0), Seats = 1, Alternates = 1 };
        await Assert.ThrowsAsync<InvalidData>(() => cipa.SaveAsync(null, input with { RegistrationEnd = day.AddDays(-5) }, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => cipa.SaveAsync(null, input with { PreviousMandateEnd = day.AddDays(10) }, null, ct));
        var document = PdfReport.Create("Edital de demonstração", ["Eleição fictícia"]);
        static Upload Wrap(byte[] bytes) => new("edital-ficticio.pdf", new MemoryStream(bytes), bytes.Length);
        var id = await cipa.SaveAsync(null, input, Wrap(document), ct);
        Assert.Equal(id, await cipa.SaveAsync(null, input, null, ct));
        Assert.Single(store.Files);
        var state = await cipa.DetailAsync(id, ct);
        Assert.Equal(SstCipa.Draft, state.Cycle.Status);
        Assert.Equal(document, (await cipa.FileAsync(id, Assert.Single(state.Documents).Id, ct)).Content);
        SstCipaAction Operation(SstCipaRead value, string? note = null) => new(Guid.NewGuid(), value.Cycle.Version, true, note);
        await Assert.ThrowsAsync<InvalidData>(() => cipa.OpenRegistrationAsync(id, Operation(state), ct));
        await cipa.SaveAsync(id, state.Input with { Operation = Guid.NewGuid(), UnionNotice = "Protocolo fictício" }, null, ct);
        var start = Operation(await cipa.DetailAsync(id, ct));
        await cipa.OpenRegistrationAsync(id, start, ct);
        await cipa.OpenRegistrationAsync(id, start, ct);
        state = await cipa.DetailAsync(id, ct);
        Assert.Equal(SstCipa.Registration, state.Cycle.Status);
        var application = new SstCipaRegistration(Guid.NewGuid(), external, day.AddDays(-5), new DateOnly(2020, 1, 5), state.Cycle.Version);
        await Assert.ThrowsAsync<InvalidData>(() => cipa.RegisterAsync(id, application, ct));
        var firstApplication = application with { Worker = workers[0] };
        var first = await cipa.RegisterAsync(id, firstApplication, ct);
        Assert.Equal(first, await cipa.RegisterAsync(id, firstApplication, ct));
        state = await cipa.DetailAsync(id, ct);
        var second = await cipa.RegisterAsync(id, application with { Operation = Guid.NewGuid(), Worker = workers[1],
            ServiceSince = new DateOnly(2020, 2, 2), Version = state.Cycle.Version }, ct);
        state = await cipa.DetailAsync(id, ct);
        var withdrawn = await cipa.RegisterAsync(id, application with { Operation = Guid.NewGuid(), Worker = workers[2],
            ServiceSince = new DateOnly(2020, 3, 2), Version = state.Cycle.Version }, ct);
        await cipa.WithdrawAsync(id, withdrawn, Operation(await cipa.DetailAsync(id, ct), "Retirada fictícia"), ct);
        state = await cipa.DetailAsync(id, ct);
        Assert.True(state.Candidates.Single(row => row.Id == withdrawn).Withdrawn);
        var candidateFilter = new SstCipaCandidateFilter(null, employer, site, "registradas", false);
        var directory = await cipa.CandidateDirectoryAsync(candidateFilter, 1, ct);
        Assert.Equal(new[] { first, second }.Order(), directory.Items.Select(row => row.Id).Order());
        Assert.Equal(withdrawn, Assert.Single((await cipa.CandidateDirectoryAsync(candidateFilter with { Status = "retiradas" }, 1, ct)).Items).Id);
        Assert.Equal(first, Assert.Single((await cipa.CandidateDirectoryAsync(candidateFilter with { Search = "Pessoa fictícia 0" }, 1, ct)).Items).Id);
        Assert.All(directory.Items, row => Assert.Equal(id, row.CycleId));
        AssertPdf(await cipa.ExportAsync(id, "inscricao", first, false, ct));
        var prepared = Operation(state);
        await cipa.PrepareVotingAsync(id, prepared, ct);
        await cipa.PrepareVotingAsync(id, prepared, ct);
        state = await cipa.DetailAsync(id, ct);
        Assert.Equal(workers.Length, state.Cycle.Eligible);
        Assert.Equal(4, state.RequiredForRound);
        AssertPdf(await cipa.ExportAsync(id, "candidaturas", null, false, ct));
        var codes = await cipa.IssueCodesAsync(id, Operation(state), ct);
        var accessCodes = Encoding.UTF8.GetString(codes.Content).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(line => line.Split(';')[2].Trim('"')).ToArray();
        Assert.Equal(workers.Length, accessCodes.Length);
        Assert.All(accessCodes, code => Assert.Equal(64, code.Length));
        await Assert.ThrowsAsync<InvalidData>(() => ballotBox.IdentifyAsync(id, accessCodes[0], ct));
        clock.Set(day, 10);
        await Assert.ThrowsAsync<InvalidData>(() => ballotBox.IdentifyAsync(id, "codigo-invalido", ct));
        var ballot = await ballotBox.IdentifyAsync(id, accessCodes[0], ct);
        Assert.Equal(2, ballot.Candidates.Count);
        Assert.DoesNotContain(ballot.Candidates, row => row.Id == withdrawn);
        Assert.DoesNotContain(accessCodes[0], ballot.Ticket);
        await Assert.ThrowsAsync<InvalidData>(() => ballotBox.CastAsync(id, ballot.Ticket, withdrawn.ToString("D"), ct));
        await ballotBox.CastAsync(id, ballot.Ticket, second.ToString("D"), ct);
        await Assert.ThrowsAsync<InvalidData>(() => ballotBox.CastAsync(id, ballot.Ticket, first.ToString("D"), ct));
        Assert.Equal(1, await db.SstCipaBallots.CountAsync(row => row.CycleId == id, ct));
        var protectedChoice = await db.SstCipaBallots.Where(row => row.CycleId == id).Select(row => row.ProtectedChoice).SingleAsync(ct);
        Assert.DoesNotContain(second.ToString("D"), protectedChoice);
        Assert.False(await db.SstCipaElectors.AnyAsync(row => row.CycleId == id && row.TokenHash == accessCodes[0], ct));
        Assert.Null((await cipa.DetailAsync(id, ct)).Result);
        await Assert.ThrowsAsync<InvalidData>(() => cipa.PreviewCountAsync(id, ct));
        state = await cipa.DetailAsync(id, ct);
        await Assert.ThrowsAsync<InvalidData>(() => cipa.FinishRoundAsync(id, Operation(state), ct));
        clock.Set(day, 18);
        state = await cipa.DetailAsync(id, ct);
        await Assert.ThrowsAsync<InvalidData>(() => cipa.FinishRoundAsync(id, Operation(state), ct));
        await cipa.FinishRoundAsync(id, Operation(state, "Comunicação fictícia da primeira prorrogação"), ct);
        state = await cipa.DetailAsync(id, ct);
        Assert.Equal(2, state.Cycle.Round);
        Assert.Equal(3, state.RequiredForRound);
        Assert.Equal(1, state.Participation);
        clock.Set(day.AddDays(1), 10);
        var nextBallot = await ballotBox.IdentifyAsync(id, accessCodes[1], ct);
        await ballotBox.CastAsync(id, nextBallot.Ticket, first.ToString("D"), ct);
        clock.Set(day.AddDays(1), 18);
        await cipa.FinishRoundAsync(id, Operation(await cipa.DetailAsync(id, ct), "Comunicação fictícia da segunda prorrogação"), ct);
        state = await cipa.DetailAsync(id, ct);
        Assert.Equal(3, state.Cycle.Round);
        Assert.Equal(0, state.RequiredForRound);
        clock.Set(day.AddDays(2), 18);
        await cipa.FinishRoundAsync(id, Operation(state), ct);
        state = await cipa.DetailAsync(id, ct);
        Assert.Equal(SstCipa.Ready, state.Cycle.Status);
        var preview = await cipa.PreviewCountAsync(id, ct);
        Assert.Equal(2, preview.Voted);
        Assert.Equal(first, preview.Rows[0].Candidate);
        Assert.Equal(SstCipa.Elected, preview.Rows[0].Result);
        Assert.Equal(SstCipa.Alternate, preview.Rows[1].Result);
        AssertPdf(await cipa.ExportAsync(id, "apuracao", null, true, ct));
        var count = new SstCipaCountInput(Guid.NewGuid(), state.Cycle.Version, true, null, null);
        await cipa.PublishCountAsync(id, count, ct);
        await cipa.PublishCountAsync(id, count, ct);
        state = await cipa.DetailAsync(id, ct);
        Assert.Equal(3, state.Result!.Round);
        var term = new SstCipaTermInput(Guid.NewGuid(), state.Cycle.Version, true, day.AddDays(3), workers[3], workers[0], [workers[3]], [workers[4]]);
        await Assert.ThrowsAsync<InvalidData>(() => cipa.SetMandateAsync(id, term with { VicePresident = workers[1] }, ct));
        await cipa.SetMandateAsync(id, term, ct);
        state = await cipa.DetailAsync(id, ct);
        Assert.Equal(SstCipa.Seated, state.Cycle.Status);
        Assert.Equal(term.Starts!.Value.AddYears(1).AddDays(-1), state.Mandate!.Ends);
        AssertPdf(await cipa.ExportAsync(id, "posse", null, false, ct));
        Assert.Equal(id, Assert.Single((await cipa.ListAsync(new(Worker: "Pessoa fictícia 0", Employer: employer, Status: SstCipa.Seated), 1, ct)).Rows).Id);

        var prevention = new SstPrevention(db, actor, audit, product, store, verifier);
        var agenda = new SstAgenda(db, structure, prevention, new(db, structure, prevention, actor, audit, store, verifier), actor, audit);
        var scheduled = await agenda.CalendarAsync(new(Site: site, From: day, To: day.AddDays(10)), ct);
        Assert.Contains(scheduled, row => row.Id == id && row.Kind == SstAgenda.CipaElection && row.Day == day.AddDays(2));
        Assert.Contains(scheduled, row => row.Id == id && row.Kind == SstAgenda.CipaPossession && row.Day == term.Starts);
        clock.Set(state.Mandate.Ends.AddDays(1), 10);
        await cipa.SetActiveAsync(id, state.Cycle.Version, false, ct);
        var archived = await cipa.DetailAsync(id, ct);
        Assert.False(archived.Cycle.Active);
        Assert.Empty((await cipa.CandidateDirectoryAsync(candidateFilter, 1, ct)).Items);
        Assert.Equal(2, (await cipa.CandidateDirectoryAsync(candidateFilter with { Archived = true }, 1, ct)).Total);
        AssertPdf(await cipa.ExportAsync(id, "apuracao", null, false, ct));
        await cipa.SetActiveAsync(id, archived.Cycle.Version, true, ct);

        var sibling = actor.Units.First(row => row.CompanyId == actor.CompanyId && row.BranchId != actor.BranchId);
        var outside = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var other = new SstCipa(db, outside, product, new(db, outside), ballotBox, store, verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => other.DetailAsync(id, ct));
        Assert.Empty((await other.CandidateDirectoryAsync(candidateFilter, 1, ct)).Items);
        await Assert.ThrowsAsync<MissingRecord>(() => other.FileAsync(id, state.Documents[0].Id, ct));
        await transaction.RollbackAsync(ct);
    }

    private static void AssertPdf(SstPreventionFile file) => Assert.Equal("%PDF", Encoding.ASCII.GetString(file.Content.AsSpan(0, 4)));

    private sealed class CipaTestClock : TimeProvider
    {
        private DateTimeOffset current;
        public void Set(DateOnly day, int hour) => current = new(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(-3));
        public override DateTimeOffset GetUtcNow() => current.ToUniversalTime();
    }
}
