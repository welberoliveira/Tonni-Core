using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstProjectInput(Guid? Employer, Guid? Site, Guid? Professional, string? Name, string? Services,
    string? Responsible, DateOnly? StartsOn, DateOnly? EndsOn, decimal? MonthlyFee, int Version = 0, Guid? Operation = null);
public sealed record SstProjectTransition(int Version, string? Status, string? Reason);
public sealed record SstProjectRow(Guid Id, ushort Number, Guid EmployerId, string Employer, Guid? Site, string Establishment,
    Guid? ProfessionalId, string Name, string Services, string Responsible, DateOnly? StartsOn, DateOnly? EndsOn,
    decimal? MonthlyFee, string Status, int Version, Guid? PhotoId, string? NegotiationStage, DateOnly? FollowUpOn)
{
    public string Code => RecordCode.Format(Number, "CS");
    public bool TermsLocked => Status == SstRelationships.Proposal && NegotiationStage == SstRelationships.NegotiationAccepted;
    public string Validity => Status == SstRelationships.Current && EndsOn < SstTrainings.Today ? "Vencido"
        : Status == SstRelationships.Current && StartsOn > SstTrainings.Today ? "Vigência futura" : Status;
    public SstProjectInput ToInput() => new(EmployerId, Site, ProfessionalId, Name, Services, Responsible, StartsOn, EndsOn, MonthlyFee, Version);
}
public sealed record SstProjectDetail(SstProjectRow Record, IReadOnlyList<SstProjectFile> Files, IReadOnlyList<SstRelationshipHistory> History,
    IReadOnlyList<SstNegotiationEntry> Negotiations);
public sealed record SstProjectTotals(int Proposals, int Active, int Expiring, int Expired, int Closed, decimal? ActiveMonthlyValue);
public sealed record SstProjectPage(IReadOnlyList<SstProjectRow> Rows, bool HasNext, SstProjectTotals Totals);

public sealed partial class SstRelationships
{
    private sealed class ProjectSelection
    {
        public required SstProject Record { get; init; }
        public required string Employer { get; init; }
        public required string Establishment { get; init; }
    }

    public const string Proposal = "Proposta";
    public const string Current = "Ativo";
    public const string Closed = "Encerrado";
    public const string Canceled = "Cancelado";
    public static IReadOnlyList<int> ProjectPageSizes { get; } = [10, 25, 50, 100];

    public async Task<SstProjectPage> ProjectsAsync(string? search, Guid? employer, string? status, int page, CancellationToken ct,
        int pageSize = PageSize, bool negotiations = false, string? negotiationStage = null)
    {
        Require();
        if (negotiations) RequireNegotiation();
        if (!ProjectPageSizes.Contains(pageSize)) throw new InvalidData("Selecione 10, 25, 50 ou 100 registros por página.");
        var term = CompanyService.Text(search, "Busca", 150, false);
        var today = SstTrainings.Today;
        var soon = today.AddDays(60);
        var rows = Projects();
        if (negotiations)
        {
            rows = rows.Where(item => item.Record.Status == Proposal || item.Record.NegotiationStage != null);
            if (negotiationStage is not (null or ""))
            {
                if (!NegotiationStages.Contains(negotiationStage)) throw new InvalidData("Selecione uma etapa da negociação.");
                rows = negotiationStage == NegotiationPreparing
                    ? rows.Where(item => item.Record.NegotiationStage == null || item.Record.NegotiationStage == NegotiationPreparing)
                    : rows.Where(item => item.Record.NegotiationStage == negotiationStage);
            }
        }
        if (employer.HasValue) rows = rows.Where(item => item.Record.ClientUnitId == employer);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, "CS");
            rows = code.HasValue ? rows.Where(item => item.Record.Number == code) : rows.Where(item =>
                item.Record.Name.Contains(term) || item.Employer.Contains(term) || item.Record.Responsible.Contains(term));
        }
        var finance = Finance;
        var totals = await rows.GroupBy(_ => 1).Select(items => new SstProjectTotals(
            items.Count(item => item.Record.Status == Proposal),
            items.Count(item => item.Record.Status == Current && item.Record.StartsOn <= today && (item.Record.EndsOn == null || item.Record.EndsOn >= today)),
            items.Count(item => item.Record.Status == Current && item.Record.EndsOn >= today && item.Record.EndsOn <= soon),
            items.Count(item => item.Record.Status == Current && item.Record.EndsOn < today),
            items.Count(item => item.Record.Status == Closed),
            finance ? items.Sum(item => item.Record.Status == Current && item.Record.StartsOn <= today
                && (item.Record.EndsOn == null || item.Record.EndsOn >= today) ? item.Record.MonthlyFee : null) : null))
            .SingleOrDefaultAsync(ct) ?? new(0, 0, 0, 0, 0, null);
        totals = totals with { ActiveMonthlyValue = Finance ? totals.ActiveMonthlyValue ?? 0 : null };
        rows = status switch
        {
            "propostas" => rows.Where(item => item.Record.Status == Proposal),
            "ativos" => rows.Where(item => item.Record.Status == Current && item.Record.StartsOn <= today && (item.Record.EndsOn == null || item.Record.EndsOn >= today)),
            "futuros" => rows.Where(item => item.Record.Status == Current && item.Record.StartsOn > today),
            "vencendo" => rows.Where(item => item.Record.Status == Current && item.Record.EndsOn >= today && item.Record.EndsOn <= soon),
            "vencidos" => rows.Where(item => item.Record.Status == Current && item.Record.EndsOn < today),
            "encerrados" => rows.Where(item => item.Record.Status == Closed),
            "cancelados" => rows.Where(item => item.Record.Status == Canceled),
            null or "" => rows,
            _ => throw new InvalidData("Selecione uma situação válida para os contratos.")
        };
        var ordered = negotiations ? rows.OrderBy(item => item.Record.FollowUpOn == null).ThenBy(item => item.Record.FollowUpOn)
            .ThenByDescending(item => item.Record.Number) : rows.OrderByDescending(item => item.Record.Number);
        var result = await ProjectRows(ordered.Skip((Math.Clamp(page, 1, 10000) - 1) * pageSize).Take(pageSize + 1)).ToArrayAsync(ct);
        return new(result.Take(pageSize).ToArray(), result.Length > pageSize, totals);
    }

    public async Task<SstProjectDetail> ProjectAsync(Guid id, CancellationToken ct)
    {
        Require();
        var project = await ProjectRows(Projects().Where(item => item.Record.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var files = Reports ? await Local(db.SstProjectFiles).AsNoTracking().Where(item => item.ProjectId == id)
            .OrderBy(item => item.Created).ThenBy(item => item.Id).ToArrayAsync(ct) : [];
        var history = await (from entry in Local(db.Audit).AsNoTracking()
                             join actor in db.Accounts.AsNoTracking() on entry.ActorId equals actor.Id
                             where entry.EntityId == id && (entry.Action == "sst.contrato_cadastrar" || entry.Action == "sst.contrato_editar"
                                 || entry.Action == "sst.contrato_ativar" || entry.Action == "sst.contrato_encerrar" || entry.Action == "sst.contrato_cancelar"
                                 || entry.Action == "sst.contrato_foto" || entry.Action == "sst.contrato_anexar")
                             orderby entry.Created descending, entry.Id descending
                             select new SstRelationshipHistory(entry.Action, actor.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);
        await AuditAsync(id, "sst.contrato_consultar", null, ct);
        return new(project, files, history, MayNegotiate ? await NegotiationHistoryAsync(id, ct) : []);
    }

    public async Task<Guid> SaveProjectAsync(Guid? id, SstProjectInput input, Upload? upload, CancellationToken ct, Upload? photo = null)
    {
        RequireAdmin();
        if (upload is not null || photo is not null) access.Require(Permission.Reports);
        if (input.MonthlyFee.HasValue && !Finance) throw new AccessDenied();
        await LockAsync(ct);
        var operation = Operation(input.Operation);
        if (!id.HasValue && await Local(db.SstProjects).Where(item => item.OperationId == operation)
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct) is Guid saved) return saved;
        var row = id.HasValue ? await FindAsync(db.SstProjects, id.Value, ct) : new SstProject
        { CompanyId = Company, BranchId = Branch, OperationId = operation, Status = Proposal };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Status is not (Proposal or Current)) throw new InvalidData("O contrato está encerrado ou cancelado.");
        if (row.Status == Proposal && row.NegotiationStage == NegotiationAccepted)
            throw new InvalidData("Reabra a negociação para revisar a proposta aceita.");
        if (row.Status == Current && (input.Employer != row.ClientUnitId || input.Site != row.EstablishmentId))
            throw new InvalidData("O empregador e o estabelecimento são definidos antes da ativação.");
        var employer = await ValidateEmployerAsync(input.Employer, input.Site, ct);
        if (input.StartsOn is { Year: < 1000 } || input.EndsOn is { Year: < 1000 } || input.StartsOn > input.EndsOn
            || row.Status == Current && !input.StartsOn.HasValue)
            throw new InvalidData("Confira as datas de vigência. O fim deve ser igual ou posterior ao início.");
        if (input.MonthlyFee is decimal fee && (fee < 0 || fee > 9999999999.99m || decimal.Round(fee, 2) != fee))
            throw new InvalidData("Informe uma mensalidade válida com até duas casas decimais.");
        var name = CompanyService.Text(input.Name, "Nome do projeto", 150);
        var services = CompanyService.Text(input.Services, "Serviços incluídos", 2000, false);
        var responsible = input.Professional is Guid professional
            ? row.ProfessionalId == professional && row.StartsOn == input.StartsOn && row.ClientUnitId == employer ? row.Responsible
                : await ResolveAsync(professional, employer, input.StartsOn ?? SstTrainings.Today, ct)
            : CompanyService.Text(input.Responsible, "Responsável", 150);
        var data = upload is null ? null : await SstPrevention.ReadEvidenceAsync(upload, verifier, false, ct);
        if (data is not null && data.Media != "application/pdf") throw new InvalidData("Envie o documento do contrato em PDF.");
        var picture = photo is null ? null : await SstPrevention.ReadEvidenceAsync(photo, verifier, true, ct);
        if (!id.HasValue)
            row.Number = await NextAsync(Local(db.SstProjects).Select(item => (int?)item.Number), ct);
        var attachments = new List<SstProjectFile>(2);
        try
        {
            foreach (var (file, isPhoto) in new[] { (data, false), (picture, true) })
            {
                if (file is null || await Local(db.SstProjectFiles).AnyAsync(item => item.ProjectId == row.Id && item.OperationId == operation && item.Photo == isPhoto, ct)) continue;
                var objectKey = $"{Company:N}/{Branch:N}/sst-contratos/{Guid.NewGuid():N}";
                attachments.Add(new() { CompanyId = Company, BranchId = Branch, ProjectId = row.Id, OperationId = operation,
                    Name = file.Name, MediaType = file.Media, Photo = isPhoto, ObjectKey = objectKey, Author = Author(), Created = DateTimeOffset.UtcNow });
                await storage.PutAsync(objectKey, file.Bytes, file.Media, ct);
            }
            row.ClientUnitId = employer;
            row.EstablishmentId = input.Site;
            row.ProfessionalId = input.Professional;
            row.Name = name;
            row.Services = services;
            row.Responsible = responsible;
            row.StartsOn = input.StartsOn;
            row.EndsOn = input.EndsOn;
            if (Finance) row.MonthlyFee = input.MonthlyFee;
            if (id.HasValue) row.Version++;
            else db.SstProjects.Add(row);
            foreach (var file in attachments)
            {
                db.SstProjectFiles.Add(file);
                audit.Log(row.Id, file.Photo ? "sst.contrato_foto" : "sst.contrato_anexar");
            }
            await AuditAsync(row.Id, id.HasValue ? "sst.contrato_editar" : "sst.contrato_cadastrar", null, ct);
        }
        catch
        {
            foreach (var file in attachments)
            {
                try { await storage.DeleteAsync(file.ObjectKey, CancellationToken.None); }
                catch (Amazon.Runtime.AmazonServiceException) { /* Objects without a database link remain private. */ }
            }
            throw;
        }
        return row.Id;
    }

    public async Task ChangeProjectAsync(Guid id, SstProjectTransition input, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var row = await FindAsync(db.SstProjects, id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        var action = (row.Status, input.Status) switch
        {
            (Proposal, Current) => "sst.contrato_ativar",
            (Current, Closed) => "sst.contrato_encerrar",
            (Proposal, Canceled) or (Current, Canceled) => "sst.contrato_cancelar",
            _ => throw new InvalidData("O contrato não pode passar para esta situação.")
        };
        string? reason = null;
        if (input.Status == Current)
        {
            if (row.NegotiationStage is not (null or NegotiationAccepted))
                throw new InvalidData("Registre o aceite da negociação antes de ativar o contrato.");
            var employer = await ValidateEmployerAsync(row.ClientUnitId, row.EstablishmentId, ct);
            if (!row.StartsOn.HasValue || row.EndsOn < SstTrainings.Today)
                throw new InvalidData("Informe o início e confira o vencimento da vigência para ativar o contrato.");
            if (row.ProfessionalId is Guid person) await ResolveAsync(person, employer, row.StartsOn.Value, ct);
        }
        else reason = CompanyService.Text(input.Reason, "Motivo", 400);
        row.Status = input.Status!;
        row.Version++;
        await AuditAsync(id, action, reason, ct);
    }

    public async Task<(string Name, byte[] Bytes, string MediaType)> ProjectFileAsync(Guid id, Guid file, CancellationToken ct, bool photoOnly = false)
    {
        Require();
        access.Require(Permission.Reports);
        var item = await Local(db.SstProjectFiles).AsNoTracking().SingleOrDefaultAsync(row => row.ProjectId == id && row.Id == file && (!photoOnly || row.Photo), ct)
            ?? throw new MissingRecord();
        var bytes = await storage.GetAsync(item.ObjectKey, ct) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.contrato_baixar", null, ct);
        return (item.Name, bytes, item.MediaType);
    }

    private IQueryable<ProjectSelection> Projects() =>
        from project in Local(db.SstProjects).AsNoTracking()
        join employer in Employers(false) on project.ClientUnitId equals employer.Id
        join site in Local(db.SstEstablishments).AsNoTracking() on project.EstablishmentId equals (Guid?)site.Id into sites
        from site in sites.DefaultIfEmpty()
        select new ProjectSelection { Record = project, Employer = employer.Name, Establishment = site.Name ?? "" };

    private IQueryable<SstProjectRow> ProjectRows(IQueryable<ProjectSelection> rows)
    {
        var finance = Finance;
        var reports = Reports;
        var photos = Local(db.SstProjectFiles).AsNoTracking().Where(file => file.Photo);
        return rows.Select(item => new SstProjectRow(item.Record.Id, item.Record.Number, item.Record.ClientUnitId, item.Employer,
            item.Record.EstablishmentId, item.Establishment, item.Record.ProfessionalId, item.Record.Name, item.Record.Services,
            item.Record.Responsible, item.Record.StartsOn, item.Record.EndsOn, finance ? item.Record.MonthlyFee : null,
            item.Record.Status, item.Record.Version, reports ? photos.Where(file => file.ProjectId == item.Record.Id)
                .OrderByDescending(file => file.Created).ThenByDescending(file => file.Id).Select(file => (Guid?)file.Id).FirstOrDefault() : null,
            item.Record.NegotiationStage, item.Record.FollowUpOn));
    }

    private async Task<Guid> ValidateEmployerAsync(Guid? employer, Guid? site, CancellationToken ct)
    {
        if (employer is not Guid id || !await DbScope.ActiveClientAsync(db, Company, Branch, id, ct))
            throw new InvalidData("Selecione um empregador ativo da filial.");
        if (site.HasValue && (await structure.ActiveEstablishmentAsync(site, ct)).ClientUnitId != id)
            throw new InvalidData("Selecione um estabelecimento do empregador informado.");
        return id;
    }
}
