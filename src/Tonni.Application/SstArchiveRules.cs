using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstArchiveRuleInput(Guid? Employer = null, string? Name = null, string? Category = null, string? Scope = null,
    bool AttachmentRequired = true, int? AttachmentDays = null, bool ValidityRequired = false, int? ValidityDays = null,
    int? ReminderDays = null, bool ApprovalRequired = false, DateOnly? RecurrenceStart = null, int? RecurrenceMonths = null, int Version = 0,
    Guid[]? Recipients = null);
public sealed record SstArchiveRuleView(SstArchiveRule Record, string Employer, Guid[]? Recipients = null)
{
    public string Code => RecordCode.Format(Record.SequenceNumber, "RD");
    public SstArchiveRuleInput Input => new(Record.EmployerId, Record.Name, Record.Category, Record.Scope, Record.AttachmentRequired,
        Record.AttachmentDays, Record.ValidityRequired, Record.ValidityDays, Record.ReminderDays, Record.ApprovalRequired,
        Record.RecurrenceStart, Record.RecurrenceMonths, Record.Version, Recipients);
}
public sealed record SstArchiveRulePage(IReadOnlyList<SstArchiveRuleView> Rows, bool HasNext);
public sealed record SstArchiveReview(int Version, bool? Approved, string? Reason);
public sealed record SstArchiveRevisionRule(string Name, int Version, bool AttachmentRequired, DateOnly? AttachBy, DateOnly? RenewOn,
    DateOnly? WarnOn, bool ApprovalRequired, bool? Approved, string? Reviewer, string? Reason, DateTimeOffset? Decided)
{
    public static SstArchiveRevisionRule From(SstArchiveAppliedRule row) => new(row.RuleName, row.RuleVersion, row.AttachmentRequired,
        row.AttachBy, row.RenewOn, row.WarnOn, row.ApprovalRequired, row.Approved, row.Reviewer, row.Reason, row.Decided);
}

public sealed partial class SstArchive
{
    public const string ThirdPartyScope = "Terceiro";
    public const string PendingReview = "Em aprovação";
    public const string Returned = "Devolvido";
    public const string MissingAttachment = "Anexo pendente";
    public const string LateAttachment = "Anexo em atraso";
    public static IReadOnlyList<string> RuleScopes => Scopes;
    public bool CanManageRules => CanUse(access.Unit) && access.Unit.Administrator;
    public IReadOnlyList<string> RuleCategories => Categories.Where(category => category != HistoricalPpe).ToArray();

    private IQueryable<SstArchiveRule> LocalRules => Local(db.SstArchiveRules);
    private IQueryable<SstArchiveAppliedRule> AppliedRules => Local(db.SstArchiveAppliedRules);
    private IQueryable<SstArchiveRule> ManageableRules => LocalRules.Where(row => (Clinical || row.Category != Health)
        && (Finance || row.Category != Financial));
    private void RequireRules()
    {
        Require();
        access.RequireAdmin();
    }

    public async Task<SstArchiveRulePage> RulesAsync(string? search, Guid? employer, string? scope, bool archived, int page, CancellationToken ct)
    {
        RequireRules();
        if (!string.IsNullOrEmpty(scope) && !RuleScopes.Contains(scope)) throw new InvalidData("Selecione um vínculo válido.");
        var term = CompanyService.Text(search, "Busca", 150, false);
        var number = RecordCode.Parse(term, "RD");
        var rows = from rule in ManageableRules.AsNoTracking()
                   join unit in Local(db.ClientUnits).AsNoTracking() on rule.EmployerId equals unit.Id
                   join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                   where rule.Active != archived && (employer == null || rule.EmployerId == employer)
                       && (string.IsNullOrEmpty(scope) || rule.Scope == scope)
                       && (term == "" || (number.HasValue ? rule.SequenceNumber == number
                           : rule.Name.Contains(term) || client.Name.Contains(term) || rule.Category.Contains(term)))
                   orderby rule.SequenceNumber descending
                   select new SstArchiveRuleView(rule, client.Name, null);
        var found = await rows.Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.arquivo_regras_listar", ct);
        return new(found.Take(PageSize).ToArray(), found.Length > PageSize);
    }

    public async Task<SstArchiveRuleView> RuleAsync(Guid id, CancellationToken ct)
    {
        RequireRules();
        var view = await (from rule in ManageableRules.AsNoTracking()
                          join unit in Local(db.ClientUnits).AsNoTracking() on rule.EmployerId equals unit.Id
                          join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                          where rule.Id == id
                          select new SstArchiveRuleView(rule, client.Name, null)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var recipients = await RuleRecipients.AsNoTracking().Where(row => row.RuleId == id).Select(row => row.AccountId).ToArrayAsync(ct);
        await AuditAsync(id, "sst.arquivo_regra_consultar", ct);
        return view with { Recipients = recipients };
    }

    public async Task<Guid> SaveRuleAsync(Guid? id, SstArchiveRuleInput input, CancellationToken ct)
    {
        RequireRules();
        if (input.Category is not { } category || !RuleCategories.Contains(category) || input.Scope is not { } scope || !RuleScopes.Contains(scope))
            throw new InvalidData("Selecione uma categoria e um vínculo disponíveis.");
        if (input.AttachmentDays is < 1 or > 3650 || input.ValidityDays is < 1 or > 3650 || input.ReminderDays is < 0 or > 3650
            || input.RecurrenceMonths is < 1 or > 120 || !input.AttachmentRequired && input.AttachmentDays.HasValue
            || input.RecurrenceStart.HasValue != input.RecurrenceMonths.HasValue)
            throw new InvalidData("Confira os prazos, a obrigatoriedade do anexo e o início e intervalo da recorrência.");
        ValidateDates(input.RecurrenceStart, null);
        var name = CompanyService.Text(input.Name, "Nome da regra", 150);
        await LockAsync(ct);
        var rule = id is Guid existing
            ? await ManageableRules.SingleOrDefaultAsync(row => row.Id == existing, ct) ?? throw new MissingRecord()
            : new SstArchiveRule { CompanyId = Company, BranchId = Branch };
        if (id.HasValue && rule.Version != input.Version) throw new ConcurrentEdit();
        if (id.HasValue && !rule.Active) throw new InvalidData("Restaure a regra antes de editá-la.");
        if (input.Employer is not Guid employer || !await DbScope.ActiveClientAsync(db, Company, Branch, employer, ct))
            throw new InvalidData("Selecione um empregador ativo da filial.");
        if (id.HasValue && (rule.EmployerId != employer || rule.Category != category || rule.Scope != scope))
            throw new InvalidData("Use Copiar regra para configurar outro empregador, categoria ou vínculo.");
        if (!id.HasValue && await LocalRules.AnyAsync(row => row.EmployerId == employer && row.Category == category && row.Scope == scope, ct))
            throw new InvalidData("Já existe uma regra para esse empregador, categoria e vínculo. Consulte também as regras arquivadas.");
        if (input.Recipients is not null) await UpdateRuleRecipientsAsync(rule.Id, input.Recipients, ct);
        rule.EmployerId = employer;
        rule.Category = category;
        rule.Scope = scope;
        rule.Name = name;
        rule.AttachmentRequired = input.AttachmentRequired;
        rule.AttachmentDays = input.AttachmentDays;
        rule.ValidityRequired = input.ValidityRequired;
        rule.ValidityDays = input.ValidityDays;
        rule.ReminderDays = input.ReminderDays;
        rule.ApprovalRequired = input.ApprovalRequired;
        rule.RecurrenceStart = input.RecurrenceStart;
        rule.RecurrenceMonths = input.RecurrenceMonths;
        if (id.HasValue) rule.Version++;
        else db.SstArchiveRules.Add(rule);
        await AuditAsync(rule.Id, id.HasValue ? "sst.arquivo_regra_editar" : "sst.arquivo_regra_criar", ct);
        return rule.Id;
    }

    public async Task SetRuleActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        RequireRules();
        await LockAsync(ct);
        var row = await ManageableRules.SingleOrDefaultAsync(rule => rule.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active && !await DbScope.ActiveClientAsync(db, Company, Branch, row.EmployerId, ct))
            throw new InvalidData("Restaure o empregador antes de restaurar a regra.");
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.arquivo_regra_restaurar" : "sst.arquivo_regra_arquivar", ct);
    }

    private async Task<(SstArchiveInput Input, SstArchiveAppliedRule? Applied)> ApplyRuleAsync(SstArchiveInput input, SstArchiveDocument record,
        SstArchiveRevision? previous, bool hasNewFile, bool ownFlow, CancellationToken ct)
    {
        var hasFile = hasNewFile || !string.IsNullOrEmpty(previous?.ObjectKey);
        SstArchiveRule? rule = null;
        if (ownFlow)
        {
            var scope = record.ThirdPartyId != null ? ThirdPartyScope : record.CipaCycleId != null ? CipaScope
                : record.WorkerId != null ? WorkerScope : record.EstablishmentId != null ? SiteScope : EmployerScope;
            var outsourcedWorker = record.WorkerId is Guid worker && await Local(db.SstWorkers).AnyAsync(row =>
                row.Id == worker && row.Employment == SstStructure.ThirdPartyEmployment, ct);
            rule = await LocalRules.AsNoTracking().Where(row => row.Active && row.EmployerId == record.ClientUnitId && row.Category == input.Category
                && (row.Scope == scope || outsourcedWorker && row.Scope == ThirdPartyScope))
                .OrderByDescending(row => row.Scope == ThirdPartyScope).FirstOrDefaultAsync(ct);
        }
        if (rule is null)
        {
            if (!hasFile) throw new InvalidData("Selecione o arquivo do documento.");
            return (input, null);
        }
        if (rule.AttachmentRequired && !hasFile && !rule.AttachmentDays.HasValue)
            throw new InvalidData("Anexe o arquivo exigido pela regra do documento.");

        if (rule.ValidityDays is int days)
        {
            if (input.StartsOn is not DateOnly start) throw new InvalidData("Informe o início da vigência para calcular o vencimento.");
            var end = AddDays(start, days);
            if (input.EndsOn > end) throw new InvalidData("O fim da vigência ultrapassa o prazo da regra.");
            input = input with { EndsOn = input.EndsOn ?? end };
        }
        if (rule.ValidityRequired && (input.StartsOn is null || input.EndsOn is null))
            throw new InvalidData("Informe o início e o fim da vigência exigida pela regra.");
        ValidateDates(input.StartsOn, input.EndsOn);

        var today = SstTrainings.Today;
        DateOnly? attachBy = null;
        if (!hasFile && rule.AttachmentDays is int grace)
        {
            var oldDeadline = previous is null ? null : await AppliedRules.Where(row => row.RevisionId == previous.Id)
                .Select(row => row.AttachBy).SingleOrDefaultAsync(ct);
            var deadline = AddDays(today, grace);
            attachBy = oldDeadline < deadline ? oldDeadline : deadline;
        }
        var renewOn = rule.RecurrenceStart is DateOnly first && rule.RecurrenceMonths is int frequency
            ? NextRecurrence(first, frequency, input.StartsOn ?? today) : (DateOnly?)null;
        var due = SstArchiveMailDelivery.EffectiveDue(input.EndsOn, renewOn);
        var warnOn = due is DateOnly dueOn && rule.ReminderDays is int reminder
            ? DateOnly.FromDayNumber(Math.Max(new DateOnly(1000, 1, 1).DayNumber, dueOn.DayNumber - reminder)) : (DateOnly?)null;
        return (input, new SstArchiveAppliedRule
        {
            CompanyId = Company, BranchId = Branch, RuleId = rule.Id, RuleVersion = rule.Version, RuleName = rule.Name,
            AttachmentRequired = rule.AttachmentRequired, AttachBy = attachBy, RenewOn = renewOn, WarnOn = warnOn, ApprovalRequired = rule.ApprovalRequired
        });
    }

    private static DateOnly AddDays(DateOnly day, int days) => day.DayNumber <= DateOnly.MaxValue.DayNumber - days
        ? day.AddDays(days) : throw new InvalidData("O prazo ultrapassa o limite de datas. Confira a data de início.");

    private static DateOnly NextRecurrence(DateOnly first, int frequency, DateOnly after)
    {
        if (first > after) return first;
        var elapsed = (after.Year - first.Year) * 12 + after.Month - first.Month;
        var offset = elapsed / frequency * frequency;
        if (first.AddMonths(offset) <= after) offset += frequency;
        if (offset > (9999 - first.Year) * 12 + 12 - first.Month)
            throw new InvalidData("A próxima recorrência ultrapassa o limite de datas.");
        return first.AddMonths(offset);
    }

    public async Task ReviewRevisionAsync(Guid id, SstArchiveReview input, CancellationToken ct)
    {
        RequireRules();
        if (input.Approved is not bool approved) throw new InvalidData("Selecione a decisão sobre a revisão.");
        await LockAsync(ct);
        var document = await FindAsync(id, ct);
        if (document.Version != input.Version) throw new ConcurrentEdit();
        if (!document.Active) throw new InvalidData("Restaure o documento antes da decisão.");
        var revision = await Revisions.AsNoTracking().SingleAsync(row => row.DocumentId == id && row.Number == document.CurrentRevision, ct);
        if (revision.ActorId == Actor) throw new AccessDenied();
        var rule = await AppliedRules.SingleOrDefaultAsync(row => row.RevisionId == revision.Id, ct);
        if (rule is not { ApprovalRequired: true, Approved: null }) throw new InvalidData("A revisão atual não está aguardando aprovação.");
        if (approved && rule.AttachmentRequired && revision.ObjectKey.Length == 0)
            throw new InvalidData("Anexe o arquivo exigido antes de aprovar.");
        var reason = CompanyService.Text(input.Reason, "Motivo", 500, !approved);
        rule.Approved = approved;
        rule.ReviewerId = Actor;
        rule.Reviewer = access.User.Name[..Math.Min(150, access.User.Name.Length)];
        rule.Reason = reason;
        rule.Decided = DateTimeOffset.UtcNow;
        document.Version++;
        await AuditAsync(id, approved ? "sst.arquivo_aprovar" : "sst.arquivo_devolver", ct);
    }

    internal async Task<IReadOnlyList<AccountNotice>> DocumentNoticesAsync(DateTimeOffset recent, CancellationToken ct)
    {
        Require();
        var today = SstTrainings.Today;
        var first = DateOnly.FromDateTime(recent.UtcDateTime.AddHours(-3));
        var rows = await (from document in Visible.AsNoTracking()
                          join revision in Revisions.AsNoTracking() on new { DocumentId = document.Id, Number = document.CurrentRevision }
                              equals new { revision.DocumentId, revision.Number }
                          join rule in AppliedRules.AsNoTracking() on revision.Id equals rule.RevisionId
                          where document.Active && rule.Approved != false &&
                              (rule.WarnOn >= first && rule.WarnOn <= today ||
                               revision.ObjectKey == "" && rule.AttachBy >= first && rule.AttachBy <= today ||
                               rule.ApprovalRequired && rule.Approved == null && access.Unit.Administrator
                                   && revision.ActorId != Actor && (!rule.AttachmentRequired || revision.ObjectKey != "") && revision.Created >= recent)
                          orderby revision.Created descending, revision.Id
                          select new { document.Id, revision.Title, Revision = revision.Id, revision.Created, revision.ActorId, revision.ObjectKey,
                              rule.AttachBy, rule.WarnOn, rule.AttachmentRequired, rule.ApprovalRequired, rule.Approved }).Take(150).ToArrayAsync(ct);
        var branchName = access.Unit.Branch;
        var notices = new List<AccountNotice>();
        foreach (var row in rows)
        {
            var path = $"/arquivo-digital/{row.Id:D}";
            if (row.WarnOn is DateOnly warn && warn >= first && warn <= today)
                notices.Add(new("arquivo-vigencia", row.Revision, "Prazo de vigência ou renovação · " + row.Title, branchName, NoticeDay(warn), path));
            if (row.ObjectKey.Length == 0 && row.AttachBy is DateOnly attach && attach >= first && attach <= today)
                notices.Add(new("arquivo-anexo", row.Revision, "Prazo para anexar documento · " + row.Title, branchName, NoticeDay(attach), path));
            if (row.ApprovalRequired && row.Approved == null && access.Unit.Administrator && row.ActorId != Actor
                && (!row.AttachmentRequired || row.ObjectKey.Length > 0) && row.Created >= recent)
                notices.Add(new("arquivo-revisar", row.Revision, "Documento aguardando aprovação · " + row.Title, branchName, row.Created, path));
        }
        return notices;
    }

    private static DateTimeOffset NoticeDay(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
}
