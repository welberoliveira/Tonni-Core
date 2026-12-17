using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstCriticalActivityInput(Guid Operation, int Version, string? Title, string? Kind, string? Controls, string? Procedure)
{
    public SstCriticalActivityInput() : this(Guid.Empty, 0, null, null, null, null) { }
}
public sealed record SstPermitInput
{
    public Guid Operation { get; init; }
    public int Version { get; init; }
    public Guid? Activity { get; init; }
    public Guid? Establishment { get; init; }
    public Guid? Responsible { get; init; }
    public Guid? Reviewer { get; init; }
    public Guid? Risk { get; init; }
    public string? Location { get; init; }
    public string? Team { get; init; }
    public string? Controls { get; init; }
    public string? Analysis { get; init; }
    public DateTime? Starts { get; init; }
    public DateTime? Expires { get; init; }
    public DateTime? ShiftEnds { get; init; }
}
public sealed record SstPermitAction(Guid Operation, int Version, bool Confirmed, string? Note, DateTime? Expires = null)
{
    public SstPermitAction() : this(Guid.Empty, 0, false, null) { }
}
public sealed record SstPermitFilter(string? Search = null, Guid? Site = null, string? Status = null, string? View = null);
public sealed record SstPermitRow
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public string Activity { get; init; } = "";
    public string Site { get; init; } = "";
    public string Location { get; init; } = "";
    public string Responsible { get; init; } = "";
    public DateTimeOffset Expires { get; init; }
    public string Status { get; init; } = "";
}
public sealed record SstPermitEvent(Guid Id, string Action, string Author, string Note, int Version, DateTimeOffset At, bool HasDocument);
public sealed record SstPermitDetail(SstWorkPermit Permit, SstPermitInput Form, SstPermitEvent[] Events, string Site, string Status);
public sealed record SstPermitStaff(Guid Id, string Name, bool Administrator);
public sealed record SstPermitOptions(SstChoice[] Sites, SstCriticalActivity[] Activities, SstPermitStaff[] Staff, SstChoice[] Risks);
public sealed record SstPermitCount(string Status, int Total);

public sealed partial class SstWorkPermits(TonniDb db, Access access, AccessService audit, SstStructure structure, TimeProvider clock)
{
    public const string Path = "/permissao-trabalho";
    public const string CatalogPath = "/atividades-criticas";
    public const string Title = "Permissões e atividades críticas";
    public const string Draft = "Rascunho";
    public const string Pending = "Aguardando revisão";
    public const string Returned = "Devolvida para ajuste";
    public const string Approved = "Autorizada";
    public const string Scheduled = "Programada";
    public const string Expired = "Vencida";
    public const string Closed = "Encerrada";
    public const string Canceled = "Cancelada";
    public const string Archived = "Arquivada";
    public const string Submit = "enviar";
    public const string Approve = "autorizar";
    public const string Return = "devolver";
    public const string Renew = "revalidar";
    public const string Close = "encerrar";
    public const string Cancel = "cancelar";
    public const string Archive = "arquivar";
    public const string Restore = "restaurar";
    private const int PageSize = 25;
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Pending, Returned, Scheduled, Approved, Expired, Closed, Canceled];
    public static IReadOnlyList<string> ActivityKinds { get; } = ["Trabalho em altura", "Manutenção", "Intervenção em área operacional", "Outra atividade crítica"];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public Guid UserId => access.User.Id;
    public bool Administrator => access.Unit.Administrator;
    public bool MayExport => access.Unit.Can(Permission.Reports);
    public DateTimeOffset Now => clock.GetUtcNow();
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstCriticalActivity> Activities => Local(db.SstCriticalActivities);
    private IQueryable<SstWorkPermit> Permits => Local(db.SstWorkPermits)
        .Where(row => Administrator || row.OwnerId == UserId || row.ResponsibleId == UserId || row.ReviewerId == UserId);
    private IQueryable<SstWorkPermitEvent> Events(Guid id) => Local(db.SstWorkPermitEvents).Where(row => row.PermitId == id);
    public void Require() => structure.Require();
    public static string Code(SstWorkPermit row) => RecordCode.Format(row.Number, "PT");
    public static string ActivityCode(SstCriticalActivity row) => RecordCode.Format(row.Number, "AT");
    public static DateTime LocalTime(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, SaoPaulo).DateTime;
    public static string DisplayTime(DateTimeOffset instant) => LocalTime(instant).ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR"));
    public bool MayEdit(SstWorkPermit row) => row.Active && row.Status is Draft or Returned && (Administrator || row.OwnerId == UserId || row.ResponsibleId == UserId);
    public bool IsReviewer(SstWorkPermit row) => Administrator && row.ReviewerId == UserId;
    public bool MayClose(SstWorkPermit row) => row.Active && row.Status == Approved && row.Starts <= Now && (Administrator || row.ResponsibleId == UserId);
    public bool MayCancel(SstWorkPermit row) => row.Active && row.Status is not (Closed or Canceled)
        && (Administrator || row.OwnerId == UserId && row.Status is Draft or Returned);

    public async Task<(SstCriticalActivity[] Rows, bool HasNext)> ActivityListAsync(string? search, string? kind, bool archived, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var number = RecordCode.Parse(term, "AT");
        if (!string.IsNullOrWhiteSpace(kind) && !ActivityKinds.Contains(kind)) throw new InvalidData("Escolha um tipo de atividade válido.");
        var rows = await Activities.AsNoTracking()
            .Where(row => row.Active != archived && (string.IsNullOrEmpty(kind) || row.Kind == kind)
                && (term == "" || (number.HasValue ? row.Number == number.Value : row.Title.Contains(term))))
            .OrderBy(row => row.Title).ThenBy(row => row.Number).Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.pt_catalogo_consultar", ct);
        return (rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<SstCriticalActivity> ActivityAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindActivityAsync(id, ct);
        await AuditAsync(id, "sst.pt_atividade_consultar", ct);
        return row;
    }

    public async Task<Guid> SaveActivityAsync(Guid? id, SstCriticalActivityInput input, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        RequireOperation(input.Operation);
        await LockAsync(ct);
        var row = id is Guid key ? await FindActivityAsync(key, ct) : new SstCriticalActivity { CompanyId = Company, BranchId = Branch, OperationId = input.Operation };
        if (id is null && await Activities.Where(item => item.OperationId == input.Operation).Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct) is Guid repeated)
            return repeated;
        if (id.HasValue)
        {
            VerifyVersion(row.Version, input.Version);
            if (!row.Active) throw new InvalidData("Restaure a atividade antes de editar.");
        }
        var title = CompanyService.Text(input.Title, "Título", 150);
        if (input.Kind is not string kind || !ActivityKinds.Contains(kind)) throw new InvalidData("Escolha um tipo de atividade válido.");
        var controls = CompanyService.Text(input.Controls, "Controles recomendados", 2000);
        var procedure = CompanyService.Text(input.Procedure, "Procedimento de referência", 180, false);
        if (await Activities.AnyAsync(item => item.Id != row.Id && item.Kind == kind && item.Title == title, ct))
            throw new InvalidData("Já existe uma atividade desse tipo com o mesmo título na filial.");
        row.Title = title;
        row.Kind = kind;
        row.Controls = controls;
        row.Procedure = procedure;
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = Next(await Activities.MaxAsync(item => (ushort?)item.Number, ct));
            db.SstCriticalActivities.Add(row);
        }
        await AuditAsync(row.Id, id.HasValue ? "sst.pt_atividade_editar" : "sst.pt_atividade_criar", ct);
        return row.Id;
    }

    public async Task SetActivityAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var row = await FindActivityAsync(id, ct);
        VerifyVersion(row.Version, version);
        var now = Now;
        if (!active && await Local(db.SstWorkPermits).AnyAsync(item => item.ActivityId == id && item.Active
            && (item.Status == Pending || item.Status == Approved && item.Expires > now), ct))
            throw new InvalidData("Conclua as revisões e permissões em vigor antes de arquivar a atividade.");
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await AuditAsync(id, "sst.pt_atividade_situacao", ct, active ? "Restaurada" : "Arquivada");
    }

    public async Task<SstPermitOptions> OptionsAsync(Guid? existingActivity, Guid? existingRisk, CancellationToken ct)
    {
        Require();
        var sites = await SiteChoicesAsync(ct);
        var activities = await Activities.AsNoTracking().Where(row => row.Active || row.Id == existingActivity).OrderBy(row => row.Title).ToArrayAsync(ct);
        var risks = await (from risk in Local(db.SstRisks).AsNoTracking()
                           join site in Sites() on risk.EstablishmentId equals site.Id
                           where site.Active && (risk.Active || risk.Id == existingRisk)
                           orderby site.Name, risk.Hazard
                           select new { risk.Id, risk.Number, risk.Hazard, risk.EstablishmentId, site.Name }).ToArrayAsync(ct);
        return new(sites, activities, await StaffAsync(ct),
            risks.Select(row => new SstChoice(row.Id, $"{RecordCode.Format(row.Number, "RI")} · {row.Hazard} · {row.Name}", row.EstablishmentId)).ToArray());
    }

    public async Task<SstChoice[]> SiteChoicesAsync(CancellationToken ct, bool includeArchived = false)
    {
        Require();
        return await Sites().Where(row => includeArchived || row.Active).OrderBy(row => row.Employer).ThenBy(row => row.Name)
            .Select(row => new SstChoice(row.Id, row.Employer + " · " + row.Name, null)).ToArrayAsync(ct);
    }

    public async Task<(SstPermitRow[] Rows, bool HasNext, SstPermitCount[] Totals)> ListAsync(SstPermitFilter filter, int page, CancellationToken ct)
    {
        Require();
        var query = Filtered(filter).Where(row => string.IsNullOrEmpty(filter.Status) || row.Status == filter.Status);
        var groups = await query.GroupBy(row => row.Status).Select(group => new { Status = group.Key, Total = group.Count() }).ToArrayAsync(ct);
        var rows = await query.OrderByDescending(row => row.Expires).ThenByDescending(row => row.Number)
            .Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.pt_listar", ct);
        return (rows.Take(PageSize).ToArray(), rows.Length > PageSize, groups.Select(row => new SstPermitCount(row.Status, row.Total)).ToArray());
    }

    public async Task<SstPermitDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, ct);
        var site = await FindSiteAsync(row.EstablishmentId, false, ct);
        var timeline = await Events(id).AsNoTracking().OrderByDescending(item => item.Version)
            .Select(item => new SstPermitEvent(item.Id, item.Action, item.Actor, item.Note, item.Version, item.At, item.Document != null)).ToArrayAsync(ct);
        await AuditAsync(id, "sst.pt_consultar", ct);
        var form = new SstPermitInput
        {
            Version = row.Version, Activity = row.ActivityId, Establishment = row.EstablishmentId, Responsible = row.ResponsibleId,
            Reviewer = row.ReviewerId, Location = row.Location, Team = row.Team, Controls = row.Controls, Analysis = row.Analysis,
            Risk = row.RiskId, Starts = LocalTime(row.Starts), Expires = LocalTime(row.Expires), ShiftEnds = LocalTime(row.ShiftEnds)
        };
        return new(row, form, timeline, site.Employer + " · " + site.Name, DisplayStatus(row));
    }

    public async Task<Guid> SaveAsync(Guid? id, SstPermitInput input, CancellationToken ct)
    {
        Require();
        RequireOperation(input.Operation);
        await LockAsync(ct);
        if (id is null && await Permits.Where(row => row.OwnerId == UserId && row.OperationId == input.Operation)
                .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid repeated) return repeated;
        var row = id is Guid key ? await FindAsync(key, ct) : new SstWorkPermit { CompanyId = Company, BranchId = Branch, OwnerId = UserId,
            OperationId = input.Operation, Status = Draft };
        if (id.HasValue && await DuplicateAsync(row.Id, input.Operation, "Dados atualizados", ct)) return row.Id;
        if (id.HasValue)
        {
            if (!MayEdit(row)) throw new AccessDenied();
            VerifyVersion(row.Version, input.Version);
        }
        var activity = await Activities.AsNoTracking().SingleOrDefaultAsync(item => item.Id == input.Activity && item.Active, ct)
            ?? throw new InvalidData("Escolha uma atividade crítica ativa desta filial.");
        var site = await FindSiteAsync(input.Establishment, true, ct);
        var staff = await StaffAsync(ct);
        var responsible = staff.FirstOrDefault(item => item.Id == input.Responsible && (Administrator || item.Id == UserId))
            ?? throw new InvalidData("Escolha um responsável com permissão operacional na filial.");
        var reviewer = staff.FirstOrDefault(item => item.Id == input.Reviewer && item.Administrator)
            ?? throw new InvalidData("Escolha um responsável pela autorização com permissão administrativa na filial.");
        var risk = await FindRiskAsync(input.Risk, site.Id, ct);
        var location = CompanyService.Text(input.Location, "Local", 180);
        var team = CompanyService.Text(input.Team, "Equipe envolvida", 1000);
        var controls = CompanyService.Text(input.Controls, "Controles de segurança", 2000);
        var analysis = CompanyService.Text(input.Analysis, "Referência da análise de risco", 180);
        var starts = ToUtc(input.Starts, "início da atividade");
        var expires = ToUtc(input.Expires, "fim da validade");
        var shiftEnds = ToUtc(input.ShiftEnds, "fim do turno");
        if (starts >= expires || expires > shiftEnds) throw new InvalidData("A validade deve terminar depois do início da atividade e até o fim do turno.");
        row.ActivityId = activity.Id;
        row.Activity = activity.Title;
        row.ActivityKind = activity.Kind;
        row.ReferenceProcedure = activity.Procedure;
        row.EstablishmentId = site.Id;
        row.RiskId = risk?.Id;
        row.GroupId = risk?.GroupId;
        row.RiskVersion = risk?.Version;
        row.Risk = risk?.Hazard ?? "";
        row.ResponsibleId = responsible.Id;
        row.Responsible = responsible.Name;
        row.ReviewerId = reviewer.Id;
        row.Reviewer = reviewer.Name;
        row.Location = location;
        row.Team = team;
        row.Controls = controls;
        row.Analysis = analysis;
        row.Starts = starts;
        row.Expires = expires;
        row.ShiftEnds = shiftEnds;
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = Next(await Local(db.SstWorkPermits).MaxAsync(item => (ushort?)item.Number, ct));
            db.SstWorkPermits.Add(row);
        }
        RecordEvent(row, input.Operation, id.HasValue ? "Dados atualizados" : "Rascunho criado");
        await AuditAsync(row.Id, id.HasValue ? "sst.pt_editar" : "sst.pt_criar", ct);
        return row.Id;
    }

    private async Task<SstPermitStaff[]> StaffAsync(CancellationToken ct)
    {
        var rows = await (from member in Local(db.Memberships).AsNoTracking()
                          join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                          where member.Active && account.Active
                          orderby account.Name, account.Id
                          select new { account.Id, account.Name, member.Role, member.Permissions }).ToArrayAsync(ct);
        return rows.Where(row => row.Permissions.Contains(Permission.Operations))
            .Select(row => new SstPermitStaff(row.Id, row.Name, row.Role == Roles.Administrator)).ToArray();
    }

    private sealed record PermitSite
    {
        public Guid Id { get; init; }
        public string Employer { get; init; } = "";
        public string Name { get; init; } = "";
        public bool Active { get; init; }
    }
    private IQueryable<PermitSite> Sites() =>
        from site in Local(db.SstEstablishments).AsNoTracking()
        join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
        join employer in db.Clients.AsNoTracking().Where(item => item.CompanyId == Company) on unit.ClientId equals employer.Id
        select new PermitSite { Id = site.Id, Employer = employer.Name, Name = site.Name, Active = site.Active && unit.Active };
    private async Task<PermitSite> FindSiteAsync(Guid? id, bool active, CancellationToken ct) =>
        await Sites().SingleOrDefaultAsync(row => row.Id == id && (!active || row.Active), ct)
        ?? throw new InvalidData("Escolha um estabelecimento ativo desta filial.");
    private async Task<SstCriticalActivity> FindActivityAsync(Guid id, CancellationToken ct) =>
        await Activities.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<SstWorkPermit> FindAsync(Guid id, CancellationToken ct) =>
        await Permits.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<SstRisk?> FindRiskAsync(Guid? id, Guid site, CancellationToken ct) =>
        id is null ? null : await Local(db.SstRisks).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.EstablishmentId == site && row.Active, ct)
            ?? throw new InvalidData("Selecione um risco ativo do estabelecimento informado.");

    private IQueryable<SstPermitRow> Filtered(SstPermitFilter filter)
    {
        if (!string.IsNullOrEmpty(filter.Status) && !Statuses.Contains(filter.Status) && filter.Status != Archived)
            throw new InvalidData("Escolha uma situação válida.");
        var search = CompanyService.Text(filter.Search, "Busca", 150, false);
        var number = RecordCode.Parse(search, "PT");
        var now = Now;
        var history = filter.View == "historico" || filter.Status == Archived;
        return from row in Permits.AsNoTracking()
               join site in Sites() on row.EstablishmentId equals site.Id
               where (!filter.Site.HasValue || row.EstablishmentId == filter.Site) && (history
                       ? !row.Active || row.Status == Closed || row.Status == Canceled || row.Status == Approved && row.Expires <= now
                       : row.Active)
                   && (search == "" || (number.HasValue ? row.Number == number.Value
                       : row.Activity.Contains(search) || row.Location.Contains(search) || row.Responsible.Contains(search) || site.Name.Contains(search)))
               select new SstPermitRow { Id = row.Id, Number = row.Number, Activity = row.Activity, Site = site.Name, Location = row.Location,
                   Responsible = row.Responsible, Expires = row.Expires,
                   Status = !row.Active ? Archived : row.Status != Approved ? row.Status : row.Expires <= now ? Expired : row.Starts > now ? Scheduled : Approved };
    }

    private string DisplayStatus(SstWorkPermit row)
    {
        if (!row.Active) return Archived;
        if (row.Status != Approved) return row.Status;
        var now = Now;
        return row.Expires <= now ? Expired : row.Starts > now ? Scheduled : Approved;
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
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    private static ushort Next(ushort? number) => number == ushort.MaxValue
        ? throw new InvalidData("A numeração da filial atingiu o limite.") : (ushort)((number ?? 0) + 1);
    private static void RequireOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique a operação e tente novamente.");
    }
    private static void VerifyVersion(int current, int supplied)
    {
        if (current != supplied) throw new ConcurrentEdit();
    }
    private static DateTimeOffset ToUtc(DateTime? value, string name)
    {
        if (value is not DateTime local || local.Kind != DateTimeKind.Unspecified || local.Year is < 2000 or > 9998
            || SaoPaulo.IsInvalidTime(local) || SaoPaulo.IsAmbiguousTime(local))
            throw new InvalidData($"Informe uma data e hora de Brasília válidas para {name}.");
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, SaoPaulo));
    }
}
