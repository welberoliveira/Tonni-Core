using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCertificateDeliveryInput(Guid Operation, int Version, Guid? Recipient, int RecipientVersion, string? Channel = null);
public sealed record WorkshopCertificateRecipient(Guid Id, string Name, string Email, int Version);
public sealed record WorkshopCertificatePhoneRecipient(Guid Id, string Name, string Phone, int Version);
public sealed record WorkshopCertificateDeliveryRow(Guid Id, string Recipient, DateTimeOffset Requested, DateTimeOffset? Sent, string Status, string Channel);
public sealed record WorkshopCertificateDeliveryPanel(IReadOnlyList<WorkshopCertificateRecipient> Recipients, IReadOnlyList<WorkshopCertificateDeliveryRow> History,
    bool WhatsAppEnabled, IReadOnlyList<WorkshopCertificatePhoneRecipient> WhatsAppRecipients);
public sealed record WorkshopCertificateOutgoing(Guid Dispatch, Guid Branch, string Channel, string Recipient, string Subject, string Message);

public sealed partial class WorkshopCertificateLinks
{
    public const string DeliveryJob = "oficina.certificado_enviar";
    public const string Email = "E-mail";
    public const string WhatsApp = "WhatsApp";
    public static bool CanSend(AllowedUnit unit) => CanManage(unit) && unit.Can(Permission.Clients);
    private bool WhatsAppEnabled => whatsapp?.Enabled(Branch) == true;
    private IQueryable<WorkshopCertificateDelivery> Deliveries => db.WorkshopCertificateDeliveries.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<QueuedJob> DeliveryJobs => db.Jobs.Where(row => row.CompanyId == Company && row.BranchId == Branch && row.Kind == DeliveryJob);

    public async Task<WorkshopCertificateDeliveryPanel> DeliveriesAsync(Guid id, CancellationToken ct)
    {
        RequireDelivery();
        var link = await ReadAsync(id, ct);
        var recent = await (from delivery in Deliveries.AsNoTracking()
                            join job in DeliveryJobs.AsNoTracking() on delivery.JobId equals job.Id
                            where delivery.LinkId == id
                            orderby delivery.Requested descending, delivery.Id descending
                            select new { Delivery = delivery, job.Done, job.Failed, job.Attempts }).Take(30).ToArrayAsync(ct);
        var history = recent.Select(item => new WorkshopCertificateDeliveryRow(item.Delivery.Id, MaskedRecipient(item.Delivery),
            item.Delivery.Requested, item.Delivery.Sent, item.Delivery.Sent.HasValue ? "Enviado" : item.Failed.HasValue ? "Falha de envio" :
            item.Done.HasValue ? "Desatualizado" : item.Attempts > 0 ? "Aguardando nova tentativa" : "Na fila", item.Delivery.Channel)).ToArray();
        var enabled = WhatsAppEnabled;
        var (emails, phones) = link.Status == Active ? await RecipientsAsync(link.Source.ClientUnit, enabled, ct)
            : (Array.Empty<WorkshopCertificateRecipient>(), Array.Empty<WorkshopCertificatePhoneRecipient>());
        audit.Log(id, "oficina.certificado_envio_consultar");
        await db.SaveChangesAsync(ct);
        return new(emails, history, enabled, phones);
    }

    public async Task<Guid> QueueDeliveryAsync(Guid id, WorkshopCertificateDeliveryInput input, CancellationToken ct)
    {
        RequireDelivery();
        var channel = DeliveryChannel(input.Channel);
        if (input.Operation == Guid.Empty || input.Recipient is not Guid recipientId || input.RecipientVersion < 1)
            throw new InvalidData("Selecione um destinatário cadastrado e identifique a solicitação.");
        await LockAsync(ct);
        var prior = await Deliveries.AsNoTracking().SingleOrDefaultAsync(row => row.LinkId == id && row.OperationId == input.Operation, ct);
        if (prior is not null)
        {
            if (prior.LinkVersion != input.Version || prior.RecipientId != recipientId || prior.RecipientVersion != input.RecipientVersion || prior.Channel != channel)
                throw new ConcurrentEdit("Esta solicitação de envio já foi usada com outros dados.");
            return prior.Id;
        }
        var link = await FindAsync(id, input.Version, ct);
        if (link.RevokedAt.HasValue || link.ExpiresOn < Today) throw new InvalidData("Gere um acesso válido antes de enviar.");
        if (channel == WhatsApp && !WhatsAppEnabled) throw new InvalidData("O WhatsApp precisa estar habilitado para esta filial.");
        var source = await FindSourceAsync(link.DocumentId, ct);
        var recipient = await RecipientAsync(source.ClientUnit, recipientId, channel, ct)
            ?? throw new InvalidData("Selecione um contato ativo do cliente com dados para o canal escolhido.");
        if (recipient.Version != input.RecipientVersion) throw new ConcurrentEdit("O contato foi atualizado. Selecione o destinatário novamente.");
        var pending = await (from delivery in Deliveries.AsNoTracking()
                             join job in DeliveryJobs.AsNoTracking() on delivery.JobId equals job.Id
                             where delivery.LinkId == id && delivery.RecipientId == recipientId && delivery.RecipientVersion == recipient.Version
                                 && delivery.LinkHash == link.SecretHash && delivery.Channel == channel && job.Done == null && job.Failed == null
                             select delivery.Id).AnyAsync(ct);
        if (pending) throw new ConcurrentEdit("Já existe um envio na fila para este destinatário.");

        var now = DateTimeOffset.UtcNow;
        var jobId = Guid.NewGuid();
        var row = new WorkshopCertificateDelivery
        {
            CompanyId = Company, BranchId = Branch, LinkId = link.Id, JobId = jobId, ActorId = access.User.Id,
            OperationId = input.Operation, RecipientId = recipientId, RecipientVersion = recipient.Version,
            LinkHash = link.SecretHash, LinkVersion = link.Version, Requested = now, Channel = channel
        };
        var destination = DeliveryProtector(row).Protect(recipient.Address);
        if (channel == Email) row.ProtectedEmail = destination;
        else row.ProtectedPhone = destination;
        db.Jobs.Add(new QueuedJob { Id = jobId, CompanyId = Company, BranchId = Branch, Kind = DeliveryJob, Available = now });
        db.WorkshopCertificateDeliveries.Add(row);
        audit.Log(link.Id, "oficina.certificado_envio_enfileirar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, string? configuredOrigin, bool development,
        Func<WorkshopCertificateOutgoing, CancellationToken, Task> transport, CancellationToken ct)
    {
        EnsureProduct();
        if (job.Kind != DeliveryJob) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var delivery = await db.WorkshopCertificateDeliveries.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.JobId == job.Id &&
            row.CompanyId == job.CompanyId && row.BranchId == job.BranchId, ct) ?? throw new MissingRecord();
        if (delivery.Sent.HasValue) return delivery.Id;
        await audit.ResolveBranchAutomationAsync(delivery.ActorId, job.CompanyId, job.BranchId, ct);
        RequireDelivery();
        var channel = DeliveryChannel(delivery.Channel);
        if (channel == WhatsApp && !WhatsAppEnabled) throw new AccessDenied();
        var link = await Links.AsNoTracking().SingleOrDefaultAsync(row => row.Id == delivery.LinkId, ct) ?? throw new MissingRecord();
        if (link.RevokedAt.HasValue || link.ExpiresOn < Today || link.SecretHash != delivery.LinkHash)
            return await OutdatedAsync(delivery, ct);
        var source = await Sources(Company, Branch).SingleOrDefaultAsync(row => row.Id == link.DocumentId && row.Available, ct);
        var recipient = source is null ? null : await RecipientAsync(source.ClientUnit, delivery.RecipientId, channel, ct);
        if (source is null || recipient is null || recipient.Version != delivery.RecipientVersion ||
            recipient.Address != UnprotectRecipient(delivery))
            return await OutdatedAsync(delivery, ct);

        var origin = ValidateDeliveryOrigin(configuredOrigin, development);
        var address = PublicAddress(origin, product, Protector(link).Unprotect(link.ProtectedSecret));
        var expiry = link.ExpiresOn.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var message = new WorkshopCertificateOutgoing(delivery.Id, Branch, channel, recipient.Address, "Documento de manutenção disponível",
            $"{source.Label} · {source.OrderCode}\n\nO documento está disponível até {expiry}, no horário de Brasília.\n{address}\n\nEm caso de dúvida, procure a empresa que emitiu o documento.");
        await transport(message, ct);
        delivery.Sent = DateTimeOffset.UtcNow;
        audit.Log(link.Id, "oficina.certificado_envio_enviar");
        await db.SaveChangesAsync(ct);
        return delivery.Id;
    }

    private async Task<Guid?> OutdatedAsync(WorkshopCertificateDelivery delivery, CancellationToken ct)
    {
        audit.Log(delivery.LinkId, "oficina.certificado_envio_desatualizar");
        await db.SaveChangesAsync(ct);
        return null;
    }

    private IQueryable<ClientUnit> ActiveUnit(Guid client) => db.ClientUnits.AsNoTracking().Where(row => row.Id == client &&
        row.CompanyId == Company && row.BranchId == Branch && row.Active);
    private IQueryable<ClientContact> ActiveContacts(Guid client) => db.ClientContacts.AsNoTracking().Where(row => row.ClientUnitId == client &&
        row.CompanyId == Company && row.BranchId == Branch && row.Active);

    private async Task<(WorkshopCertificateRecipient[] Emails, WorkshopCertificatePhoneRecipient[] Phones)> RecipientsAsync(Guid client,
        bool includePhones, CancellationToken ct)
    {
        var emails = new List<WorkshopCertificateRecipient>();
        var primary = await RecipientAsync(client, Guid.Empty, Email, ct);
        if (primary is not null) emails.Add(new(Guid.Empty, "E-mail principal", primary.Address, primary.Version));
        var contacts = await ActiveContacts(client).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Name, row.Email, row.Phone, row.Version }).ToArrayAsync(ct);
        emails.AddRange(contacts.Where(row => ValidEmail(row.Email)).Select(row => new WorkshopCertificateRecipient(row.Id, row.Name, row.Email, row.Version)));
        var phones = includePhones ? contacts.Select(row => new { Contact = row, Phone = WhatsAppWebhook.BrazilianPhone(row.Phone) })
            .Where(row => row.Phone is not null).DistinctBy(row => row.Phone)
            .Select(row => new WorkshopCertificatePhoneRecipient(row.Contact.Id, row.Contact.Name, row.Phone!, row.Contact.Version)).ToArray() : [];
        return (emails.DistinctBy(row => row.Email, StringComparer.OrdinalIgnoreCase).ToArray(), phones);
    }

    private sealed record DeliveryRecipient(string Address, int Version);

    private async Task<DeliveryRecipient?> RecipientAsync(Guid client, Guid id, string channel, CancellationToken ct)
    {
        if (id == Guid.Empty && channel == WhatsApp) return null;
        var contact = id == Guid.Empty
            ? await ActiveUnit(client).Select(row => new DeliveryRecipient(row.Email, row.Version)).SingleOrDefaultAsync(ct)
            : await ActiveContacts(client).Where(row => row.Id == id)
                .Select(row => new DeliveryRecipient(channel == Email ? row.Email : row.Phone, row.Version)).SingleOrDefaultAsync(ct);
        if (contact is null) return null;
        if (channel == Email) return ValidEmail(contact.Address) ? contact : null;
        var phone = WhatsAppWebhook.BrazilianPhone(contact.Address);
        return phone is null ? null : contact with { Address = phone };
    }

    private static bool ValidEmail(string value) => value.Length is > 0 and <= 254 &&
        System.Net.Mail.MailAddress.TryCreate(value, out var address) && value == address.Address;

    private void RequireDelivery()
    {
        Require();
        access.Require(Permission.Clients);
    }

    private string MaskedRecipient(WorkshopCertificateDelivery row)
    {
        try
        {
            var address = UnprotectRecipient(row);
            return row.Channel == WhatsApp ? "••• " + address[^4..] : address[..1] + "•••" + address[address.LastIndexOf('@')..];
        }
        catch (CryptographicException) { return "Endereço protegido"; }
    }

    private string UnprotectRecipient(WorkshopCertificateDelivery row) => DeliveryProtector(row)
        .Unprotect(row.Channel == WhatsApp ? row.ProtectedPhone : row.ProtectedEmail);

    private IDataProtector DeliveryProtector(WorkshopCertificateDelivery row)
    {
        var protector = protection.CreateProtector("Tonni.Extintores.Certificado.Envio.v1")
            .CreateProtector($"{row.CompanyId:D}/{row.BranchId:D}/{row.Id:D}");
        return row.Channel == WhatsApp ? protector.CreateProtector(WhatsApp) : protector;
    }

    private static string DeliveryChannel(string? channel) => channel switch
    {
        null or "" or Email => Email,
        WhatsApp => WhatsApp,
        _ => throw new InvalidData("Selecione um canal de envio válido.")
    };

    private static string ValidateDeliveryOrigin(string? value, bool development)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address) ||
            !(address.Scheme == Uri.UriSchemeHttps || development && address.Scheme == Uri.UriSchemeHttp && address.IsLoopback) ||
            address.UserInfo.Length != 0 || address.AbsolutePath != "/" || address.Query.Length != 0 || address.Fragment.Length != 0)
            throw new InvalidOperationException("Configure o endereço público de Extintores no worker.");
        return address.GetLeftPart(UriPartial.Authority);
    }
}
