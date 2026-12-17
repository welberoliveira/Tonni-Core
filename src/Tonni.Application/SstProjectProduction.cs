using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstProjectProductionInput(Guid Operation, int Version, DateOnly Period);
public sealed record SstProjectProductionConfirmation(SstProjectProductionInput Production, string? Fingerprint);
public sealed record SstProjectBillingInput(Guid Operation, DateOnly Due, decimal ExpectedAmount);
public sealed record SstProjectMonthReference(Guid Project, string Code, DateOnly Period);
public sealed record SstProductionSnapshot(DateOnly From, DateOnly To, string Contract, string Employer, string Site,
    int Exams, int Trainings, int Inspections, int Reports);
public sealed record SstProductionPreview(SstProductionSnapshot Snapshot, string Fingerprint);
public sealed record SstProjectMonthBill(Guid Id, string Code, decimal Amount, decimal Received, DateOnly Due, bool Cancelled)
{
    public decimal Balance => Cancelled ? 0 : Amount - Received;
}
public sealed record SstProjectMonthListRow(Guid Project, string Code, string Name, string Employer, decimal? Fee,
    bool Registered, Guid? Archive, SstProjectMonthBill? Bill);
public sealed record SstProjectMonthList(IReadOnlyList<SstProjectMonthListRow> Rows, bool More, int Pending, decimal? Balance);
public sealed record SstProjectMonthView(Guid Project, string Code, string Name, DateOnly Period, int Version,
    DateTimeOffset? Registered, SstProductionSnapshot? Production, decimal? MonthlyFee, SstProjectMonthBill? Bill,
    Guid? Archive, bool MayRegister, bool MayBill, bool MayPublish);

public sealed class SstProjectProduction(TonniDb db, Access access, AccessService audit, SstArchive archive)
{
    public const string Title = "Produção do mês";
    public const string Closing = "Fechamento de contratos";
    public const string BillingLabel = "Mensalidade de SST";
    private const int PageSize = 25;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private bool Production => CanReadProduction(access.Unit);
    private bool Finance => CanReadFinance(access.Unit);
    public bool CanViewFinance => Finance;

    public static bool CanReadProduction(AllowedUnit unit) =>
        unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Reports);
    public static bool CanReadFinance(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Finance);

    public static DateOnly CurrentPeriod => PeriodStart(SstTrainings.Today);
    public static DateOnly PeriodStart(DateOnly date) => new(date.Year, date.Month, 1);

    private IQueryable<T> Local<T>(DbSet<T> items) where T : class, IBranchRecord =>
        items.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<SstProjectMonth> Months => Local(db.SstProjectMonths);

    public void Require(bool production = false, bool billing = false)
    {
        if (db.ProductSlug != "sst") throw new MissingRecord();
        if (!(Production || Finance) || production && !Production || billing && (!Finance || !access.Unit.Administrator))
            throw new AccessDenied();
    }

    public async Task<SstProjectMonthList> ListAsync(DateOnly period, string? search, bool pending, bool closing, int page, CancellationToken ct)
    {
        Require(production: !closing);
        if (closing && !Finance) throw new AccessDenied();
        var end = End(period);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var number = RecordCode.Parse(term, "CS");
        var rows = from project in Local(db.SstProjects).AsNoTracking()
                   join unit in Local(db.ClientUnits).AsNoTracking() on project.ClientUnitId equals unit.Id
                   join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                   join entry in Months.AsNoTracking().Where(row => row.Period == period) on project.Id equals entry.ProjectId into entries
                   from entry in entries.DefaultIfEmpty()
                   where (entry != null || project.Status == SstRelationships.Current && project.StartsOn <= end && (project.EndsOn == null || project.EndsOn >= period))
                       && (term == "" || number != null && project.Number == number || project.Name.Contains(term) || client.Name.Contains(term))
                   select new { project.Id, project.Number, project.Name, Employer = client.Name, project.Status,
                       Registered = entry != null, Fee = entry == null ? project.MonthlyFee : entry.MonthlyFee,
                       Receivable = entry == null ? null : entry.ReceivableId, Archive = entry == null ? null : entry.ArchiveDocumentId };
        if (closing) rows = rows.Where(row => row.Fee > 0 || row.Receivable != null);
        var open = rows.Where(row => closing ? row.Receivable == null && row.Status != SstRelationships.Canceled : !row.Registered);
        var totalPending = await open.CountAsync(ct);
        if (pending) rows = open;
        var items = await rows.OrderBy(row => row.Employer).ThenBy(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        Dictionary<Guid, SstProjectMonthBill> bills = [];
        decimal? balance = null;
        if (closing)
        {
            var billed = from title in Local(db.WorkshopReceivables).AsNoTracking()
                         join source in rows on (Guid?)title.Id equals source.Receivable
                         select title;
            balance = await billed.Where(row => row.CancelledAt == null).SumAsync(row => row.Amount - row.Received, ct);
            var ids = items.Select(row => row.Receivable).OfType<Guid>().ToArray();
            bills = (await billed.Where(row => ids.Contains(row.Id)).ToArrayAsync(ct)).ToDictionary(row => row.Id, Bill);
        }
        audit.Log(Branch, closing ? "sst.contrato_competencias_financeiras" : "sst.contrato_producao_listar");
        await db.SaveChangesAsync(ct);
        return new(items.Take(PageSize).Select(row => new SstProjectMonthListRow(row.Id, Code(row.Number), row.Name, row.Employer,
            closing ? row.Fee : null, row.Registered, Production ? row.Archive : null,
            row.Receivable is Guid id ? bills.GetValueOrDefault(id) : null)).ToArray(), items.Length > PageSize, totalPending, balance);
    }

    public async Task<SstProjectMonthView> ReadAsync(Guid id, DateOnly period, CancellationToken ct)
    {
        Require();
        var end = End(period);
        var project = await ProjectAsync(id, ct);
        var record = await Months.AsNoTracking().SingleOrDefaultAsync(row => row.ProjectId == id && row.Period == period, ct);
        var bill = Finance && record?.ReceivableId is Guid titleId
            ? Bill(await Local(db.WorkshopReceivables).AsNoTracking().SingleAsync(row => row.Id == titleId, ct))
            : null;
        var fee = record is null ? project.MonthlyFee : record.MonthlyFee;
        audit.Log(id, "sst.contrato_competencia_consultar");
        await db.SaveChangesAsync(ct);
        return new(id, Code(project.Number), project.Name, period, project.Version, record?.Registered,
            Production && record is not null ? Snapshot(record) : null, Finance ? fee : null, bill,
            Production ? record?.ArchiveDocumentId : null,
            Production && record is null && Eligible(project, period, end),
            Finance && access.Unit.Administrator && record is { ReceivableId: null, MonthlyFee: > 0 } && project.Status != SstRelationships.Canceled,
            Production && record is { ArchiveDocumentId: null });
    }

    public async Task<SstProductionPreview> PreviewAsync(Guid id, SstProjectProductionInput input, CancellationToken ct)
    {
        Require(production: true);
        var project = await ProjectAsync(id, ct);
        if (await Months.AnyAsync(row => row.ProjectId == id && row.Period == input.Period, ct))
            throw new ConcurrentEdit("A produção da competência já foi conferida.");
        return await BuildAsync(project, input, ct);
    }

    public async Task<Guid> RecordAsync(Guid id, SstProjectProductionConfirmation input, CancellationToken ct)
    {
        Require(production: true);
        await LockAsync(ct);
        var project = await ProjectAsync(id, ct);
        End(input.Production.Period);
        if (await Months.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Production.Operation, ct) is { } repeated)
        {
            if (repeated.ProjectId != id || repeated.ActorId != access.User.Id || repeated.Fingerprint != input.Fingerprint
                || repeated.ProjectVersion != input.Production.Version || repeated.Period != input.Production.Period)
                throw new ConcurrentEdit("O identificador já foi utilizado em outro fechamento.");
            return repeated.Id;
        }
        if (await Months.AnyAsync(row => row.ProjectId == id && row.Period == input.Production.Period, ct))
            throw new ConcurrentEdit("A produção da competência já foi conferida. Abra o registro existente.");
        var preview = await BuildAsync(project, input.Production, ct);
        if (preview.Fingerprint != input.Fingerprint)
            throw new ConcurrentEdit("As informações mudaram. Gere outra prévia da produção.");
        var record = new SstProjectMonth
        {
            Id = input.Production.Operation, CompanyId = Company, BranchId = Branch, ProjectId = id, ClientUnitId = project.ClientUnitId,
            Period = input.Production.Period, Registered = DateTimeOffset.UtcNow, ActorId = access.User.Id,
            Snapshot = JsonSerializer.Serialize(preview.Snapshot), Fingerprint = preview.Fingerprint,
            ProjectVersion = project.Version, MonthlyFee = project.MonthlyFee
        };
        db.SstProjectMonths.Add(record);
        audit.Log(id, "sst.contrato_producao_conferir");
        await db.SaveChangesAsync(ct);
        return record.Id;
    }

    public async Task<Guid> IssueAsync(Guid id, DateOnly period, SstProjectBillingInput input, CancellationToken ct)
    {
        Require(billing: true);
        End(period);
        await LockAsync(ct);
        var project = await ProjectAsync(id, ct);
        var record = await Months.SingleOrDefaultAsync(row => row.ProjectId == id && row.Period == period, ct)
            ?? throw new InvalidData("Confirme a produção antes de gerar a mensalidade.");
        if (record.ReceivableId is Guid existing)
        {
            var title = await Local(db.WorkshopReceivables).AsNoTracking().SingleAsync(row => row.Id == existing, ct);
            if (record.BillingOperation == input.Operation && title.Amount == input.ExpectedAmount && title.DueOn == input.Due) return existing;
            throw new ConcurrentEdit("A mensalidade já está vinculada a uma conta a receber.");
        }
        if (project.Status == SstRelationships.Canceled || record.MonthlyFee is not > 0)
            throw new InvalidData("A competência precisa ter mensalidade positiva e contrato regular.");
        if (input.Operation == Guid.Empty || input.ExpectedAmount != record.MonthlyFee || input.Due < SstTrainings.Today || input.Due.Year > 9998)
            throw new InvalidData("Confira a mensalidade registrada e informe um vencimento a partir de hoje.");
        var snapshot = Snapshot(record);
        record.ReceivableId = WorkshopReceivables.AddSstMonthlyCharge(db, record, snapshot.Employer, snapshot.Contract, input.Due);
        record.BillingOperation = input.Operation;
        audit.Log(id, "sst.contrato_mensalidade_gerar");
        await db.SaveChangesAsync(ct);
        return record.ReceivableId.Value;
    }

    public async Task<Guid> PublishAsync(Guid id, DateOnly period, CancellationToken ct)
    {
        Require(production: true);
        End(period);
        await LockAsync(ct);
        var project = await ProjectAsync(id, ct);
        var record = await Months.SingleOrDefaultAsync(row => row.ProjectId == id && row.Period == period, ct) ?? throw new MissingRecord();
        if (record.ArchiveDocumentId is Guid existing) return existing;
        var snapshot = Snapshot(record);
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        var label = record.Period.ToString("MM/yyyy", culture);
        var pdf = PdfReport.Create("Produção mensal de SST", [
            $"Contrato {snapshot.Contract} · Competência {label}", $"Empregador: {snapshot.Employer}", $"Estabelecimento: {snapshot.Site}",
            $"Período de atividade: {snapshot.From:dd/MM/yyyy} a {snapshot.To:dd/MM/yyyy}", $"Exames realizados: {snapshot.Exams}",
            $"Treinamentos realizados: {snapshot.Trainings}", $"Inspeções concluídas: {snapshot.Inspections}", $"Laudos publicados: {snapshot.Reports}"
        ]);
        var destination = Guid.NewGuid();
        await using var content = new MemoryStream(pdf, writable: false);
        var archived = await archive.PublishGeneratedAsync(destination, new(record.Id, record.ClientUnitId, project.EstablishmentId,
            null, $"Produção de SST · {snapshot.Contract} · {label}", "Administrativo", null, null),
            new($"{snapshot.Contract}-producao-{record.Period:yyyy-MM}.pdf", content, pdf.Length), ct);
        record.ArchiveDocumentId = archived;
        audit.Log(id, "sst.contrato_producao_publicar");
        await db.SaveChangesAsync(ct);
        return archived;
    }

    private async Task<SstProductionPreview> BuildAsync(SstProject project, SstProjectProductionInput input, CancellationToken ct)
    {
        var end = End(input.Period);
        if (input.Operation == Guid.Empty || input.Version != project.Version)
            throw new ConcurrentEdit("Confira a versão atual do contrato antes de fechar a produção.");
        if (!Eligible(project, input.Period, end))
            throw new InvalidData("Selecione um contrato ativo com vigência nesta competência.");
        var from = project.StartsOn > input.Period ? project.StartsOn.Value : input.Period;
        var to = project.EndsOn < end ? project.EndsOn.Value : end;
        if (to > SstTrainings.Today) to = SstTrainings.Today;
        if (from > to) throw new InvalidData("A vigência nesta competência ainda não começou.");
        var site = project.EstablishmentId;
        var sites = Local(db.SstEstablishments).Where(row => row.ClientUnitId == project.ClientUnitId && (site == null || row.Id == site));
        var name = await WorkshopReceivables.ClientNameAsync(db, Company, Branch, project.ClientUnitId, allowInactive: true, ct);
        var location = site is not null ? await sites.Select(row => row.Name).SingleAsync(ct) : "Todos os estabelecimentos do empregador";
        var exams = await Local(db.SstExams).CountAsync(row => row.Status == SstExams.Performed && row.PerformedOn >= from && row.PerformedOn <= to
            && sites.Any(place => place.Id == row.EstablishmentId), ct);
        var classes = await Local(db.SstTrainings).CountAsync(row => row.Status == SstTrainings.Held && row.Day >= from && row.Day <= to
            && sites.Any(place => place.Id == row.EstablishmentId), ct);
        var inspections = await Local(db.SstInspections).CountAsync(row => row.Completed != null && row.Day >= from && row.Day <= to
            && sites.Any(place => place.Id == row.EstablishmentId), ct);
        var after = ClimateAgenda.At(from, TimeOnly.MinValue);
        var before = ClimateAgenda.At(to.AddDays(1), TimeOnly.MinValue);
        var reports = await (from item in Local(db.SstTechnicalRevisions)
                             join report in Local(db.SstTechnicalReports) on item.ReportId equals report.Id
                             where item.Created >= after && item.Created < before && sites.Any(place => place.Id == report.EstablishmentId)
                             select item.ReportId).Distinct().CountAsync(ct);
        var snapshot = new SstProductionSnapshot(from, to, Code(project.Number), name, location, exams, classes, inspections, reports);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { project.Id, Input = input, Snapshot = snapshot })));
        return new(snapshot, fingerprint);
    }

    private async Task<SstProject> ProjectAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstProjects).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static bool Eligible(SstProject project, DateOnly month, DateOnly end) =>
        project.Status == SstRelationships.Current && project.StartsOn <= end && project.StartsOn <= SstTrainings.Today
        && (project.EndsOn == null || project.EndsOn >= month);

    private static DateOnly End(DateOnly period)
    {
        if (period.Day != 1 || period.Year < 1000 || period > CurrentPeriod)
            throw new InvalidData("Selecione uma competência mensal até o mês atual.");
        return period.AddMonths(1).AddDays(-1);
    }

    internal static string Code(ushort number) => RecordCode.Format(number, "CS");
    private static SstProductionSnapshot Snapshot(SstProjectMonth row) =>
        JsonSerializer.Deserialize<SstProductionSnapshot>(row.Snapshot) ?? throw new MissingRecord();
    private static SstProjectMonthBill Bill(WorkshopReceivable row) =>
        new(row.Id, RecordCode.Format(row.SequenceNumber, WorkshopReceivables.Prefix), row.Amount, row.Received, row.DueOn, row.CancelledAt.HasValue);
}
