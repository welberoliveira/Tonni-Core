using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateFeedbackOutgoing(Guid Id, Guid Branch, bool WhatsApp, string Destination, string Subject, string Message);

public sealed partial class ClimateFeedback
{
    internal async Task QueueAsync(WorkOrder order, CancellationToken ct, DateTimeOffset? registered = null)
    {
        if (order.Closed is not { } ended) return;
        var policy = await SettingsAsync(order.CompanyId, order.BranchId, ct);
        if (policy is not { Enabled: true }) return;
        var client = await db.ClientUnits.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.Id == order.ClientUnitId)
            .Select(row => (Guid?)row.ClientId).SingleOrDefaultAsync(ct);
        if (client is not Guid clientId) return;

        var code = DocumentShareTokens.Create();
        var payload = JsonSerializer.Serialize(Codes.Protect(code));
        var due = (registered is { } registration && registration > ended ? registration : ended).AddHours(24);
        var email = NewJob(EmailJob);
        var whatsapp = policy.WhatsApp ? NewJob(WhatsAppJob) : null;
        var invitation = new ClimateFeedbackInvitation
        {
            CompanyId = order.CompanyId, BranchId = order.BranchId, ClientId = clientId, ClientUnitId = order.ClientUnitId,
            OrderId = order.Id, DueAt = due, ExpiresAt = due.AddDays(14), SecretHash = DocumentShareTokens.Hash(code),
            EmailJobId = email.Id, WhatsAppJobId = whatsapp?.Id, WhatsAppStatus = whatsapp is null ? null : "pendente"
        };
        db.ClimateFeedbackInvitations.Add(invitation);
        db.Jobs.Add(email);
        if (whatsapp is not null) db.Jobs.Add(whatsapp);

        QueuedJob NewJob(string kind) => new()
        {
            CompanyId = order.CompanyId, BranchId = order.BranchId, Kind = kind, Available = due, Payload = payload
        };
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, string? origin, bool development,
        Func<ClimateFeedbackOutgoing, CancellationToken, Task> send, CancellationToken ct)
    {
        EnsureProduct();
        if (job.Kind is not (EmailJob or WhatsAppJob)) throw new InvalidData("Canal de avaliação inválido.");
        var whatsapp = job.Kind == WhatsAppJob;
        var invitation = await db.ClimateFeedbackInvitations.IgnoreQueryFilters().SingleOrDefaultAsync(row =>
            row.CompanyId == job.CompanyId && row.BranchId == job.BranchId &&
            (whatsapp ? row.WhatsAppJobId == job.Id : row.EmailJobId == job.Id), ct) ?? throw new MissingRecord();
        var now = Now;
        if (invitation.DueAt > now || job.Available > now) return null;
        if ((whatsapp ? invitation.WhatsAppStatus : invitation.EmailStatus) != "pendente") return invitation.Id;

        var activeBranch = await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true);
        if (!activeBranch) return Finish("desativado");

        var settings = await SettingsAsync(job.CompanyId, job.BranchId, ct);
        if (settings is not { Enabled: true } || whatsapp && !settings.WhatsApp) return Finish("desativado");
        if (invitation.ExpiresAt <= now) return Finish("expirado");
        var unit = await db.ClientUnits.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == job.CompanyId
            && row.BranchId == job.BranchId && row.Id == invitation.ClientUnitId && row.ClientId == invitation.ClientId && row.Active, ct);
        if (unit is null) return Finish("sem_contato");
        var destination = await DestinationAsync(unit, whatsapp, ct);
        if (destination is null) return Finish("sem_contato");
        if (whatsapp ? channels.WhatsApp(job.BranchId) is null : !channels.Email)
            throw new InvalidOperationException("Canal de avaliação indisponível.");

        // A linha exclusiva do cliente serializa entregas nas diferentes filiais da empresa.
        await DbScope.LockClimateFeedbackWindowAsync(db, invitation.CompanyId, invitation.ClientId, ct);
        var window = await db.ClimateFeedbackWindows.IgnoreQueryFilters().SingleAsync(row =>
            row.CompanyId == invitation.CompanyId && row.ClientId == invitation.ClientId, ct);
        now = Now;
        if (invitation.ExpiresAt <= now) return Finish("expirado");
        if (window.InvitationId != invitation.Id && window.LastSentAt > now.AddDays(-7)) return Finish("limite_semanal");

        var company = await db.Companies.IgnoreQueryFilters().Where(row => row.Id == job.CompanyId)
            .Select(row => row.Name).SingleAsync(ct);
        var address = DocumentShareTokens.Origin(origin, development, "Climatização");
        var encrypted = JsonSerializer.Deserialize<string>(job.Payload) ?? throw new InvalidData("Convite indisponível.");
        var url = $"{address}/climatizacao{PublicPath}#acesso={Codes.Unprotect(encrypted)}";
        await send(new(job.Id, job.BranchId, whatsapp, destination, "Como foi o seu atendimento?",
            $"{company} quer saber como foi o seu atendimento. Registre sua avaliação por este link: {url}"), ct);
        var sentAt = Now;
        if (whatsapp) invitation.WhatsAppSentAt = sentAt;
        else invitation.EmailSentAt = sentAt;
        window.InvitationId = invitation.Id;
        window.LastSentAt = sentAt;
        return Finish("enviado");

        Guid? Finish(string status)
        {
            if (whatsapp) invitation.WhatsAppStatus = status;
            else invitation.EmailStatus = status;
            return status == "enviado" ? invitation.Id : null;
        }
    }

    private async Task<string?> DestinationAsync(ClientUnit unit, bool whatsapp, CancellationToken ct)
    {
        if (!whatsapp && DocumentShareTokens.IsEmail(unit.Email?.Trim())) return unit.Email!.Trim();
        var contacts = db.ClientContacts.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == unit.CompanyId
            && row.BranchId == unit.BranchId && row.ClientUnitId == unit.Id && row.Active);
        if (whatsapp) contacts = contacts.Where(row => row.PreferredChannel == ClientDirectory.WhatsApp);
        var addresses = await contacts.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => whatsapp ? row.Phone : row.Email).ToArrayAsync(ct);
        return whatsapp ? addresses.Select(ClientDirectory.WhatsAppPhone).FirstOrDefault(value => value is not null)
            : addresses.Select(value => value.Trim()).FirstOrDefault(DocumentShareTokens.IsEmail);
    }
}
