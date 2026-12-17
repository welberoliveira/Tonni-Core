using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityPmocConfiguration(bool Enabled, int Version);
public sealed record SecurityPmocEquipment(string? Environment, string? Identification, string? Equipment, int Capacity);
public sealed record SecurityPmocInput(int PlanVersion, int Version, string? Responsible, string? Registration, string? Art,
    IReadOnlyList<SecurityPmocEquipment?>? Equipment, string? Notes);
public sealed record SecurityPmocConfirmation(int PlanVersion, int Version, string? Fingerprint);
public sealed record SecurityPmocIssue(Guid Id, string Code, string Author, DateTimeOffset Issued);
public sealed record SecurityPmocView(Guid PlanId, string Plan, bool Active, bool Enabled, bool ScopeChanged, SecurityPmocInput? Draft,
    IReadOnlyList<SecurityPmocIssue> History, int Page, bool More);
public sealed record SecurityPmocPreview(SecurityPmocConfirmation Confirmation, IReadOnlyList<string> Lines);
public sealed record SecurityPmocFile(byte[] Content, string Name);

public sealed class SecurityPmoc(TonniDb db, Access access, AccessService audit, SecurityOperations security)
{
    public const string SettingsPath = "/configuracao/pmoc";
    public const string Title = "PMOC nos planos de manutenção";
    public const int MaxEquipment = 40;
    private const int PageSize = 20;
    private const string DocumentTitle = "Plano de Manutenção, Operação e Controle";
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<SecurityPmocDraft> Drafts => Local(db.SecurityPmocDrafts);
    private IQueryable<SecurityPmocEdition> Editions(Guid plan) => Local(db.SecurityPmocEditions).Where(row => row.PlanId == plan);
    private IQueryable<T> Local<T>(IQueryable<T> query) where T : class, IBranchRecord =>
        query.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public async Task<SecurityPmocConfiguration> SettingsAsync(CancellationToken ct)
    {
        RequireSettings();
        var company = await CompanyAsync(ct);
        return new(company.SecurityPmocEnabled, company.Version);
    }

    public async Task ConfigureAsync(SecurityPmocConfiguration input, CancellationToken ct)
    {
        RequireSettings();
        if (!await DbScope.LockCompanyAsync(db, Company, ct)) throw new MissingRecord();
        var company = await db.Companies.SingleAsync(row => row.Id == Company, ct);
        if (company.Version != input.Version) throw new ConcurrentEdit();
        if (company.SecurityPmocEnabled == input.Enabled) return;
        company.SecurityPmocEnabled = input.Enabled;
        company.Version++;
        await LogAsync(company.Id, input.Enabled ? "seguranca.pmoc_ativar" : "seguranca.pmoc_desativar", ct);
    }

    public async Task<bool> ShowInPlanAsync(Guid id, CancellationToken ct)
    {
        security.Require(admin: true);
        return (await CompanyAsync(ct)).SecurityPmocEnabled || await Drafts.AnyAsync(row => row.PlanId == id, ct);
    }

    public async Task<SecurityPmocView> ReadAsync(Guid id, int page, CancellationToken ct)
    {
        security.Require(admin: true);
        page = Math.Clamp(page, 1, 10000);
        var plan = await FindPlanAsync(id, ct);
        var draft = await Drafts.AsNoTracking().SingleOrDefaultAsync(row => row.PlanId == id, ct);
        var history = await Editions(id).AsNoTracking().OrderByDescending(row => row.Number)
            .Skip((page - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new { row.Id, row.Number, row.Author, row.Issued }).ToListAsync(ct);
        await LogAsync(id, "seguranca.pmoc_consultar", ct);
        return new(id, plan.Name, plan.Active, (await CompanyAsync(ct)).SecurityPmocEnabled, draft is not null && ScopeChanged(draft, plan),
            draft is null ? null : new(plan.Version, draft.Version, draft.Responsible, draft.Registration, draft.Art,
                JsonSerializer.Deserialize<SecurityPmocEquipment[]>(draft.EquipmentJson), draft.Notes),
            history.Take(PageSize).Select(row => new SecurityPmocIssue(row.Id, Code(row.Number), row.Author, row.Issued)).ToArray(),
            page, history.Count > PageSize);
    }

    public async Task SaveAsync(Guid id, SecurityPmocInput input, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var plan = await FindPlanAsync(id, ct);
        await RequireOpenAsync(plan, ct);
        var row = await Drafts.SingleOrDefaultAsync(item => item.PlanId == id, ct);
        if (plan.Version != input.PlanVersion || (row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        var equipment = NormalizeEquipment(input.Equipment);
        var responsible = CompanyService.Text(input.Responsible, "Responsável técnico", 150);
        var registration = CompanyService.Text(input.Registration, "Registro profissional", 80);
        var art = CompanyService.Text(input.Art, "ART", 80);
        var notes = CompanyService.Text(input.Notes, "Observações e rotinas complementares", 1600, false);
        if (row is null)
        {
            row = new() { CompanyId = Company, BranchId = Branch, PlanId = id };
            db.SecurityPmocDrafts.Add(row);
        }
        else row.Version++;
        row.SiteId = plan.SiteId;
        row.SystemId = plan.SystemId;
        row.Responsible = responsible;
        row.Registration = registration;
        row.Art = art;
        row.EquipmentJson = JsonSerializer.Serialize(equipment);
        row.Notes = notes;
        await LogAsync(id, input.Version == 0 ? "seguranca.pmoc_cadastrar" : "seguranca.pmoc_editar", ct);
    }

    public async Task<SecurityPmocPreview> PreviewAsync(Guid id, CancellationToken ct)
    {
        RequireReports();
        var plan = await FindPlanAsync(id, ct);
        await RequireOpenAsync(plan, ct);
        var preview = await PrepareAsync(plan, ct);
        await LogAsync(id, "seguranca.pmoc_previa", ct);
        return preview;
    }

    public async Task<SecurityPmocIssue> IssueAsync(Guid id, SecurityPmocConfirmation input, CancellationToken ct)
    {
        RequireReports();
        if (input.Fingerprint is not { Length: 64 } fingerprint || !fingerprint.All(char.IsAsciiHexDigitUpper) ||
            input.PlanVersion < 1 || input.Version < 1)
            throw new InvalidData("Confira a prévia antes de emitir o PMOC.");
        await LockAsync(ct);
        var plan = await FindPlanAsync(id, ct);
        var history = Editions(id);
        var prior = await history.AsNoTracking().Where(row => row.PlanVersion == input.PlanVersion &&
            row.DraftVersion == input.Version && row.Fingerprint == fingerprint)
            .Select(row => new { row.Id, row.Number, row.Author, row.Issued }).SingleOrDefaultAsync(ct);
        if (prior is not null) return new(prior.Id, Code(prior.Number), prior.Author, prior.Issued);
        await RequireOpenAsync(plan, ct);
        if (plan.Version != input.PlanVersion) throw new ConcurrentEdit("O plano mudou. Confira uma nova prévia.");
        var preview = await PrepareAsync(plan, ct);
        if (preview.Confirmation != input) throw new ConcurrentEdit("Os dados do PMOC mudaram. Confira uma nova prévia.");
        var lastNumber = await Local(db.SecurityPmocEditions).MaxAsync(row => (int?)row.Number, ct) ?? 0;
        if (lastNumber >= RecordCode.Capacity) throw new InvalidData("A sequência de emissões de PMOC da filial foi esgotada.");
        var number = lastNumber + 1;
        var code = Code(number);
        var issued = DateTimeOffset.UtcNow;
        var author = access.User.Name[..Math.Min(access.User.Name.Length, 150)];
        var edition = new SecurityPmocEdition
        {
            CompanyId = Company, BranchId = Branch, PlanId = id, Number = number, DraftVersion = input.Version,
            PlanVersion = input.PlanVersion, Fingerprint = fingerprint, AuthorId = access.User.Id, Author = author, Issued = issued,
            Content = PdfReport.Create($"{DocumentTitle} · {code}",
                [.. preview.Lines, "", $"Emissão: {SecurityScheduling.LocalDateTime(issued):dd/MM/yyyy HH:mm} · {author}"])
        };
        db.SecurityPmocEditions.Add(edition);
        await LogAsync(id, "seguranca.pmoc_emitir", ct, code);
        return new(edition.Id, code, author, issued);
    }

    public async Task<SecurityPmocFile> DownloadAsync(Guid id, Guid edition, CancellationToken ct)
    {
        RequireReports();
        var file = await Editions(id).AsNoTracking().Where(row => row.Id == edition)
            .Select(row => new { row.Number, row.Content }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var code = Code(file.Number);
        await LogAsync(id, "seguranca.pmoc_exportar", ct, code);
        return new(file.Content, $"PMOC-{code}.pdf");
    }

    public async Task<SecurityPmocInput> EditAsync(Guid id, CancellationToken ct)
    {
        var current = await ReadAsync(id, 1, ct);
        if (!current.Enabled || !current.Active) throw new InvalidData("Ative o PMOC e use um plano ativo para editar os dados.");
        if (current.Draft is { } draft) return draft;
        var plan = await FindPlanAsync(id, ct);
        return new(plan.Version, 0, null, null, null, [], null);
    }

    private async Task<SecurityPmocPreview> PrepareAsync(SecurityMaintenancePlan plan, CancellationToken ct)
    {
        var draft = await Drafts.AsNoTracking().SingleOrDefaultAsync(row => row.PlanId == plan.Id, ct)
            ?? throw new InvalidData("Cadastre os dados técnicos para conferir o PMOC.");
        if (ScopeChanged(draft, plan)) throw new InvalidData("A unidade ou o sistema do plano mudou. Confira os dados técnicos e salve antes de emitir.");
        var site = await (from unit in Local(db.SecuritySites).AsNoTracking()
                          join link in Local(db.ClientUnits).AsNoTracking() on unit.ClientUnitId equals link.Id
                          join client in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on link.ClientId equals client.Id
                          join system in Local(db.SecuritySystems).AsNoTracking() on unit.Id equals system.SiteId
                          join checklist in Local(db.SecurityChecklists).AsNoTracking() on plan.ChecklistId equals checklist.Id
                          where unit.Id == plan.SiteId && system.Id == plan.SystemId && link.Active && unit.Active && system.Active
                          select new { unit.Name, unit.Address, Client = client.Name, System = system.Name, Checklist = checklist.Name })
            .SingleOrDefaultAsync(ct) ?? throw new InvalidData("O cliente, a unidade e o sistema do plano devem estar ativos.");
        var equipment = JsonSerializer.Deserialize<SecurityPmocEquipment[]>(draft.EquipmentJson)!;
        List<string> lines =
        [
            $"{access.Unit.Company} · {access.Unit.Branch}",
            $"Cliente: {site.Client}",
            $"Unidade: {site.Name} · {site.Address}",
            $"Plano: {plan.Name} · Sistema: {site.System}",
            $"Checklist: {site.Checklist} · Periodicidade: {SecurityScheduling.Periodicity(plan.Months)}",
            $"Próxima visita: {plan.NextDate:dd/MM/yyyy} às {plan.StartTime:HH:mm} · {plan.Duration} min",
            "", $"Responsável técnico: {draft.Responsible}", $"Registro profissional: {draft.Registration}", $"ART: {draft.Art}", ""
        ];
        foreach (var environment in equipment.GroupBy(item => item.Environment, StringComparer.OrdinalIgnoreCase))
        {
            lines.Add($"Ambiente: {environment.Key}");
            foreach (var item in environment)
                lines.Add($"    {item.Identification} · {item.Equipment} · {item.Capacity.ToString("N0", Portuguese)} BTU/h");
            lines.Add("");
        }
        lines.Add($"Capacidade total: {equipment.Sum(item => (long)item.Capacity).ToString("N0", Portuguese)} BTU/h");
        if (draft.Notes.Length != 0) lines.Add($"Observações e rotinas complementares: {draft.Notes}");
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(lines)));
        return new(new(plan.Version, draft.Version, fingerprint), lines);
    }

    private static SecurityPmocEquipment[] NormalizeEquipment(IReadOnlyList<SecurityPmocEquipment?>? equipment)
    {
        if (equipment is null || equipment.Count is < 1 or > MaxEquipment)
            throw new InvalidData($"Informe de 1 a {MaxEquipment} equipamentos.");
        var normalized = new List<SecurityPmocEquipment>(equipment.Count);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in equipment)
        {
            if (item is null || item.Capacity is < 1 or > 10_000_000)
                throw new InvalidData("Informe uma capacidade positiva em BTU/h para cada equipamento.");
            var environment = CompanyService.Text(item.Environment, "Ambiente", 120);
            var identification = CompanyService.Text(item.Identification, "Identificação do equipamento", 80);
            var name = CompanyService.Text(item.Equipment, "Equipamento", 120);
            if (!keys.Add(identification)) throw new InvalidData("Use uma identificação diferente para cada equipamento do PMOC.");
            normalized.Add(new(environment, identification, name, item.Capacity));
        }
        return [.. normalized];
    }

    private void RequireReports()
    {
        security.Require(admin: true);
        access.Require(Permission.Reports);
    }

    private void RequireSettings()
    {
        security.Require(admin: true);
        if (!access.CanManageCompany) throw new AccessDenied();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockCompanyAsync(db, Company, ct) || !await DbScope.LockActiveBranchAsync(db, Company, Branch, ct))
            throw new MissingRecord();
    }

    private async Task<SecurityMaintenancePlan> FindPlanAsync(Guid id, CancellationToken ct) =>
        await Local(db.SecurityPlans).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task<Company> CompanyAsync(CancellationToken ct) =>
        await db.Companies.AsNoTracking().SingleOrDefaultAsync(row => row.Id == Company, ct) ?? throw new MissingRecord();

    private async Task RequireOpenAsync(SecurityMaintenancePlan plan, CancellationToken ct)
    {
        if (!(await CompanyAsync(ct)).SecurityPmocEnabled) throw new InvalidData("Ative o PMOC nas configurações da empresa.");
        if (!plan.Active) throw new InvalidData("Restaure o plano de manutenção para editar ou emitir o PMOC.");
    }

    private async Task LogAsync(Guid record, string action, CancellationToken ct, string? detail = null)
    {
        audit.Log(record, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }

    private static bool ScopeChanged(SecurityPmocDraft draft, SecurityMaintenancePlan plan) =>
        draft.SiteId != plan.SiteId || draft.SystemId != plan.SystemId;

    private static string Code(int number) => RecordCode.Format(number, "PM");
}
