using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstCipaInput
{
    public Guid Operation { get; init; }
    public int Version { get; init; }
    public Guid? Establishment { get; init; }
    public string? Title { get; init; }
    public string? Commission { get; init; }
    public string? UnionNotice { get; init; }
    public DateOnly? NoticeDay { get; init; }
    public DateOnly? PreviousMandateEnd { get; init; }
    public DateOnly? RegistrationStart { get; init; }
    public DateOnly? RegistrationEnd { get; init; }
    public DateOnly? ElectionDay { get; init; }
    public TimeOnly? Opens { get; init; }
    public TimeOnly? Closes { get; init; }
    public short? Seats { get; init; }
    public short? Alternates { get; init; }
}
public sealed record SstCipaRegistration(Guid Operation, Guid Worker, DateOnly? RegisteredOn, DateOnly? ServiceSince, int Version);
public sealed record SstCipaAction(Guid Operation, int Version, bool Confirmed, string? Note = null);
public sealed record SstCipaResolveTie(Guid Candidate, int? Order);
public sealed record SstCipaCountInput(Guid Operation, int Version, bool Confirmed, string? Note, List<SstCipaResolveTie>? TieOrder);
public sealed record SstCipaTermInput(Guid Operation, int Version, bool Confirmed, DateOnly? Starts, Guid President, Guid VicePresident,
    List<Guid>? EmployerMembers, List<Guid>? EmployerAlternates);
public sealed record SstCipaSite(Guid Id, Guid EmployerId, string Employer, string Name, bool Active);
public sealed record SstCipaWorker(Guid Id, string Name, string Registration, DateOnly? AdmittedOn);
public sealed record SstCipaFilter(string? Query = null, string? Worker = null, Guid? Employer = null, Guid? Establishment = null,
    string? Status = null, bool Archived = false);
public sealed record SstCipaRow
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public string Title { get; init; } = "";
    public string Employer { get; init; } = "";
    public string Establishment { get; init; } = "";
    public string Status { get; init; } = "";
    public DateOnly ElectionDay { get; init; }
    public byte Round { get; init; }
    public int Candidates { get; init; }
    public int Workers { get; init; }
    public string Code => RecordCode.Format(Number, "CI");
    public DateOnly EventDay => ElectionDay.AddDays(Round - 1);
}
public sealed record SstCipaHistoryRow(string Action, string Actor, DateTimeOffset At, string? Detail);
public sealed record SstCipaDocument(Guid Id, string Kind, string Name, string Actor, DateTimeOffset At);
public sealed record SstCipaResultRow(Guid Candidate, Guid Worker, string Name, string Registration, int Votes, DateOnly ServiceSince, string Result);
public sealed record SstCipaResult(DateOnly ElectionDay, int Round, int Eligible, int Voted, int Blank, int Void, string? TieNote,
    SstCipaResultRow[] Rows);
public sealed record SstCipaMandate(DateOnly Starts, DateOnly Ends, string President, string VicePresident, string[] EmployerMembers, string[] EmployerAlternates);
public sealed record SstCipaRead(SstCipaCycle Cycle, SstCipaSite Site, SstCipaInput Input, SstCipaCandidate[] Candidates,
    SstCipaWorker[] Workers, SstCipaHistoryRow[] History, SstCipaDocument[] Documents, SstCipaResult? Result, SstCipaMandate? Mandate,
    int Participation, int RequiredForRound, bool MayClose);

public sealed partial class SstCipa(TonniDb db, Access access, Product product, AccessService audit, SstCipaBallotBox ballotBox,
    IObjectStore storage, FileVerification verifier)
{
    public const string Title = "CIPA e eleições";
    public const string Draft = "Rascunho";
    public const string Registration = "Inscrições";
    public const string Voting = "Votação";
    public const string Ready = "Aguardando apuração";
    public const string Counted = "Resultado";
    public const string Seated = "Mandato";
    public const string Canceled = "Cancelado";
    public const string Elected = "Titular";
    public const string Alternate = "Suplente";
    public const string NotElected = "Não eleito";
    private const string ResultEvent = "Resultado publicado";
    private const string MandateEvent = "Mandato registrado";
    private const int PageSize = 25;
    public static IReadOnlyList<string> States { get; } = [Draft, Registration, Voting, Ready, Counted, Seated, Canceled];
    public static IReadOnlyList<string> DocumentKinds { get; } = ["Edital de convocação", "Comunicação sindical", "Relação de candidaturas", "Ata de eleição e apuração", "Ata de posse", "Comprovante de treinamento", "Outro documento da CIPA"];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool IsAdministrator => access.Unit.Administrator;
    public bool MayExport => access.Unit.Can(Permission.Reports);
    public DateOnly Today => ballotBox.Today;
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord => rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstCipaCycle> Cycles => Local(db.SstCipaCycles).Where(row => IsAdministrator || row.OwnerId == access.User.Id);
    private IQueryable<SstCipaCandidate> Candidates(Guid id) => Local(db.SstCipaCandidates).Where(row => row.CycleId == id);
    private IQueryable<SstCipaElector> Electors(Guid id) => Local(db.SstCipaElectors).Where(row => row.CycleId == id);
    private IQueryable<SstCipaHistory> History(Guid id) => Local(db.SstCipaHistory).Where(row => row.CycleId == id);
    private IQueryable<SstCipaFile> Files(Guid id) => Local(db.SstCipaFiles).Where(row => row.CycleId == id);

    public void Require()
    {
        if (product.Slug != "sst") throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    private IQueryable<SstCipaSite> Sites() => from site in Local(db.SstEstablishments).AsNoTracking()
        join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
        join client in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on unit.ClientId equals client.Id
        select new SstCipaSite(site.Id, unit.Id, client.Name, site.Name, site.Active && unit.Active);

    public async Task<SstCipaSite[]> SitesAsync(bool includeArchived, CancellationToken ct)
    {
        Require();
        return (await Sites().ToArrayAsync(ct)).Where(row => includeArchived || row.Active).OrderBy(row => row.Employer).ThenBy(row => row.Name).ToArray();
    }

    private IQueryable<SstCipaWorker> Workers(Guid site) => from worker in Local(db.SstWorkers).AsNoTracking()
        join item in Local(db.Catalog).AsNoTracking() on worker.Id equals item.Id
        where worker.EstablishmentId == site && worker.Employment == "Próprio" && item.Active
        select new SstCipaWorker(worker.Id, item.Name, item.Code, worker.AdmittedOn);

    public async Task<(SstCipaRow[] Rows, bool HasNext)> ListAsync(SstCipaFilter filter, int page, CancellationToken ct)
    {
        Require();
        if (filter.Status is { Length: > 0 } state && !States.Contains(state)) throw new InvalidData("Escolha uma situação válida.");
        var term = CompanyService.Text(filter.Query, "Busca", 150, false);
        var workerName = CompanyService.Text(filter.Worker, "Trabalhador", 50, false);
        var code = RecordCode.Parse(term, "CI");
        var registrations = Local(db.SstCipaCandidates).AsNoTracking();
        var electors = Local(db.SstCipaElectors).AsNoTracking();
        var rows = from cycle in Cycles.AsNoTracking()
                   join site in Local(db.SstEstablishments).AsNoTracking() on cycle.EstablishmentId equals site.Id
                   join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
                   join employer in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on unit.ClientId equals employer.Id
                   where cycle.Active != filter.Archived && (!filter.Employer.HasValue || unit.Id == filter.Employer)
                       && (!filter.Establishment.HasValue || site.Id == filter.Establishment)
                       && (string.IsNullOrEmpty(filter.Status) || cycle.Status == filter.Status)
                       && (term == "" || (code.HasValue ? cycle.Number == code : cycle.Title.Contains(term) || site.Name.Contains(term) || employer.Name.Contains(term)))
                       && (workerName == "" || registrations.Any(row => row.CycleId == cycle.Id && row.Worker.Contains(workerName))
                           || electors.Any(row => row.CycleId == cycle.Id && row.Worker.Contains(workerName)))
                   orderby cycle.ElectionDay descending, cycle.Number descending
                   select new SstCipaRow { Id = cycle.Id, Number = cycle.Number, Title = cycle.Title, Employer = employer.Name, Establishment = site.Name,
                       Status = cycle.Status, ElectionDay = cycle.ElectionDay, Round = cycle.Round,
                       Candidates = registrations.Count(row => row.CycleId == cycle.Id && !row.Withdrawn), Workers = cycle.Eligible };
        var found = await rows.Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.cipa_listar", ct);
        return (found.Take(PageSize).ToArray(), found.Length > PageSize);
    }

    public async Task<SstCipaRead> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var cycle = await FindAsync(id, ct);
        var site = await FindSiteAsync(cycle.EstablishmentId, false, ct);
        var candidates = await Candidates(id).AsNoTracking().OrderBy(row => row.Number).ToArrayAsync(ct);
        var workers = cycle.Status is Registration or Counted ? await WorkersAsync(site.Id, ct) : [];
        var events = await History(id).AsNoTracking().OrderByDescending(row => row.At).ThenByDescending(row => row.Id).ToArrayAsync(ct);
        var files = await Files(id).AsNoTracking().OrderByDescending(row => row.At)
            .Select(row => new SstCipaDocument(row.Id, row.Kind, row.Name, row.Actor, row.At)).ToArrayAsync(ct);
        var votes = await ParticipationAsync(id, ct);
        await AuditAsync(id, "sst.cipa_consultar", ct);
        return new(cycle, site, Form(cycle), candidates, workers, events.Select(row => new SstCipaHistoryRow(row.Action, row.Actor, row.At,
            ReadEvent<string>(row.Snapshot, "note"))).ToArray(), files,
            ReadEvent<SstCipaResult>(events.FirstOrDefault(row => row.Action == ResultEvent)?.Snapshot, "result"),
            ReadEvent<SstCipaMandate>(events.FirstOrDefault(row => row.Action == MandateEvent)?.Snapshot, "mandate"),
            votes, SstCipaBallotBox.Quorum(cycle), ballotBox.LocalNow.DateTime >= SstCipaBallotBox.Cutoff(cycle));
    }

    public async Task<Guid> SaveAsync(Guid? id, SstCipaInput input, Upload? file, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        RequireOperation(input.Operation);
        if (id is null && await Cycles.AsNoTracking().Where(row => row.OwnerId == access.User.Id && row.OperationId == input.Operation)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid repeated) return repeated;
        var cycle = id is Guid key ? await FindAsync(key, ct) : new SstCipaCycle { CompanyId = Company, BranchId = Branch,
            OwnerId = access.User.Id, OperationId = input.Operation };
        if (id.HasValue) Check(cycle, input.Version, Draft);
        var site = await FindSiteAsync(input.Establishment, true, ct);
        if (id.HasValue && cycle.EstablishmentId != site.Id) throw new InvalidData("Preserve o estabelecimento definido na criação do ciclo.");
        if (input.NoticeDay is not DateOnly notice || input.RegistrationStart is not DateOnly start || input.RegistrationEnd is not DateOnly end
            || input.ElectionDay is not DateOnly election || notice.Year < 1900 || election.Year > 9997 || notice > start || start > end
            || end.DayNumber - start.DayNumber < 14 || election <= end)
            throw new InvalidData("Informe as datas do edital, inscrições e eleição. As inscrições devem abranger pelo menos 15 dias corridos e terminar antes da eleição.");
        if (input.PreviousMandateEnd is DateOnly last && (last.DayNumber - notice.DayNumber < 60 || last.DayNumber - election.DayNumber < 30))
            throw new InvalidData("Com mandato em curso, a convocação deve anteceder seu fim em 60 dias e a eleição em 30 dias.");
        if (await Local(db.SstCipaCycles).AnyAsync(row => row.Id != cycle.Id && row.EstablishmentId == site.Id
            && row.ElectionDay == election && row.Active && row.Status != Canceled, ct))
            throw new ConcurrentEdit("Já existe um ciclo ativo deste estabelecimento para a data da eleição.");
        if (input.Opens is not TimeOnly opens || input.Closes is not TimeOnly closes || opens >= closes || opens.Second != 0 || closes.Second != 0)
            throw new InvalidData("Informe os horários de abertura e encerramento no mesmo dia, em horas e minutos.");
        if (input.Seats is not short seats || input.Alternates is not short alternates || seats is < 1 or > 100 || alternates is < 0 or > 100)
            throw new InvalidData("Informe de 1 a 100 vagas titulares e de 0 a 100 vagas suplentes conforme o dimensionamento do estabelecimento.");
        cycle.EstablishmentId = site.Id;
        cycle.Title = CompanyService.Text(input.Title, "Descrição do ciclo", 150);
        cycle.Commission = CompanyService.Text(input.Commission, "Comissão eleitoral", 500);
        cycle.UnionNotice = CompanyService.Text(input.UnionNotice, "Referência da comunicação ao sindicato", 160, false);
        cycle.NoticeDay = notice;
        cycle.RegistrationStart = start;
        cycle.RegistrationEnd = end;
        cycle.ElectionDay = election;
        cycle.PreviousMandateEnd = input.PreviousMandateEnd;
        cycle.OpenMinute = (int)opens.ToTimeSpan().TotalMinutes;
        cycle.CloseMinute = (int)closes.ToTimeSpan().TotalMinutes;
        cycle.Seats = seats;
        cycle.Alternates = alternates;
        if (id.HasValue) cycle.Version++;
        else
        {
            var number = await Local(db.SstCipaCycles).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0;
            if (number == ushort.MaxValue) throw new InvalidData("A numeração desta filial foi esgotada.");
            cycle.Number = (ushort)(number + 1);
            db.SstCipaCycles.Add(cycle);
        }
        HistoryEntry(cycle, Guid.NewGuid(), id.HasValue ? "Ciclo editado" : "Ciclo criado", new { notice, start, end, election });
        if (file is not null) await StoreFileAsync(cycle, input.Operation, "Edital de convocação", file, ct);
        else await AuditAsync(cycle.Id, id.HasValue ? "sst.cipa_editar" : "sst.cipa_cadastrar", ct);
        return cycle.Id;
    }

    public async Task OpenRegistrationAsync(Guid id, SstCipaAction input, CancellationToken ct)
    {
        var cycle = await ManageAsync(id, input.Operation, input.Confirmed, ct);
        if (await RepeatedAsync(id, input.Operation, "Inscrições abertas", ct)) return;
        Check(cycle, input.Version, Draft);
        if (cycle.NoticeDay > Today || string.IsNullOrWhiteSpace(cycle.UnionNotice))
            throw new InvalidData("Registre a publicação do edital e a referência da comunicação prévia ao sindicato.");
        await FindSiteAsync(cycle.EstablishmentId, true, ct);
        await TransitionAsync(cycle, Registration, input.Operation, "Inscrições abertas", new { cycle.RegistrationStart, cycle.RegistrationEnd }, ct);
    }

    public async Task<Guid> RegisterAsync(Guid id, SstCipaRegistration input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        RequireOperation(input.Operation);
        var cycle = await FindAsync(id, ct);
        if (await Candidates(id).AsNoTracking().Where(row => row.OperationId == input.Operation).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid repeated)
            return repeated;
        Check(cycle, input.Version, Registration);
        await FindSiteAsync(cycle.EstablishmentId, true, ct);
        if (input.RegisteredOn is not DateOnly day || day < cycle.RegistrationStart || day > cycle.RegistrationEnd || day > Today)
            throw new InvalidData("Informe a data de inscrição dentro do período e até hoje.");
        if (input.ServiceSince is not DateOnly since || since.Year < 1900 || since > day)
            throw new InvalidData("Informe a data comprovada de início no estabelecimento.");
        var person = (await WorkersAsync(cycle.EstablishmentId, ct)).SingleOrDefault(row => row.Id == input.Worker)
            ?? throw new InvalidData("Selecione um trabalhador próprio e ativo deste estabelecimento.");
        if (person.AdmittedOn.HasValue && since < person.AdmittedOn) throw new InvalidData("A data no estabelecimento deve ser igual ou posterior à admissão.");
        if (await Candidates(id).AnyAsync(row => row.WorkerId == input.Worker, ct)) throw new ConcurrentEdit("O trabalhador já consta nas inscrições deste ciclo.");
        var max = await Candidates(id).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0;
        if (max == ushort.MaxValue) throw new InvalidData("A numeração de candidaturas foi esgotada.");
        var row = new SstCipaCandidate { CompanyId = Company, BranchId = Branch, CycleId = id, EstablishmentId = cycle.EstablishmentId,
            WorkerId = person.Id, Worker = person.Name, Registration = person.Registration, ServiceSince = since, RegisteredOn = day,
            OperationId = input.Operation, Number = (ushort)(max + 1) };
        db.SstCipaCandidates.Add(row);
        HistoryEntry(cycle, Guid.NewGuid(), "Candidatura registrada", new { candidate = RecordCode.Format(row.Number, "CA") });
        cycle.Version++;
        await AuditAsync(row.Id, "sst.cipa_inscrever", ct);
        return row.Id;
    }

    public async Task WithdrawAsync(Guid id, Guid candidate, SstCipaAction input, CancellationToken ct)
    {
        var cycle = await ManageAsync(id, input.Operation, input.Confirmed, ct);
        if (await RepeatedAsync(id, input.Operation, "Candidatura retirada", ct)) return;
        Check(cycle, input.Version, Registration);
        var row = await Candidates(id).SingleOrDefaultAsync(item => item.Id == candidate, ct) ?? throw new MissingRecord();
        if (row.Withdrawn) return;
        var note = CompanyService.Text(input.Note, "Motivo da retirada", 500);
        row.Withdrawn = true;
        await TransitionAsync(cycle, Registration, input.Operation, "Candidatura retirada", new { candidate = RecordCode.Format(row.Number, "CA"), note }, ct);
    }

    public async Task PrepareVotingAsync(Guid id, SstCipaAction input, CancellationToken ct)
    {
        var cycle = await ManageAsync(id, input.Operation, input.Confirmed, ct);
        if (await RepeatedAsync(id, input.Operation, "Votação preparada", ct)) return;
        Check(cycle, input.Version, Registration);
        if (Today <= cycle.RegistrationEnd || ballotBox.LocalNow.DateTime >= SstCipaBallotBox.Cutoff(cycle))
            throw new InvalidData("Prepare a urna após o fim das inscrições e antes do encerramento do primeiro dia de votação.");
        await FindSiteAsync(cycle.EstablishmentId, true, ct);
        var people = await WorkersAsync(cycle.EstablishmentId, ct);
        var registered = await Candidates(id).AsNoTracking().Where(row => !row.Withdrawn).Select(row => row.WorkerId).ToArrayAsync(ct);
        var voters = people.Select(row => row.Id).ToHashSet();
        if (registered.Length == 0 || registered.Any(worker => !voters.Contains(worker)))
            throw new InvalidData("Confira se há candidaturas ativas e elegíveis no estabelecimento.");
        cycle.Eligible = people.Length;
        db.SstCipaElectors.AddRange(people.Select(person => new SstCipaElector { CompanyId = Company, BranchId = Branch, CycleId = id,
            EstablishmentId = cycle.EstablishmentId, WorkerId = person.Id, Worker = person.Name, Registration = person.Registration }));
        await TransitionAsync(cycle, Voting, input.Operation, "Votação preparada", new { cycle.Eligible, candidates = registered.Length }, ct);
    }

    public async Task<SstPreventionFile> IssueCodesAsync(Guid id, SstCipaAction input, CancellationToken ct)
    {
        var cycle = await ManageAsync(id, input.Operation, input.Confirmed, ct);
        Check(cycle, input.Version, Voting);
        if (await RepeatedAsync(id, input.Operation, "Códigos emitidos", ct)) throw new ConcurrentEdit("A planilha foi gerada. Confirme outra emissão para substituir os códigos em aberto.");
        if (ballotBox.LocalNow.DateTime >= SstCipaBallotBox.Cutoff(cycle)) throw new InvalidData("O prazo deste dia de votação terminou.");
        var electors = await Electors(id).Where(row => !row.Used).OrderBy(row => row.Worker).ThenBy(row => row.Id).ToArrayAsync(ct);
        if (electors.Length == 0) throw new InvalidData("Todos os eleitores já votaram.");
        var csv = new StringBuilder("Trabalhador;Matrícula;Código individual\r\n");
        foreach (var elector in electors)
        {
            var code = IdentitySecurity.Token();
            elector.TokenHash = IdentitySecurity.Hash(code);
            csv.Append(CsvCell(elector.Worker)).Append(';').Append(CsvCell(elector.Registration)).Append(';').Append(CsvCell(code)).Append("\r\n");
        }
        await TransitionAsync(cycle, Voting, input.Operation, "Códigos emitidos", new { quantity = electors.Length }, ct);
        return new(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), $"{Code(cycle)}-codigos-confidenciais.csv", "text/csv; charset=utf-8");
    }

    public async Task FinishRoundAsync(Guid id, SstCipaAction input, CancellationToken ct)
    {
        var cycle = await ManageAsync(id, input.Operation, input.Confirmed, ct);
        if (await RepeatedAsync(id, input.Operation, null, ct)) return;
        Check(cycle, input.Version, Voting);
        if (ballotBox.LocalNow.DateTime < SstCipaBallotBox.Cutoff(cycle)) throw new InvalidData("Aguarde o horário de encerramento deste dia de votação.");
        var voted = await ParticipationAsync(id, ct);
        var required = SstCipaBallotBox.Quorum(cycle);
        if (voted >= required)
        {
            await TransitionAsync(cycle, Ready, input.Operation, "Votação encerrada", new { cycle.Round, voted, required }, ct);
            return;
        }
        var note = CompanyService.Text(input.Note, "Referência da comunicação da prorrogação ao sindicato", 160);
        if (Today > SstCipaBallotBox.VotingDay(cycle).AddDays(1))
            throw new InvalidData("O prazo de prorrogação para o dia seguinte passou. Registre a ocorrência com a comissão eleitoral.");
        var completed = cycle.Round++;
        await TransitionAsync(cycle, Voting, input.Operation, "Votação prorrogada", new { round = completed, voted, required, note }, ct);
    }

    public async Task<SstCipaResult> PreviewCountAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        var cycle = await FindAsync(id, ct);
        if (!cycle.Active || cycle.Status != Ready) throw new InvalidData("Encerre a votação com quórum válido para conferir a apuração.");
        var result = await CountAsync(cycle, null, null, false, ct);
        await AuditAsync(id, "sst.cipa_prever_apuracao", ct);
        return result;
    }

    public async Task PublishCountAsync(Guid id, SstCipaCountInput input, CancellationToken ct)
    {
        var cycle = await ManageAsync(id, input.Operation, input.Confirmed, ct);
        if (await RepeatedAsync(id, input.Operation, ResultEvent, ct)) return;
        Check(cycle, input.Version, Ready);
        var result = await CountAsync(cycle, input.TieOrder, input.Note, true, ct);
        await TransitionAsync(cycle, Counted, input.Operation, ResultEvent, new { result }, ct);
    }

    public async Task SetMandateAsync(Guid id, SstCipaTermInput input, CancellationToken ct)
    {
        var cycle = await ManageAsync(id, input.Operation, input.Confirmed, ct);
        if (await RepeatedAsync(id, input.Operation, MandateEvent, ct)) return;
        Check(cycle, input.Version, Counted);
        if (input.Starts is not DateOnly start || start <= SstCipaBallotBox.VotingDay(cycle) || start.Year > 9997
            || (cycle.PreviousMandateEnd is DateOnly end && start <= end)) throw new InvalidData("Informe a posse após a eleição e o término do mandato anterior.");
        var result = ReadEvent<SstCipaResult>(await History(id).Where(row => row.Action == ResultEvent).Select(row => row.Snapshot).SingleAsync(ct), "result")
            ?? throw new MissingRecord();
        var elected = result.Rows.SingleOrDefault(row => row.Worker == input.VicePresident && row.Result == Elected)
            ?? throw new InvalidData("Escolha o vice-presidente entre os titulares eleitos.");
        var members = input.EmployerMembers ?? [];
        var alternates = input.EmployerAlternates ?? [];
        var all = members.Concat(alternates).ToArray();
        var representatives = (await WorkersAsync(cycle.EstablishmentId, ct)).ToDictionary(row => row.Id);
        if (members.Count != cycle.Seats || alternates.Count != cycle.Alternates || all.Distinct().Count() != all.Length
            || !members.Contains(input.President) || all.Any(worker => !representatives.ContainsKey(worker)
                || result.Rows.Any(row => row.Worker == worker && row.Result is Elected or Alternate)))
            throw new InvalidData("Informe titulares e suplentes distintos da organização conforme as vagas. Escolha o presidente entre os titulares designados.");
        var mandate = new SstCipaMandate(start, start.AddYears(1).AddDays(-1), representatives[input.President].Name, elected.Name,
            members.Select(worker => representatives[worker].Name).ToArray(), alternates.Select(worker => representatives[worker].Name).ToArray());
        cycle.MandateStart = mandate.Starts;
        cycle.MandateEnd = mandate.Ends;
        await TransitionAsync(cycle, Seated, input.Operation, MandateEvent, new { mandate }, ct);
    }

    public async Task CancelAsync(Guid id, SstCipaAction input, CancellationToken ct)
    {
        var cycle = await ManageAsync(id, input.Operation, input.Confirmed, ct);
        if (await RepeatedAsync(id, input.Operation, "Ciclo cancelado", ct)) return;
        Check(cycle, input.Version, Draft, Registration, Voting);
        if (await ParticipationAsync(id, ct) != 0) throw new InvalidData("O ciclo possui votos registrados. Preserve a urna e siga a orientação da comissão eleitoral.");
        var note = CompanyService.Text(input.Note, "Motivo do cancelamento", 500);
        await TransitionAsync(cycle, Canceled, input.Operation, "Ciclo cancelado", new { note }, ct);
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var cycle = await FindAsync(id, ct);
        if (cycle.Version != version) throw new ConcurrentEdit();
        if (cycle.Active == active) return;
        if (cycle.Status != Canceled && (cycle.Status != Seated || cycle.MandateEnd >= Today))
            throw new InvalidData("Arquive apenas ciclos cancelados ou com mandato encerrado.");
        cycle.Active = active;
        await TransitionAsync(cycle, cycle.Status, Guid.NewGuid(), active ? "Ciclo restaurado" : "Ciclo arquivado", new { active }, ct);
    }

    private async Task<SstCipaResult> CountAsync(SstCipaCycle cycle, List<SstCipaResolveTie>? order, string? reason, bool publish, CancellationToken ct)
    {
        var count = await ballotBox.TallyAsync(cycle, ct);
        var candidates = await Candidates(cycle.Id).AsNoTracking().Where(row => !row.Withdrawn).ToArrayAsync(ct);
        var voted = await ParticipationAsync(cycle.Id, ct);
        var total = count.Values.Sum();
        var options = candidates.Select(row => row.Id.ToString("D")).Append(SstCipaBallotBox.Blank).Append(SstCipaBallotBox.Void).ToHashSet();
        if (voted != total || count.Keys.Any(id => !options.Contains(id))) throw new InvalidData("A quantidade ou as opções das cédulas divergiram. Revise a urna.");
        var results = candidates.Select(row => new SstCipaResultRow(row.Id, row.WorkerId, row.Worker, row.Registration,
            count.GetValueOrDefault(row.Id.ToString("D")), row.ServiceSince, NotElected)).ToArray();
        var groups = results.Where(row => row.Votes > 0).GroupBy(row => (row.Votes, row.ServiceSince)).ToArray();
        var tie = groups.Any(group => group.Count() > 1);
        var note = CompanyService.Text(reason, "Registro da decisão da comissão", 500, false);
        var tieOrder = order ?? [];
        if (tieOrder.Count > candidates.Length || tieOrder.GroupBy(row => row.Candidate).Any(group => group.Count() > 1)
            || tieOrder.Any(row => row.Order is < 1 or > 65535 || !candidates.Any(candidate => candidate.Id == row.Candidate)))
            throw new InvalidData("Confira os campos de ordem dos candidatos empatados.");
        var ranks = tieOrder.Where(row => row.Order.HasValue).ToDictionary(row => row.Candidate, row => row.Order!.Value);
        if (publish && tie && (note.Length == 0 || groups.Any(group => group.Count() > 1
            && (!group.All(row => ranks.ContainsKey(row.Candidate)) || group.Select(row => ranks[row.Candidate]).Distinct().Count() != group.Count()))))
            throw new InvalidData("Para candidatos com os mesmos votos e tempo no estabelecimento, registre a ordem e a decisão da comissão antes de publicar.");
        var sorted = results.OrderByDescending(row => row.Votes).ThenBy(row => row.ServiceSince).ThenBy(row => ranks.GetValueOrDefault(row.Candidate))
            .ThenBy(row => row.Name, StringComparer.CurrentCulture).ThenBy(row => row.Candidate).ToArray();
        if (publish || !tie)
            sorted = sorted.Select((row, index) => row with { Result = row.Votes == 0 ? NotElected
                : index < cycle.Seats ? Elected : index < cycle.Seats + cycle.Alternates ? Alternate : NotElected }).ToArray();
        return new(SstCipaBallotBox.VotingDay(cycle), cycle.Round, cycle.Eligible, voted, count.GetValueOrDefault(SstCipaBallotBox.Blank),
            count.GetValueOrDefault(SstCipaBallotBox.Void), tie ? note : null, sorted);
    }

    private Task<int> ParticipationAsync(Guid id, CancellationToken ct) => Electors(id).AsNoTracking().CountAsync(row => row.Used, ct);
    private async Task<SstCipaWorker[]> WorkersAsync(Guid site, CancellationToken ct) => (await Workers(site).ToArrayAsync(ct))
        .OrderBy(row => row.Name).ThenBy(row => row.Registration).ToArray();
    private async Task<SstCipaSite> FindSiteAsync(Guid? id, bool active, CancellationToken ct) => (await SitesAsync(!active, ct))
        .SingleOrDefault(site => site.Id == id) ?? throw new InvalidData("Escolha um estabelecimento ativo desta filial.");
    private async Task<SstCipaCycle> FindAsync(Guid id, CancellationToken ct) => await Cycles.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task<SstCipaCycle> ManageAsync(Guid id, Guid operation, bool confirmed, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        RequireOperation(operation);
        if (!confirmed) throw new InvalidData("Confirme a operação da comissão eleitoral.");
        await LockAsync(ct);
        return await FindAsync(id, ct);
    }

    private static void Check(SstCipaCycle cycle, int version, params string[] expected)
    {
        if (cycle.Version != version) throw new ConcurrentEdit();
        if (!cycle.Active || !expected.Contains(cycle.Status)) throw new InvalidData("A etapa atual do ciclo não permite esta operação.");
    }
    private static void RequireOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Atualize o formulário e tente novamente.");
    }
    private async Task<bool> RepeatedAsync(Guid id, Guid operation, string? action, CancellationToken ct)
    {
        var previous = await History(id).Where(row => row.OperationId == operation).Select(row => row.Action).SingleOrDefaultAsync(ct);
        if (previous is not null && action is not null && previous != action) throw new ConcurrentEdit("Identificador de operação já utilizado neste ciclo.");
        return previous is not null;
    }
    private void HistoryEntry(SstCipaCycle cycle, Guid operation, string action, object snapshot) => db.SstCipaHistory.Add(new()
    {
        CompanyId = Company, BranchId = Branch, CycleId = cycle.Id, OperationId = operation, Action = action, Actor = access.User.Name,
        At = DateTimeOffset.UtcNow, Snapshot = JsonSerializer.Serialize(snapshot)
    });

    private Task TransitionAsync(SstCipaCycle cycle, string status, Guid operation, string action, object snapshot, CancellationToken ct)
    {
        cycle.Status = status;
        cycle.Version++;
        HistoryEntry(cycle, operation, action, snapshot);
        return AuditAsync(cycle.Id, "sst.cipa_etapa", ct, action);
    }
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
    private async Task AuditAsync(Guid id, string action, CancellationToken ct, string? detail = null)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }
    private static T? ReadEvent<T>(string? json, string key)
    {
        if (json is null) return default;
        using var data = JsonDocument.Parse(json);
        return data.RootElement.TryGetProperty(key, out var value) ? value.Deserialize<T>() : default;
    }
    public static string Code(SstCipaCycle cycle) => RecordCode.Format(cycle.Number, "CI");
    private static SstCipaInput Form(SstCipaCycle cycle) => new() { Version = cycle.Version, Establishment = cycle.EstablishmentId, Title = cycle.Title,
        Commission = cycle.Commission, UnionNotice = cycle.UnionNotice, NoticeDay = cycle.NoticeDay, PreviousMandateEnd = cycle.PreviousMandateEnd,
        RegistrationStart = cycle.RegistrationStart, RegistrationEnd = cycle.RegistrationEnd, ElectionDay = cycle.ElectionDay,
        Opens = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(cycle.OpenMinute)), Closes = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(cycle.CloseMinute)),
        Seats = cycle.Seats, Alternates = cycle.Alternates };
    private static string CsvCell(string value)
    {
        var prefix = value.TrimStart().Length > 0 && "=+-@".Contains(value.TrimStart()[0]) ? "'" : "";
        return "\"" + prefix + value.Replace("\"", "\"\"") + "\"";
    }
}
