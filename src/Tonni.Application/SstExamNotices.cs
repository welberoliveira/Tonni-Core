using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstExamContactInput(string? Email, int Version);
public sealed record SstExamContactView(Guid Worker, string Name, string? Email, int Version);
public sealed record SstExamNoticeLogistics(TimeOnly? Time, string? Place);
public sealed record SstExamNoticeInput(int Version, Guid Operation, TimeOnly? Time, string? Place);
public sealed record SstExamNoticeRow(Guid Id, DateOnly Day, TimeOnly Time, string Place, DateTimeOffset Created,
    DateTimeOffset? Sent, string Status);
public sealed record SstExamNoticePanel(bool HasContact, bool MayQueue, IReadOnlyList<SstExamNoticeRow> History);

public sealed partial class SstExamNotices(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection, Product product)
{
    public const string JobKind = "sst.exame_convocar";
    private static readonly TimeZoneInfo LocalTime = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public bool MayManage => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public async Task<SstExamContactView> ReadContactAsync(Guid worker, CancellationToken ct)
    {
        Require(manage: true);
        var person = await FindWorkerAsync(worker, ct);
        var row = await Contacts().AsNoTracking().SingleOrDefaultAsync(item => item.WorkerId == worker, ct);
        audit.Log(worker, "sst.exame_contato_consultar");
        await db.SaveChangesAsync(ct);
        return new(worker, person.Name, row is { Enabled: true } ? Unprotect(row) : null, row?.Version ?? 0);
    }

    public async Task SaveContactAsync(Guid worker, SstExamContactInput input, CancellationToken ct)
    {
        Require(manage: true);
        await LockAsync(ct);
        var person = await FindWorkerAsync(worker, ct);
        var email = CompanyService.Text(input.Email, "E-mail para convocação", 254, false);
        if (email.Length > 0 && (!person.Active || !MailAddress.TryCreate(email, out var address)
            || !string.Equals(address.Address, email, StringComparison.Ordinal)))
            throw new InvalidData("Informe um endereço de e-mail válido para um trabalhador ativo.");
        var row = await Contacts().SingleOrDefaultAsync(item => item.WorkerId == worker, ct);
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (row is null)
        {
            if (email.Length == 0) return;
            row = new SstExamContact { CompanyId = Company, BranchId = Branch, WorkerId = worker, EstablishmentId = person.Establishment };
            db.SstExamContacts.Add(row);
        }
        else
        {
            if (row.Enabled ? string.Equals(Unprotect(row), email, StringComparison.Ordinal) : email.Length == 0) return;
            row.Version++;
        }
        row.Enabled = email.Length > 0;
        row.ProtectedEmail = row.Enabled ? Protector(row).Protect(email) : "";
        audit.Log(worker, row.Enabled ? "sst.exame_contato_salvar" : "sst.exame_contato_remover");
        await db.SaveChangesAsync(ct);
    }

    internal async Task<HashSet<Guid>> AvailableContactsAsync(Guid[] workers, CancellationToken ct)
    {
        Require(manage: true);
        if (workers.Length == 0) return [];
        var available = await Contacts().AsNoTracking().Where(row => row.Enabled && workers.Contains(row.WorkerId))
            .Select(row => row.WorkerId).ToArrayAsync(ct);
        return available.ToHashSet();
    }

    public async Task<SstExamNoticePanel> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var exam = await ExamAsync(id, ct);
        var rows = await (from notice in Notices().AsNoTracking()
                          join job in Jobs().AsNoTracking() on notice.JobId equals job.Id
                          where notice.ExamId == id
                          orderby notice.Created descending, notice.Id descending
                          select new SstExamNoticeRow(notice.Id, notice.Day, notice.Time, notice.Place, notice.Created, notice.Sent,
                              notice.Sent != null ? "Enviada" : job.Failed != null ? "Falha de envio" :
                              job.Done != null ? "Desatualizada" : "Na fila")).Take(30).ToArrayAsync(ct);
        var contact = MayManage && await Contacts().AnyAsync(row => row.WorkerId == exam.WorkerId && row.Enabled, ct);
        return new(contact, contact && exam.Status == SstExams.Scheduled && exam.Day >= SstTrainings.Today, rows);
    }

    public async Task<Guid> QueueAsync(Guid id, SstExamNoticeInput input, CancellationToken ct)
    {
        Require(manage: true);
        await LockAsync(ct);
        var schedule = Logistics(new(input.Time, input.Place));
        return (await QueueAsync(await ExamAsync(id, ct), input.Version, input.Operation, schedule, allowMissingContact: false, ct))!.Value;
    }

    internal async Task<Guid?> QueuePlannedAsync(Guid id, SstExamNoticeLogistics logistics, CancellationToken ct)
    {
        Require(manage: true);
        var exam = await ExamAsync(id, ct);
        return await QueueAsync(exam, exam.Version, Guid.NewGuid(), Logistics(logistics), allowMissingContact: true, ct);
    }

    internal static SstExamNoticeLogistics CheckSchedule(DateOnly day, SstExamNoticeLogistics input)
    {
        var logistics = Logistics(input);
        if (!Upcoming(day, logistics.Time!.Value)) throw new InvalidData("Informe uma data e hora futuras para a convocação.");
        return logistics;
    }

    private async Task<Guid?> QueueAsync(SstExam exam, int version, Guid operation, SstExamNoticeLogistics logistics,
        bool allowMissingContact, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw new InvalidData("Informe o identificador da solicitação de envio.");
        var prior = await Notices().AsNoTracking().SingleOrDefaultAsync(row => row.ExamId == exam.Id && row.OperationId == operation, ct);
        if (prior is not null)
        {
            if (prior.ExamVersion == version && prior.Time == logistics.Time && prior.Place == logistics.Place) return prior.Id;
            throw new ConcurrentEdit("Esta solicitação já foi usada com outros dados.");
        }
        if (exam.Version != version) throw new ConcurrentEdit();
        if (exam.Status != SstExams.Scheduled || !Upcoming(exam.Day, logistics.Time!.Value))
            throw new InvalidData("Escolha um exame agendado com data e hora futuras.");
        if (!await IsActiveAsync(exam, ct)) throw new InvalidData("O trabalhador ou o estabelecimento está inativo.");
        var contact = await Contacts().AsNoTracking().SingleOrDefaultAsync(row => row.WorkerId == exam.WorkerId && row.Enabled, ct);
        if (contact is null)
        {
            if (allowMissingContact) return null;
            throw new InvalidData("Cadastre o e-mail do trabalhador para enviar a convocação.");
        }

        var pending = await (from item in Notices().AsNoTracking()
                             join job in Jobs().AsNoTracking() on item.JobId equals job.Id
                             where item.ExamId == exam.Id && item.ExamVersion == version && item.ContactVersion == contact.Version
                                && job.Done == null && job.Failed == null
                             select item).SingleOrDefaultAsync(ct);
        if (pending is not null)
        {
            if (pending.Time == logistics.Time && pending.Place == logistics.Place) return pending.Id;
            throw new ConcurrentEdit("Já existe uma convocação na fila para este agendamento.");
        }

        var now = DateTimeOffset.UtcNow;
        var jobId = Guid.NewGuid();
        var notice = new SstExamNotice
        {
            CompanyId = Company, BranchId = Branch, ExamId = exam.Id, ActorId = access.User.Id, OperationId = operation,
            JobId = jobId, ExamVersion = version, ContactVersion = contact.Version, Day = exam.Day,
            Time = logistics.Time.Value, Place = logistics.Place!, Created = now
        };
        db.Jobs.Add(new QueuedJob
        {
            Id = jobId, CompanyId = Company, BranchId = Branch,
            Kind = JobKind, Payload = JsonSerializer.Serialize(new { noticeId = notice.Id }), Available = now
        });
        db.SstExamNotices.Add(notice);
        audit.Log(exam.Id, "sst.exame_convocacao_enfileirar");
        await db.SaveChangesAsync(ct);
        return notice.Id;
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<IdentityMessage, Guid, CancellationToken, Task> transport, CancellationToken ct)
    {
        if (product.Slug != "sst" || job.Kind != JobKind) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var notice = await db.SstExamNotices.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.CompanyId == job.CompanyId &&
            row.BranchId == job.BranchId && row.JobId == job.Id, ct) ?? throw new MissingRecord();
        if (notice.Sent.HasValue) return notice.Id;
        await audit.ResolveBranchAutomationAsync(notice.ActorId, job.CompanyId, job.BranchId, ct);
        var exam = await ExamAsync(notice.ExamId, ct);
        var contact = await Contacts().AsNoTracking().SingleOrDefaultAsync(row => row.WorkerId == exam.WorkerId
            && row.EstablishmentId == exam.EstablishmentId && row.Enabled && row.Version == notice.ContactVersion, ct);
        if (contact is null || exam.Version != notice.ExamVersion || exam.Day != notice.Day || exam.Status != SstExams.Scheduled
            || !Upcoming(notice.Day, notice.Time) || !await IsActiveAsync(exam, ct))
        {
            audit.Log(exam.Id, "sst.exame_convocacao_desatualizar");
            await db.SaveChangesAsync(ct);
            return null;
        }

        var when = $"{notice.Day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} às {notice.Time.ToString("HH:mm", CultureInfo.InvariantCulture)}";
        var message = new IdentityMessage(Unprotect(contact), "Comparecimento agendado",
            $"Seu comparecimento foi agendado para {when}, no horário de Brasília.\nLocal: {notice.Place}\nEm caso de dúvida, procure a equipe responsável pelo agendamento.");
        await transport(message, notice.Id, ct);
        notice.Sent = DateTimeOffset.UtcNow;
        exam.Status = SstExams.Invited;
        exam.ConvokedAt = notice.Sent;
        exam.Version++;
        audit.Log(exam.Id, "sst.exame_convocacao_enviar");
        await db.SaveChangesAsync(ct);
        return notice.Id;
    }

    private IQueryable<SstExamContact> Contacts() => db.SstExamContacts.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstExamNotice> Notices() => db.SstExamNotices.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<QueuedJob> Jobs() => db.Jobs.Where(row => row.CompanyId == Company && row.BranchId == Branch && row.Kind == JobKind);
    private async Task<SstExam> ExamAsync(Guid id, CancellationToken ct) =>
        await SstExams.VisibleRows(db, access).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private sealed record WorkerContactSource(Guid Establishment, string Name, bool Active);

    private async Task<WorkerContactSource> FindWorkerAsync(Guid id, CancellationToken ct) => await (
        from worker in db.SstWorkers.AsNoTracking() join person in db.Catalog.AsNoTracking() on worker.Id equals person.Id
        where worker.Id == id && worker.CompanyId == Company && worker.BranchId == Branch && person.CompanyId == Company && person.BranchId == Branch
        select new WorkerContactSource(worker.EstablishmentId, person.Name, person.Active)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private async Task<bool> IsActiveAsync(SstExam exam, CancellationToken ct) =>
        await db.Catalog.AsNoTracking().AnyAsync(row => row.Id == exam.WorkerId && row.CompanyId == Company && row.BranchId == Branch && row.Active, ct)
        && await db.SstEstablishments.AsNoTracking().AnyAsync(row => row.Id == exam.EstablishmentId && row.CompanyId == Company && row.BranchId == Branch && row.Active, ct)
        && (exam.OrderId == null || await db.Orders.AsNoTracking().AnyAsync(row => row.Id == exam.OrderId &&
            row.CompanyId == Company && row.BranchId == Branch && !row.Archived && row.Closed == null, ct));

    private void Require(bool manage = false)
    {
        if (product.Slug != "sst") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    internal static SstExamNoticeLogistics Logistics(SstExamNoticeLogistics input)
    {
        if (!input.Time.HasValue) throw new InvalidData("Informe o horário de comparecimento.");
        var place = CompanyService.Text(input.Place, "Local de comparecimento", 250);
        if (place.Any(char.IsControl)) throw new InvalidData("Informe o local de comparecimento em uma linha.");
        return new(new TimeOnly(input.Time.Value.Hour, input.Time.Value.Minute), place);
    }

    private static bool Upcoming(DateOnly day, TimeOnly time)
    {
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, LocalTime).DateTime;
        return day.ToDateTime(time) > now;
    }

    private IDataProtector Protector(SstExamContact row) =>
        protection.CreateProtector("Tonni.Sst.Convocacao.Email.v1").CreateProtector($"{row.CompanyId:D}/{row.BranchId:D}/{row.WorkerId:D}");
    internal string Unprotect(SstExamContact row) => Protector(row).Unprotect(row.ProtectedEmail);
}
