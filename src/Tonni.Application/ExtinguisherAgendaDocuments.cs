using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherAgendaRecipient(Guid Id, int Version, string Name, string Address);
public sealed record ExtinguisherAgendaDeliveryRow(Guid Id, DateTimeOffset Requested, DateTimeOffset? Sent, string Status);
public sealed record ExtinguisherAgendaReview(Guid Appointment, Guid Order, string Code, string Title, string Client, string Service,
    string Schedule, string Technician, int AppointmentVersion, int OrderVersion, int ClientVersion, int UnitVersion, string Message,
    bool MayEmail, IReadOnlyList<ExtinguisherAgendaRecipient> Email, IReadOnlyList<ExtinguisherAgendaRecipient> WhatsApp,
    IReadOnlyList<ExtinguisherAgendaDeliveryRow> Deliveries);
public sealed record ExtinguisherAgendaContactInput(Guid Operation, Guid Recipient, int RecipientVersion, int AppointmentVersion,
    int OrderVersion, int ClientVersion, int UnitVersion);
public sealed record ExtinguisherAgendaLink(string Url);
public sealed record ExtinguisherAgendaPdf(string Name, byte[] Content);
public sealed record WorkshopDocumentEmail(Guid Id, string Recipient, string Subject, string Message, string FileName, byte[] Content);

public sealed class ExtinguisherAgendaDocuments(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection)
{
    public const string JobKind = "oficina.agenda_enviar_os";
    public const string Suffix = "/documento";
    private readonly WorkshopClientChannels channels = new(db, access);
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    private IQueryable<ExtinguisherAgendaDelivery> Deliveries => db.ExtinguisherAgendaDeliveries.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    public static bool MayContact(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Clients);
    public static bool MayEmail(AllowedUnit unit) => unit.Administrator && MayContact(unit);

    public async Task<ExtinguisherAgendaReview> ReadAsync(Guid appointment, CancellationToken ct)
    {
        Require();
        var data = await SourceAsync(appointment, ct);
        var canContact = data.UnitActive && !data.Cancelled && MayContact(access.Unit);
        var canEmail = MayEmail(access.Unit);
        var (emails, phones) = canContact ? await channels.ListAsync(data.ClientUnit, canEmail, ct)
            : (Array.Empty<ExtinguisherAgendaRecipient>(), Array.Empty<ExtinguisherAgendaRecipient>());
        var history = canEmail ? await HistoryAsync(appointment, ct) : [];
        if (canContact || canEmail)
        {
            audit.Log(appointment, "oficina.agenda_os_consultar");
            await db.SaveChangesAsync(ct);
        }
        return new(data.Appointment, data.Order, data.Code, data.Title, data.Client, data.Service, Schedule(data), data.Technician ?? "A definir",
            data.AppointmentVersion, data.OrderVersion, data.ClientVersion, data.UnitVersion, Message(data), canEmail, emails, phones, history);
    }

    public async Task<ExtinguisherAgendaPdf> PdfAsync(Guid appointment, CancellationToken ct)
    {
        Require();
        var data = await SourceAsync(appointment, ct);
        var pdf = await RenderAsync(data, ct);
        audit.Log(appointment, "oficina.agenda_os_exportar");
        await db.SaveChangesAsync(ct);
        return pdf;
    }

    public async Task<Guid> QueueEmailAsync(Guid appointment, ExtinguisherAgendaContactInput input, CancellationToken ct)
    {
        RequireContact(email: true);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio.");
        await RequireActiveBranchAsync(shared: false, ct);
        await channels.RevalidatePermissionAsync(email: true, ct);
        var data = await SourceAsync(appointment, ct);
        var prior = await Deliveries.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (prior is not null)
        {
            if (prior.AppointmentId != appointment || prior.ActorId != access.User.Id || prior.RecipientId != input.Recipient
                || prior.RecipientVersion != input.RecipientVersion || prior.AppointmentVersion != input.AppointmentVersion
                || prior.OrderVersion != input.OrderVersion || prior.ClientVersion != input.ClientVersion || prior.UnitVersion != input.UnitVersion)
                throw new ConcurrentEdit("Este envio já foi usado com outros dados.");
            return prior.Id;
        }
        VerifySource(data, input);
        var recipient = await channels.ResolveAsync(data.ClientUnit, input.Recipient, input.RecipientVersion, email: true, ct);
        if (await (from row in Deliveries.AsNoTracking()
                   join job in db.Jobs.AsNoTracking() on row.JobId equals job.Id
                   where row.AppointmentId == appointment && row.AppointmentVersion == input.AppointmentVersion
                       && row.OrderVersion == input.OrderVersion && row.UnitVersion == input.UnitVersion && row.ClientVersion == input.ClientVersion
                       && row.RecipientId == input.Recipient && row.RecipientVersion == input.RecipientVersion
                       && job.Done == null && job.Failed == null
                   select row.Id).AnyAsync(ct))
            throw new ConcurrentEdit("Já existe um envio na fila para este destinatário.");

        var jobId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var pdf = await RenderAsync(data, ct);
        var delivery = new ExtinguisherAgendaDelivery { Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId,
            OrderId = data.Order, AppointmentId = appointment, JobId = jobId, ActorId = access.User.Id, RecipientId = input.Recipient,
            RecipientVersion = input.RecipientVersion, AppointmentVersion = input.AppointmentVersion, OrderVersion = input.OrderVersion,
            ClientVersion = input.ClientVersion, UnitVersion = input.UnitVersion, Requested = now, Pdf = pdf.Content };
        delivery.ProtectedRecipient = Protector(delivery).Protect(recipient);
        db.Jobs.Add(new QueuedJob { Id = jobId, CompanyId = access.CompanyId, BranchId = access.BranchId, Kind = JobKind, Available = now });
        db.ExtinguisherAgendaDeliveries.Add(delivery);
        audit.Log(appointment, "oficina.agenda_os_enfileirar");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit(); }
        return delivery.Id;
    }

    public async Task<ExtinguisherAgendaLink> WhatsAppAsync(Guid appointment, ExtinguisherAgendaContactInput input, CancellationToken ct)
    {
        RequireContact(email: false);
        await RequireActiveBranchAsync(shared: true, ct);
        await channels.RevalidatePermissionAsync(email: false, ct);
        var data = await SourceAsync(appointment, ct);
        VerifySource(data, input);
        var number = await channels.ResolveAsync(data.ClientUnit, input.Recipient, input.RecipientVersion, email: false, ct);
        audit.Log(appointment, "oficina.agenda_whatsapp_link");
        await db.SaveChangesAsync(ct);
        return new($"https://wa.me/{number}?text={Uri.EscapeDataString(Message(data))}");
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<WorkshopDocumentEmail, CancellationToken, Task> send, CancellationToken ct)
    {
        EnsureProduct();
        if (job.Kind != JobKind) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var row = await db.ExtinguisherAgendaDeliveries.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.CompanyId == job.CompanyId
            && item.BranchId == job.BranchId && item.JobId == job.Id, ct) ?? throw new MissingRecord();
        if (row.Sent.HasValue) return row.Id;
        await audit.ResolveBranchAutomationAsync(row.ActorId, job.CompanyId, job.BranchId, ct);
        RequireContact(email: true);
        var source = await Sources(row.AppointmentId, row.OrderId).SingleOrDefaultAsync(ct);
        if (source is null || source.Cancelled || !source.UnitActive || source.AppointmentVersion != row.AppointmentVersion
            || source.OrderVersion != row.OrderVersion || source.ClientVersion != row.ClientVersion || source.UnitVersion != row.UnitVersion)
            return await OutdatedAsync(row.AppointmentId, ct);
        var contact = await channels.EmailAsync(source.ClientUnit, row.RecipientId, ct);
        if (contact is null || contact.Version != row.RecipientVersion || !string.Equals(contact.Address, Protector(row).Unprotect(row.ProtectedRecipient), StringComparison.Ordinal))
            return await OutdatedAsync(row.AppointmentId, ct);

        await send(new(row.Id, contact.Address, $"Ordem de serviço {source.Code}", "Segue a ordem de serviço do compromisso agendado.",
            FileName(source), row.Pdf), ct);
        row.Sent = DateTimeOffset.UtcNow;
        audit.Log(row.AppointmentId, "oficina.agenda_os_enviar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    private async Task<Guid?> OutdatedAsync(Guid appointment, CancellationToken ct)
    {
        audit.Log(appointment, "oficina.agenda_os_desatualizar");
        await db.SaveChangesAsync(ct);
        return null;
    }

    private async Task<ExtinguisherAgendaDeliveryRow[]> HistoryAsync(Guid appointment, CancellationToken ct)
    {
        var rows = await (from row in Deliveries.AsNoTracking()
                          join job in db.Jobs.AsNoTracking() on row.JobId equals job.Id
                          where row.AppointmentId == appointment
                          orderby row.Requested descending, row.Id descending
                          select new { row.Id, row.Requested, row.Sent, job.Done, job.Failed, job.Attempts }).Take(30).ToArrayAsync(ct);
        return rows.Select(row => new ExtinguisherAgendaDeliveryRow(row.Id, row.Requested, row.Sent,
            row.Sent.HasValue ? "Enviado" : row.Failed.HasValue ? "Falha de envio" : row.Done.HasValue ? "Desatualizado"
                : row.Attempts > 0 ? "Aguardando nova tentativa" : "Na fila")).ToArray();
    }

    private async Task RequireActiveBranchAsync(bool shared, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared)) throw new MissingRecord();
    }

    private IQueryable<AgendaSource> Sources(Guid appointment, Guid? expectedOrder = null)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        var administrator = access.Unit.Administrator;
        var actor = access.User.Id;
        return from agenda in db.ExtinguisherAppointments.AsNoTracking()
               join order in db.Orders.AsNoTracking() on new { agenda.CompanyId, agenda.BranchId, Id = agenda.OrderId }
                   equals new { order.CompanyId, order.BranchId, Id = (Guid?)order.Id }
               join unit in db.ClientUnits.AsNoTracking() on new { order.CompanyId, order.BranchId, Id = order.ClientUnitId }
                   equals new { unit.CompanyId, unit.BranchId, unit.Id }
               join client in db.Clients.AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId } equals new { client.CompanyId, client.Id }
               where agenda.CompanyId == company && agenda.BranchId == branch && agenda.Id == appointment && agenda.ClientUnitId == unit.Id
                   && !order.Archived && (!expectedOrder.HasValue || order.Id == expectedOrder)
                   && (administrator || order.AssignedId == actor)
               let address = db.ExtinguisherOrderOpenings.AsNoTracking().Where(opening => opening.CompanyId == order.CompanyId
                   && opening.BranchId == order.BranchId && opening.OrderId == order.Id && opening.ClientUnitId == unit.Id)
                   .Select(opening => opening.Address).FirstOrDefault() ?? unit.Address
               select new AgendaSource(agenda.Id, order.Id, order.SequenceNumber, order.Title, unit.Id, client.Name, address,
                   agenda.Kind, agenda.Day, agenda.StartMinute, agenda.Duration, agenda.Version, order.Version, client.Version, unit.Version,
                   agenda.Cancelled != null, unit.Active,
                   db.Accounts.Where(account => account.Id == agenda.TechnicianId).Select(account => account.Name).FirstOrDefault());
    }

    private async Task<AgendaSource> SourceAsync(Guid appointment, CancellationToken ct) =>
        await Sources(appointment).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private static void VerifySource(AgendaSource source, ExtinguisherAgendaContactInput input)
    {
        if (source.Cancelled || !source.UnitActive) throw new InvalidData("O compromisso e o cadastro do cliente precisam estar ativos.");
        if (source.AppointmentVersion != input.AppointmentVersion || source.OrderVersion != input.OrderVersion
            || source.ClientVersion != input.ClientVersion || source.UnitVersion != input.UnitVersion)
            throw new ConcurrentEdit("A ordem, a agenda ou o cadastro do cliente mudou. Confira a versão atual.");
    }

    private void Require()
    {
        EnsureProduct();
        access.Require(Permission.Operations);
    }

    private void RequireContact(bool email)
    {
        Require();
        access.RequireClients(product.Slug);
        if (email) access.RequireAdmin();
    }

    private void EnsureProduct()
    {
        if (product.Slug != "extintores") throw new MissingRecord();
    }

    private IDataProtector Protector(ExtinguisherAgendaDelivery row) => protection.CreateProtector("Tonni.Extintores.Agenda.Email.v1",
        row.CompanyId.ToString("D"), row.BranchId.ToString("D"), row.Id.ToString("D"));

    private static string Schedule(AgendaSource data) => data.Day.ToString("dd/MM/yyyy", Portuguese)
        + (data.Minute is int minute ? $" às {new TimeOnly(minute / 60, minute % 60):HH\\:mm}" : " · horário a combinar");

    private string Message(AgendaSource source) => $"Olá! A ordem {source.Code} de {access.Unit.Company}, filial {access.Unit.Branch}, tem {source.Service.ToLower(Portuguese)} em {Schedule(source)}. Responda para confirmar ou ajustar o agendamento.";

    private static string FileName(AgendaSource source) => $"{source.Code}-os-agenda.pdf";

    private async Task<ExtinguisherAgendaPdf> RenderAsync(AgendaSource source, CancellationToken ct)
    {
        var lines = new List<string>
        {
            $"{access.Unit.Company} · {access.Unit.Branch}", $"{source.Code} · {source.Title}",
            "Cliente: " + source.Client, "Endereço de atendimento: " + source.Address,
            "Serviço: " + source.Service, "Compromisso: " + Schedule(source), "Técnico: " + (source.Technician ?? "A definir"),
            "Situação do compromisso: " + (source.Cancelled ? "Cancelado" : "Confirmado na agenda")
        };
        if (source.Duration is int minutes) lines.Add($"Duração prevista: {minutes} min");
        var brand = await WorkshopCompanyAccount.DocumentBrandAsync(db, access.CompanyId, access.Unit.Company, ct);
        return new(FileName(source), PdfReport.Create("Ordem de serviço · Agenda de Extintores", lines, brand: brand));
    }

    private sealed record AgendaSource(Guid Appointment, Guid Order, ushort Number, string Title, Guid ClientUnit, string Client, string Address,
        string Service, DateOnly Day, int? Minute, int? Duration, int AppointmentVersion, int OrderVersion, int ClientVersion, int UnitVersion,
        bool Cancelled, bool UnitActive, string? Technician)
    {
        public string Code => RecordCode.Format(Number, RecordCode.OrderPrefix);
    }
}
