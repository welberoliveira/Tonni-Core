using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstAgendaInput(Guid? Site, Guid? Worker, Guid? Group, Guid? Responsible, string? Kind, string? Title,
    DateOnly? Day, DateOnly? DueOn, string? Note, int Version = 0, Guid? Operation = null);
public sealed record SstAgendaTransition(int Version, string? Status, string? Reason);
public sealed record SstObligationChange(string? Source, Guid Id, DateOnly Day, int Version, bool Ignore, string? Reason);
public sealed record SstAgendaFilter(Guid? Site = null, Guid? Employer = null, Guid? Group = null, Guid? Responsible = null,
    string? Kind = null, string? Search = null, DateOnly? From = null, DateOnly? To = null, string? Status = null, bool Mine = false);
public sealed record SstAgendaItem(Guid Id, Guid Site, Guid? Group, Guid? ResponsibleId, string Responsible, string Source, string Kind,
    string Title, ushort Number, string Prefix, DateOnly Day, string Status, Guid EmployerId, string Employer, string Establishment,
    SstObligationDismissal? Dismissal = null, string Subject = "",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? LegalReferenceDay = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RelatedProgram = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EsocialPreparationLink? EsocialPreparation = null)
{
    public string Code => RecordCode.Format(Number, Prefix);
    public bool Ignored => Dismissal?.Active == true;
    internal bool ResolvedRecently { get; init; }
}
public sealed record SstAgendaPageResult(IReadOnlyList<SstAgendaItem> Rows, bool HasNext);
public sealed record SstObligationCounts(int Overdue, int NextSeven, int DaysEightToThirty);
public sealed record SstObligationPage(IReadOnlyList<SstAgendaItem> Rows, bool HasNext, int Total, SstObligationCounts Counts);
public sealed record SstAgendaItemChange(string Action, DateTimeOffset Changed, string Author, string? Detail);
public sealed record SstAgendaDetail(SstAgendaActivity Record, string Employer, string Establishment, string Group,
    IReadOnlyList<SstAgendaItemChange> History);
public sealed record SstAgendaSite(Guid Id, Guid EmployerId, string Employer, string Establishment, string? StateCode = null, string? EmployerGroup = null);

public sealed partial class SstAgenda(TonniDb db, SstStructure structure, SstPrevention prevention, SstInspections inspections,
    Access access, AccessService audit, SstEsocialEvents? esocial = null)
{
    public const string Planned = "Agendada";
    public const string Held = "Realizada";
    public const string Canceled = "Cancelada";
    public const string Manual = "agenda";
    public const string Action = "acoes";
    public const string Program = "pgr";
    public const string RiskReview = "pgr-revisao-riscos";
    public const string RiskReviewKind = "Revisão da avaliação de riscos";
    public const string ReviewOccurrence = "pgr-ocorrencia";
    public const string ReviewOccurrenceKind = "Reavaliação de riscos por ocorrência";
    public const string EsocialDeadlineSource = "esocial-preparacao";
    public const string EsocialDeadlineKind = "Preparação do eSocial";
    public const string Inspection = "inspecoes";
    public const string Training = "treinamentos";
    public const string Equipment = "epis";
    public const string Exam = "exames";
    public const string ExamKind = "Exame ocupacional";
    public const string Pcmso = "pcmso";
    public const string PcmsoAnnual = "pcmso-relatorio-analitico";
    public const string PcmsoAnnualKind = "Relatório analítico do PCMSO";
    public const string Cipa = "cipa";
    public const string CipaElection = "Eleição da CIPA";
    public const string CipaPossession = "Posse da CIPA";
    public const string Prefix = "AG";
    public const int PageSize = 25;
    public const string Overdue = "vencidas";
    public const string NextSeven = "proximos-sete";
    public const string DaysEightToThirty = "oito-a-trinta";
    public const string RecentlyResolved = "resolvidas-90-dias";
    public static IReadOnlyList<int> ObligationPageSizes { get; } = [25, 50, 100, 250];
    public static DateOnly Today => SstTrainings.Today;
    public static IReadOnlyList<string> ManualKinds { get; } = ["Inspeção", "Treinamento", "Convocação", "Revisão documental"];
    public static IReadOnlyList<string> AllKinds { get; } = [.. ManualKinds, "Ação preventiva", "Revisão do PGR", "Renovação de treinamento", "Troca de EPI", ExamKind, "Revisão do PCMSO", RiskReviewKind, ReviewOccurrenceKind, PcmsoAnnualKind, EsocialDeadlineKind, CipaElection, CipaPossession];
    public static IReadOnlyList<string> Statuses { get; } = [Planned, Held, Canceled];
    public static IReadOnlyList<(string Key, string Label)> ObligationStates { get; } =
        [("abertas", "Todas em aberto"), (Overdue, "Vencidas"), (NextSeven, "Vencem em até 7 dias"),
            (DaysEightToThirty, "Vencem em 8 a 30 dias"), ("sete", "Vencidas e até 7 dias"), ("trinta", "Vencidas e até 30 dias"),
            ("ignoradas", "Ignoradas"), (RecentlyResolved, "Resolvidas (90 dias)"), ("resolvidas", "Todas as resolvidas"), ("todas", "Todas")];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid CurrentUser => access.User.Id;
    public bool Administrator => access.Unit.Administrator;
    public void Require() => structure.Require();
    public bool MayEdit(SstAgendaActivity row) => row.Status == Planned && (Administrator || row.ResponsibleId == CurrentUser);
    public bool MayManageObligation(SstAgendaItem row) => row.Source is not (Exam or Pcmso or RiskReview or ReviewOccurrence or PcmsoAnnual or EsocialDeadlineSource) && row.Status == Planned && (Administrator || row.ResponsibleId == CurrentUser);
    private IQueryable<SstAgendaActivity> Visible => Local(db.SstAgendaActivities).Where(row => Administrator || row.ResponsibleId == CurrentUser);

    public async Task<IReadOnlyList<SstAgendaSite>> SitesAsync(bool activeOnly, CancellationToken ct)
    {
        Require();
        return await (from site in Local(db.SstEstablishments).AsNoTracking()
                      join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
                      join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                      where !activeOnly || site.Active && unit.Active
                      orderby client.Name, site.Name, site.Id
                      select new SstAgendaSite(site.Id, unit.Id, client.Name, site.Name, site.StateCode, unit.EmployerGroup)).ToArrayAsync(ct);
    }

    public async Task<SstAgendaDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var site = await (from establishment in Local(db.SstEstablishments).AsNoTracking()
                          join unit in Local(db.ClientUnits).AsNoTracking() on establishment.ClientUnitId equals unit.Id
                          join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                          where establishment.Id == row.EstablishmentId
                          select new { establishment.Name, Employer = client.Name }).SingleAsync(ct);
        var group = row.GroupId is Guid groupId ? await Local(db.SstGroups).AsNoTracking().Where(item => item.Id == groupId)
            .Select(item => item.Name).SingleOrDefaultAsync(ct) : null;
        var history = await (from entry in Local(db.Audit).AsNoTracking()
                             join person in db.Accounts.AsNoTracking() on entry.ActorId equals person.Id
                             where entry.EntityId == id && entry.Action.StartsWith("sst.agenda_atividade_")
                             orderby entry.Created descending, entry.Id descending
                             select new SstAgendaItemChange(entry.Action, entry.Created, person.Name, entry.Detail))
            .Take(100).ToArrayAsync(ct);
        return new(row, site.Employer, site.Name, group ?? "", history);
    }

    public async Task<Guid> SaveAsync(Guid? id, SstAgendaInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var operation = input.Operation.GetValueOrDefault();
        if (operation == Guid.Empty) operation = Guid.NewGuid();
        if (!id.HasValue && await Visible.Where(row => row.OperationId == operation).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid saved)
            return saved;
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new SstAgendaActivity
        {
            CompanyId = Company, BranchId = Branch, Status = Planned, OperationId = operation
        };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (id.HasValue && !MayEdit(row)) throw new InvalidData("Reabra a atividade antes de alterar os dados.");
        if (!ManualKinds.Contains(input.Kind)) throw new InvalidData("Selecione um tipo de atividade válido.");
        if (input.Day is not DateOnly day || day.Year < 1000 || input.DueOn < day)
            throw new InvalidData("Informe uma data válida e um prazo igual ou posterior à atividade.");
        var site = await structure.ActiveEstablishmentAsync(input.Site, ct);
        if (id.HasValue && row.EstablishmentId != site.Id) throw new InvalidData("O estabelecimento é definido na abertura.");
        var person = (await prevention.AssigneesAsync(ct)).SingleOrDefault(assignee => assignee.Id == input.Responsible)
            ?? throw new InvalidData("Selecione um responsável com permissão operacional da filial.");
        if (input.Group.HasValue && !await Local(db.SstGroups).AnyAsync(group => group.Id == input.Group && group.EstablishmentId == site.Id && group.Active, ct))
            throw new InvalidData("Selecione um grupo de exposição ativo do estabelecimento.");
        string workerName = "";
        if (input.Worker is Guid worker)
        {
            if (input.Kind != "Convocação") throw new InvalidData("Vincule trabalhadores às atividades de convocação.");
            var profile = await structure.GetAsync(SstStructure.Workers, worker, ct);
            if (!profile.Active || profile.Form.Parent != site.Id || input.Group.HasValue && !await Local(db.SstGroupWorkers)
                    .AnyAsync(link => link.GroupId == input.Group && link.WorkerId == worker, ct))
                throw new InvalidData("Vincule um trabalhador ativo no estabelecimento e no grupo selecionado.");
            workerName = profile.Title;
        }
        row.EstablishmentId = site.Id;
        row.WorkerId = input.Worker;
        row.Worker = workerName;
        row.GroupId = input.Group;
        row.ResponsibleId = person.Id;
        row.Responsible = person.Label;
        row.Kind = input.Kind!;
        row.Title = CompanyService.Text(input.Title, "Atividade", 150);
        row.Note = CompanyService.Text(input.Note, "Anotações", 1200, false);
        row.Day = day;
        row.DueOn = input.DueOn;
        if (id.HasValue) row.Version++;
        else
        {
            var next = (await Local(db.SstAgendaActivities).Select(item => (int?)item.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de atividades chegou ao limite.");
            row.Number = (ushort)next;
            db.SstAgendaActivities.Add(row);
        }
        await AuditAsync(row.Id, id.HasValue ? "sst.agenda_atividade_editar" : "sst.agenda_atividade_cadastrar", null, ct);
        return row.Id;
    }

    public async Task ChangeAsync(Guid id, SstAgendaTransition input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        var action = input.Status switch
        {
            Held when row.Status == Planned && row.Day <= Today => "sst.agenda_atividade_concluir",
            Canceled when row.Status == Planned => "sst.agenda_atividade_cancelar",
            Planned when row.Status != Planned && Administrator => "sst.agenda_atividade_reabrir",
            _ => throw new InvalidData("Confira a situação atual e a data da atividade. A reabertura exige um administrador.")
        };
        var reason = CompanyService.Text(input.Reason, "Motivo", 400, input.Status != Held);
        if (input.Status == Planned) await structure.ActiveEstablishmentAsync(row.EstablishmentId, ct);
        row.Status = input.Status!;
        row.ClosedAt = row.Status == Planned ? null : DateTimeOffset.UtcNow;
        row.ClosedBy = row.ClosedAt.HasValue ? Author() : "";
        row.CloseNote = row.ClosedAt.HasValue ? reason : "";
        row.Version++;
        await AuditAsync(id, action, reason, ct);
    }

    public async Task DismissAsync(SstObligationChange input, CancellationToken ct)
    {
        Require();
        if (input.Source is not (Manual or Action or Program or Training or Equipment) || input.Day.Year < 1000 || input.Id == Guid.Empty)
            throw new InvalidData("Confira a obrigação e sua data.");
        await LockAsync(ct);
        var item = (await GatherAsync(new(From: input.Day, To: input.Day), true, ct, input.Source, input.Id)).SingleOrDefault()
            ?? throw new MissingRecord();
        if (!MayManageObligation(item)) throw new AccessDenied();
        var row = await Local(db.SstObligationDismissals).SingleOrDefaultAsync(entry =>
            entry.Source == input.Source && entry.SourceId == input.Id && entry.DueOn == input.Day, ct);
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if ((row?.Active ?? false) == input.Ignore) return;
        var reason = CompanyService.Text(input.Reason, "Motivo", 400);
        if (row is null)
        {
            row = new() { CompanyId = Company, BranchId = Branch, Source = input.Source, SourceId = input.Id, DueOn = input.Day };
            db.SstObligationDismissals.Add(row);
        }
        else row.Version++;
        row.Active = input.Ignore;
        row.Reason = reason;
        row.Author = Author();
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await AuditAsync(input.Id, input.Ignore ? "sst.agenda_obrigacao_ignorar" : "sst.agenda_obrigacao_reativar", reason, ct);
    }

    private async Task<SstAgendaActivity> FindAsync(Guid id, CancellationToken ct) =>
        await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private string Author() => access.User.Name[..Math.Min(150, access.User.Name.Length)];
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
    private async Task AuditAsync(Guid id, string action, string? detail, CancellationToken ct)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }
}
