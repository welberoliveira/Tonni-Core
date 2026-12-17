using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstCertificateInput(Guid? Worker, Guid? Encounter, string? Kind, DateOnly? StartsOn, DateOnly? EndsOn,
    DateOnly? IssuedOn, string? Issuer, bool CountsAsAbsence, string? Classification, string? ClassificationGroup,
    int Version = 0, Guid? Operation = null, bool ConfirmRegistration = false);
public sealed record SstCertificateFilter(Guid? Worker = null, Guid? Encounter = null, Guid? Employer = null, Guid? Site = null, Guid? Group = null,
    string? Search = null, string? Status = null, string? Kind = null, DateOnly? From = null, DateOnly? To = null, bool Today = false,
    string? EmployerGroup = null);
public sealed record SstCertificateTransition(int Version, string? Status, string? Reason);
public sealed record SstCertificateOrigin(Guid Id, Guid Worker, string Code, string Status);
public sealed record SstCertificateGroup(Guid Id, string Code, string Name);
public sealed record SstCertificateOccupation(Guid RoleId, string Role, IReadOnlyList<SstCertificateGroup> Groups);
public sealed record SstCertificateRow(Guid Id, ushort Number, string Worker, string Registration, string Establishment,
    DateOnly StartsOn, DateOnly EndsOn, string Kind, string Status, bool CountsAsAbsence)
{
    public string Code => RecordCode.Format(Number, SstCertificates.Prefix);
}
public sealed record SstCertificatePage(IReadOnlyList<SstCertificateRow> Rows, bool HasNext);
public sealed record SstCertificateDetail(SstCertificate Record, SstCertificateOrigin? Origin, IReadOnlyList<SstCertificateFile> Files,
    IReadOnlyList<SstRelationshipHistory> History, SstCertificateOccupation? Occupation = null)
{
    public string Code => RecordCode.Format(Record.Number, SstCertificates.Prefix);
}

public sealed partial class SstCertificates(TonniDb db, Access access, AccessService audit, SstStructure structure, SstEncounters encounters,
    IObjectStore storage, FileVerification verifier)
{
    public const string Prefix = "AT";
    public const string Draft = "Rascunho";
    public const string Registered = "Registrado";
    public const string Canceled = "Cancelado";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Registered, Canceled];
    public static IReadOnlyList<string> Kinds { get; } = ["Atestado de afastamento", "Declaração de comparecimento", "Atestado de acompanhamento", "Outro documento"];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    public bool MayReport => access.Unit.Can(Permission.Reports);
    private IQueryable<SstCertificate> Records => Local(db.SstCertificates);
    private IQueryable<SstCertificate> Visible => VisibleRows(db, access);
    private IQueryable<SstCertificateFile> Files => Local(db.SstCertificateFiles);

    public void Require()
    {
        structure.Require();
        access.Require(Permission.Clinical);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : IBranchRecord => rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    internal static IQueryable<SstCertificate> VisibleRows(TonniDb db, Access access)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        var actor = access.User.Id;
        var admin = access.Unit.Administrator;
        var encounters = SstEncounters.VisibleRows(db, access);
        return db.SstCertificates.Where(row => row.CompanyId == company && row.BranchId == branch && (admin
            || (row.EncounterId == null && row.RecorderId == actor) || encounters.Any(encounter => encounter.Id == row.EncounterId)));
    }

    internal static IQueryable<SstCertificate> LeavesAt(IQueryable<SstCertificate> certificates, DateOnly day) => certificates.Where(row =>
        row.Status == Registered && row.CountsAsAbsence && row.StartsOn <= day && row.EndsOn >= day);

    private IQueryable<SstCertificate> Filter(SstCertificateFilter filter)
    {
        if (filter.From > filter.To || filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 })
            throw new InvalidData("Informe um período válido.");
        if (!string.IsNullOrEmpty(filter.Status) && !Statuses.Contains(filter.Status)) throw new InvalidData("Selecione uma situação válida.");
        if (!string.IsNullOrEmpty(filter.Kind) && !Kinds.Contains(filter.Kind)) throw new InvalidData("Selecione um tipo de documento válido.");
        var rows = Visible.AsNoTracking();
        if (filter.Worker.HasValue) rows = rows.Where(row => row.WorkerId == filter.Worker);
        if (filter.Encounter.HasValue) rows = rows.Where(row => row.EncounterId == filter.Encounter);
        var employerGroup = CompanyService.Text(filter.EmployerGroup, "Grupo do empregador", 100, false);
        if (filter.Employer.HasValue || employerGroup.Length != 0)
        {
            var sites = SstEmployerScope.Sites(db, access, filter.Employer, employerGroup).Select(site => site.Id);
            rows = rows.Where(row => sites.Contains(row.EstablishmentId));
        }
        if (filter.Site.HasValue) rows = rows.Where(row => row.EstablishmentId == filter.Site);
        if (filter.Group.HasValue) rows = rows.Where(row => Local(db.SstGroupWorkers).Any(member => member.GroupId == filter.Group && member.WorkerId == row.WorkerId));
        if (filter.From.HasValue) rows = rows.Where(row => row.EndsOn >= filter.From);
        if (filter.To.HasValue) rows = rows.Where(row => row.StartsOn <= filter.To);
        if (!string.IsNullOrEmpty(filter.Status)) rows = rows.Where(row => row.Status == filter.Status);
        if (!string.IsNullOrEmpty(filter.Kind)) rows = rows.Where(row => row.Kind == filter.Kind);
        if (filter.Today) rows = LeavesAt(rows, SstTrainings.Today);
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            rows = number.HasValue ? rows.Where(row => row.Number == number) : rows.Where(row => row.Worker.Contains(term) || row.Registration.Contains(term)
                || row.Establishment.Contains(term) || row.Employer.Contains(term));
        }
        return rows;
    }

    public async Task<SstCertificatePage> ListAsync(SstCertificateFilter filter, int page, CancellationToken ct)
    {
        Require();
        var rows = await Filter(filter).OrderByDescending(row => row.StartsOn).ThenByDescending(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new SstCertificateRow(row.Id, row.Number, row.Worker, row.Registration, row.Establishment,
                row.StartsOn, row.EndsOn, row.Kind, row.Status, row.CountsAsAbsence)).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.atestado_listar", ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<SstCertificateOrigin> EncounterAsync(Guid id, CancellationToken ct)
    {
        Require();
        var detail = await encounters.ReadAsync(id, ct);
        return new(id, detail.Record.WorkerId, detail.Code, detail.Record.Status);
    }

    public async Task<SstCertificateDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, false, ct);
        var origin = row.EncounterId is Guid encounter ? await EncounterAsync(encounter, ct) : null;
        var files = await Files.AsNoTracking().Where(item => item.CertificateId == id).OrderBy(item => item.Created).ThenBy(item => item.Id).ToArrayAsync(ct);
        var history = await (from entry in Local(db.Audit).AsNoTracking()
            join author in db.Accounts.AsNoTracking() on entry.ActorId equals author.Id
            where entry.EntityId == id && (entry.Action == "sst.atestado_cadastrar" || entry.Action == "sst.atestado_editar"
                || entry.Action == "sst.atestado_situacao" || entry.Action == "sst.atestado_anexar")
            orderby entry.Created descending, entry.Id descending
            select new SstRelationshipHistory(entry.Action, author.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);
        await AuditAsync(id, "sst.atestado_consultar", ct);
        return new(row, origin, files, history, ReadOccupation(row.OccupationalSnapshot));
    }

    public async Task<Guid> SaveAsync(Guid? id, SstCertificateInput input, Upload? file, CancellationToken ct)
    {
        Require();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct);
        var operation = input.Operation is Guid token && token != Guid.Empty ? token : Guid.NewGuid();
        if (!id.HasValue && await Visible.AsNoTracking().Where(row => row.RecorderId == Actor && row.OperationId == operation)
            .Select(row => new { row.Id, row.Status }).SingleOrDefaultAsync(ct) is { } previous)
        {
            if (input.ConfirmRegistration && previous.Status != Registered)
                throw new ConcurrentEdit("A operação já gravou um documento. Confira a situação antes de confirmar.");
            return previous.Id;
        }
        var row = id.HasValue ? await FindAsync(id.Value, true, ct) : new SstCertificate
            { CompanyId = Company, BranchId = Branch, RecorderId = Actor, OperationId = operation, Status = Draft };
        if (id.HasValue)
        {
            CheckDraft(row, input.Version);
            if (row.WorkerId != input.Worker || row.EncounterId != input.Encounter)
                throw new InvalidData("O trabalhador e o atendimento são definidos no cadastro.");
        }
        else await CaptureAsync(row, input, ct);
        if (input.StartsOn is not { Year: >= 1000 } from || input.EndsOn is not { Year: >= 1000 } to || to < from)
            throw new InvalidData("Informe as datas do documento. O fim deve ser igual ou posterior ao início.");
        if (input.IssuedOn is { Year: < 1000 }) throw new InvalidData("Informe uma data de emissão válida.");
        if (input.Kind is not { } kind || !Kinds.Contains(kind)) throw new InvalidData("Selecione um tipo de documento válido.");
        row.StartsOn = from;
        row.EndsOn = to;
        row.IssuedOn = input.IssuedOn;
        row.Kind = kind;
        row.CountsAsAbsence = input.CountsAsAbsence;
        row.Issuer = CompanyService.Text(input.Issuer, "Emissor do documento", 180, false);
        row.Classification = CompanyService.Text(input.Classification, "CID informado", 20, false).ToUpperInvariant();
        row.ClassificationGroup = CompanyService.Text(input.ClassificationGroup, "Grupo de CID informado", 120, false);
        if (row.ClassificationGroup.Length > 0 && row.Classification.Length == 0) throw new InvalidData("Informe o CID que corresponde ao grupo registrado.");
        if (id.HasValue) row.Version++;
        else
        {
            var next = (await Records.Select(item => (int?)item.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de atestados chegou ao limite.");
            row.Number = (ushort)next;
            db.SstCertificates.Add(row);
        }
        if (input.ConfirmRegistration)
            Confirm(row);
        await PersistAsync(row, file, operation, id.HasValue ? "sst.atestado_editar" : "sst.atestado_cadastrar", ct);
        return row.Id;
    }

    public async Task AddFileAsync(Guid id, int version, Guid? token, Upload upload, CancellationToken ct)
    {
        Require();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct);
        var row = await FindAsync(id, true, ct);
        var operation = token is Guid request && request != Guid.Empty ? request : Guid.NewGuid();
        if (await Files.AnyAsync(item => item.CertificateId == id && item.OperationId == operation, ct)) return;
        CheckDraft(row, version);
        row.Version++;
        await PersistAsync(row, upload, operation, null, ct);
    }

    public async Task ChangeAsync(Guid id, SstCertificateTransition input, CancellationToken ct)
    {
        Require();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct);
        var row = await FindAsync(id, true, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (input.Status == Registered && row.Status == Draft) Confirm(row);
        else if (input.Status == Canceled && row.Status is Draft or Registered)
            row.CancellationReason = CompanyService.Text(input.Reason, "Motivo do cancelamento", 400);
        else throw new InvalidData("Selecione uma mudança de situação disponível.");
        row.Status = input.Status;
        row.Version++;
        await AuditAsync(row.Id, "sst.atestado_situacao", ct, row.Status);
    }

    private static void Confirm(SstCertificate row)
    {
        row.Status = Registered;
        row.ConfirmedAt = DateTimeOffset.UtcNow;
    }

    public async Task<SstPreventionFile> DownloadAsync(Guid id, Guid file, CancellationToken ct)
    {
        Require();
        if (!await Visible.AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var item = await Files.AsNoTracking().SingleOrDefaultAsync(row => row.Id == file && row.CertificateId == id, ct) ?? throw new MissingRecord();
        var content = await storage.GetAsync(item.ObjectKey, ct) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.atestado_baixar", ct);
        return new(content, item.Name, item.MediaType);
    }

    public async Task<SstPreventionFile> PreviewAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var detail = await ReadAsync(id, ct);
        var row = detail.Record;
        var lines = new List<string> { $"{detail.Code} · {row.Kind} · {row.Status}", $"Trabalhador: {row.Worker} · {row.Registration}",
            $"Empregador: {row.Employer} · {row.Establishment}", $"Período registrado: {row.StartsOn:dd/MM/yyyy} a {row.EndsOn:dd/MM/yyyy}",
            $"Contabilização como afastamento: {(row.CountsAsAbsence ? "Sim" : "Não")}" };
        if (row.Issuer.Length > 0) lines.Add($"Emissor informado: {row.Issuer}");
        if (detail.Occupation is { } occupation)
        {
            lines.Add($"Função registrada: {occupation.Role}");
            lines.AddRange(occupation.Groups.Select(group => $"GHE registrado: {group.Code} · {group.Name}"));
        }
        if (row.IssuedOn.HasValue) lines.Add($"Emissão do documento: {row.IssuedOn:dd/MM/yyyy}");
        if (detail.Origin is { } origin) lines.Add($"Atendimento vinculado: {origin.Code}");
        lines.AddRange(detail.Files.Select(item => $"Documento arquivado: {item.Name}"));
        await AuditAsync(id, "sst.atestado_exportar", ct);
        return new(PdfReport.Create("Prévia do registro de atestado · Uso interno", lines), $"{detail.Code}-registro.pdf");
    }

    private async Task CaptureAsync(SstCertificate row, SstCertificateInput input, CancellationToken ct)
    {
        if (input.Worker is not Guid worker || worker == Guid.Empty) throw new InvalidData("Selecione o trabalhador.");
        var person = await structure.GetAsync(SstStructure.Workers, worker, ct);
        if (!person.Active) throw new InvalidData("Selecione um trabalhador ativo da filial.");
        var site = await structure.ActiveEstablishmentAsync(person.Form.Parent, ct);
        if (input.Encounter is Guid encounter)
        {
            var origin = await EncounterAsync(encounter, ct);
            if (origin.Worker != worker || origin.Status == SstEncounters.Canceled)
                throw new InvalidData("Vincule um atendimento válido do mesmo trabalhador.");
            row.EncounterId = origin.Id;
        }
        row.WorkerId = worker;
        row.Worker = person.Title;
        row.Registration = person.Form.Code ?? "";
        row.EstablishmentId = site.Id;
        row.Establishment = site.Name;
        row.Employer = await (from unit in Local(db.ClientUnits) join client in db.Clients on unit.ClientId equals client.Id
            where unit.Id == site.ClientUnitId select client.Name).SingleAsync(ct);
        if (person.Form.Role is Guid role)
        {
            var occupation = await structure.GetAsync(SstStructure.Roles, role, ct);
            row.Sector = occupation.Form.Sector ?? "";
            var memberships = await (from member in Local(db.SstGroupWorkers).AsNoTracking()
                                     join exposure in Local(db.SstGroups).AsNoTracking() on member.GroupId equals exposure.Id
                                     where member.WorkerId == worker && member.EstablishmentId == site.Id && exposure.Active
                                     orderby exposure.SequenceNumber
                                     select new { exposure.Id, exposure.SequenceNumber, exposure.Name }).ToArrayAsync(ct);
            var groups = memberships.Select(group => new SstCertificateGroup(group.Id, RecordCode.Format(group.SequenceNumber, "GH"), group.Name)).ToArray();
            row.OccupationalSnapshot = JsonSerializer.Serialize(new SstCertificateOccupation(role, occupation.Title, groups));
        }
    }

    private static SstCertificateOccupation? ReadOccupation(string? snapshot) => snapshot is null
        ? null : JsonSerializer.Deserialize<SstCertificateOccupation>(snapshot);

    private async Task PersistAsync(SstCertificate row, Upload? upload, Guid operation, string? action, CancellationToken ct)
    {
        var data = upload is null || await Files.AnyAsync(item => item.CertificateId == row.Id && item.OperationId == operation, ct)
            ? null : await SstPrevention.ReadEvidenceAsync(upload, verifier, false, ct);
        if (data is not null && data.Media != "application/pdf" && !data.Media.StartsWith("image/", StringComparison.Ordinal))
            throw new InvalidData("Selecione um PDF ou uma imagem para o atestado.");
        string? objectKey = null;
        try
        {
            if (data is not null)
            {
                objectKey = $"{Company:N}/{Branch:N}/sst-atestado/{Guid.NewGuid():N}";
                await storage.PutAsync(objectKey, data.Bytes, data.Media, ct);
                db.SstCertificateFiles.Add(new() { CertificateId = row.Id, CompanyId = Company, BranchId = Branch, OperationId = operation,
                    Name = data.Name, MediaType = data.Media, ObjectKey = objectKey, Created = DateTimeOffset.UtcNow,
                    Author = access.User.Name[..Math.Min(150, access.User.Name.Length)] });
                audit.Log(row.Id, "sst.atestado_anexar");
            }
            if (action is not null)
            {
                audit.Log(row.Id, action);
                if (row.Status == Registered) audit.Log(row.Id, "sst.atestado_situacao", detail: Registered);
            }
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (objectKey is not null)
            {
                try { await storage.DeleteAsync(objectKey, CancellationToken.None); }
                catch (Amazon.Runtime.AmazonServiceException) { /* O objeto privado só fica disponível com a referência registrada. */ }
            }
            throw;
        }
    }

    private static void CheckDraft(SstCertificate row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Status != Draft) throw new InvalidData("Altere apenas atestados em rascunho.");
    }

    private async Task<SstCertificate> FindAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var rows = Visible;
        if (!tracking) rows = rows.AsNoTracking();
        return await rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct, string? detail = null)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }
}
