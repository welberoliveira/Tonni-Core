using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstExamNotices
{
    public const string EmployerJobKind = "sst.pcmso_avisar_empregador";

    internal string ProtectEmployerAddress(Guid site, string email) => EmployerProtector(site).Protect(email);

    internal string? EmployerAddress(SstPcmsoNoticeSetting? settings) => settings?.ProtectedEmployerEmail is string token
        ? EmployerProtector(settings.EstablishmentId).Unprotect(token) : null;

    internal static string ValidEmployerAddress(string? input)
    {
        var email = CompanyService.Text(input, "E-mail do empregador", 254);
        if (!MailAddress.TryCreate(email, out var address) || !string.Equals(address.Address, email, StringComparison.Ordinal))
            throw new InvalidData("Informe o endereço de e-mail autorizado pelo empregador.");
        return email;
    }

    internal void QueueEmployer(Guid site, SstPcmsoNoticeInput settings, DateOnly day, SstExamNoticeLogistics logistics, IReadOnlyList<Guid> exams)
    {
        Require(manage: true);
        var now = DateTimeOffset.UtcNow;
        var notice = new SstPcmsoEmployerNotice
        {
            CompanyId = Company, BranchId = Branch, EstablishmentId = site, ActorId = access.User.Id, SettingsVersion = settings.Version,
            Exams = JsonSerializer.Serialize(exams), Day = day, Time = logistics.Time!.Value, Place = logistics.Place!, Created = now
        };
        db.Jobs.Add(new QueuedJob
        {
            Id = notice.JobId, CompanyId = Company, BranchId = Branch, Kind = EmployerJobKind,
            Payload = JsonSerializer.Serialize(new { noticeId = notice.Id }), Available = now
        });
        db.SstPcmsoEmployerNotices.Add(notice);
        audit.Log(notice.Id, "sst.pcmso_empregador_enfileirar");
    }

    public async Task<Guid?> DeliverEmployerAsync(QueuedJob job, Func<IdentityMessage, Guid, CancellationToken, Task> transport, CancellationToken ct)
    {
        if (product.Slug != "sst" || job.Kind != EmployerJobKind) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var notice = await db.SstPcmsoEmployerNotices.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.CompanyId == job.CompanyId &&
            row.BranchId == job.BranchId && row.JobId == job.Id, ct) ?? throw new MissingRecord();
        if (notice.Sent.HasValue) return notice.Id;
        await audit.ResolveBranchAutomationAsync(notice.ActorId, job.CompanyId, job.BranchId, ct);
        var settings = await db.SstPcmsoNoticeSettings.AsNoTracking().SingleOrDefaultAsync(row =>
            row.EstablishmentId == notice.EstablishmentId && row.NotifyEmployer && row.Version == notice.SettingsVersion, ct);
        var site = await (from location in db.SstEstablishments.AsNoTracking()
                          join unit in db.ClientUnits.AsNoTracking() on location.ClientUnitId equals unit.Id
                          where location.Id == notice.EstablishmentId && location.Active && unit.Active
                          select location.Name).SingleOrDefaultAsync(ct);
        var email = EmployerAddress(settings);
        if (email is null || site is null || !Upcoming(notice.Day, notice.Time))
        {
            await MarkEmployerObsoleteAsync(notice.Id, ct);
            return null;
        }

        var ids = JsonSerializer.Deserialize<Guid[]>(notice.Exams) ?? [];
        var count = await (from exam in db.SstExams.AsNoTracking()
                           join worker in db.Catalog.AsNoTracking() on exam.WorkerId equals worker.Id
                           where ids.Contains(exam.Id) && exam.EstablishmentId == notice.EstablishmentId && exam.Day == notice.Day
                               && (exam.Status == SstExams.Scheduled || exam.Status == SstExams.Invited) && worker.Active
                           select exam.Id).CountAsync(ct);
        if (count == 0)
        {
            await MarkEmployerObsoleteAsync(notice.Id, ct);
            return null;
        }

        var day = notice.Day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var time = notice.Time.ToString("HH:mm", CultureInfo.InvariantCulture);
        var message = new IdentityMessage(email, "Agendamentos do PCMSO",
            $"Estabelecimento: {site}\nComparecimento: {day} às {time}, no horário de Brasília.\nLocal: {notice.Place}\nAgendamentos ativos: {count}.\nEm caso de dúvida, procure a equipe responsável pelo agendamento.");
        await transport(message, notice.Id, ct);
        notice.Sent = DateTimeOffset.UtcNow;
        audit.Log(notice.Id, "sst.pcmso_empregador_enviar");
        await db.SaveChangesAsync(ct);
        return notice.Id;
    }

    private Task MarkEmployerObsoleteAsync(Guid id, CancellationToken ct)
    {
        audit.Log(id, "sst.pcmso_empregador_desatualizar");
        return db.SaveChangesAsync(ct);
    }

    private IDataProtector EmployerProtector(Guid site) =>
        protection.CreateProtector("Tonni.Sst.Convocacao.Empregador.v1", $"{Company:D}/{Branch:D}/{site:D}");
}
