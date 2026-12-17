using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityReportDeliveryInput(Guid Operation, string? Channel, Guid? Recipient, int RecipientVersion,
    string? ReceivedBy, string? Confirmation = null);
public sealed record SecurityReportContact(Guid Id, string Name, string Address, int Version);
public sealed record SecurityReportDeliveryPreview(string Order, string Report, string Channel, string Recipient, string Confirmation);
public sealed record SecurityReportDeliveryLine(Guid Id, string Channel, string Recipient, string Author, DateTimeOffset Requested,
    DateTimeOffset? Sent, DateTimeOffset? Expires, string Status, bool Automatic, bool MayRevoke);
public sealed record SecurityReportDeliveryPanel(string Order, string Report, DateTimeOffset Issued, bool MayRecord, bool MaySend,
    IReadOnlyList<SecurityReportContact> Contacts, IReadOnlyList<SecurityReportDeliveryLine> History, bool More);
public sealed record SecurityReportDeliveryPolicy(bool Automatic, int Version);
public sealed record SecurityReportPublic(string Name, string Order, DateTimeOffset Expires);
public sealed record SecurityReportEmail(Guid Id, string Recipient, string Subject, string Body);

public sealed class SecurityReportDeliveries(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection)
{
    public const string Kind = "relatorio-visita";
    public const string JobKind = "seguranca.relatorio_enviar";
    public const string SettingsPath = "/configuracao/entrega-relatorio";
    public const string PublicPath = "/receber-relatorio";
    public const string Email = "E-mail";
    public const string InPerson = "Presencial";
    private const int PageSize = 25;
    private const int ValidDays = 7;
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static bool CanSend(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Clients);

    private IQueryable<SecurityReportDelivery> Deliveries => db.SecurityReportDeliveries.Where(item =>
        item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);

    public async Task<SecurityReportDeliveryPolicy> SettingsAsync(CancellationToken ct)
    {
        RequireSender();
        var current = await SettingsRow().AsNoTracking().SingleOrDefaultAsync(ct);
        return new(current?.Automatic ?? false, current?.Version ?? 0);
    }

    public async Task ChangeSettingsAsync(SecurityReportDeliveryPolicy settings, CancellationToken ct)
    {
        RequireSender();
        await LockAsync(ct);
        var row = await SettingsRow().SingleOrDefaultAsync(ct);
        if ((row?.Version ?? 0) != settings.Version) throw new ConcurrentEdit("A configuração de envio mudou. Confira a revisão atual.");
        if (row is null && !settings.Automatic || row is not null && row.Automatic == settings.Automatic && row.OwnerId == access.User.Id) return;
        if (row is null)
        {
            row = new() { CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.SecurityReportDeliveryPolicies.Add(row);
        }
        else row.Version++;
        row.Automatic = settings.Automatic;
        row.OwnerId = access.User.Id;
        await LogAsync(access.BranchId, settings.Automatic ? "seguranca.relatorio_envio_automatico_ativar" : "seguranca.relatorio_envio_automatico_desativar", ct);
    }

    public async Task<SecurityReportDeliveryPanel> PanelAsync(Guid order, Guid document, int page, CancellationToken ct)
    {
        var source = await VisibleSourceAsync(order, document, ct);
        var maySend = source.Available && CanSend(access.Unit);
        var rows = await (from item in Deliveries.AsNoTracking()
                          where item.OrderId == order && item.DocumentId == document
                          join actor in db.Accounts.IgnoreQueryFilters().AsNoTracking() on item.ActorId equals actor.Id
                          join task in db.Jobs.AsNoTracking() on item.JobId equals (Guid?)task.Id into jobs
                          from job in jobs.DefaultIfEmpty()
                          orderby item.Requested descending, item.Id descending
                          select new { Row = item, Author = actor.Name, Done = (DateTimeOffset?)job.Done, Failed = (DateTimeOffset?)job.Failed,
                              Attempts = (int?)job.Attempts })
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var history = rows.Take(PageSize).Select(entry =>
        {
            var item = entry.Row;
            var status = Status(item, now, entry.Done, entry.Failed, entry.Attempts);
            return new SecurityReportDeliveryLine(item.Id, item.Channel, RecipientLabel(item), entry.Author, item.Requested,
                item.Sent, item.Expires, status, item.SettingsVersion.HasValue,
                CanSend(access.Unit) && item.Channel == Email && (status is "Na fila" or "Enviado" or "Aguardando nova tentativa"));
        }).ToArray();
        var contacts = maySend ? await ContactsAsync(source, ct) : [];
        await LogAsync(document, "seguranca.relatorio_entrega_consultar", ct);
        return new(source.Code, source.Name, source.Issued, source.Available, maySend, contacts, history, rows.Length > PageSize);
    }

    public async Task<SecurityReportDeliveryPreview> PreviewAsync(Guid order, Guid document, SecurityReportDeliveryInput input, CancellationToken ct)
    {
        var source = await VisibleSourceAsync(order, document, ct);
        var candidate = await PrepareAsync(source, input, ct);
        return new(source.Code, source.Name, candidate.Channel, candidate.Address, candidate.Stamp);
    }

    public async Task<Guid> ConfirmAsync(Guid order, Guid document, SecurityReportDeliveryInput input, CancellationToken ct)
    {
        RequireOperations();
        await LockAsync(ct);
        var source = await VisibleSourceAsync(order, document, ct);
        var repeat = await Deliveries.AsNoTracking().SingleOrDefaultAsync(item => item.OperationId == input.Operation, ct);
        if (repeat is not null)
        {
            if (repeat.Channel == Email) RequireSender();
            if (repeat.OrderId != order || repeat.DocumentId != document || repeat.ActorId != access.User.Id || repeat.Channel != input.Channel
                || repeat.Stamp != input.Confirmation || repeat.RecipientId != (input.Recipient ?? Guid.Empty)
                || repeat.RecipientVersion != input.RecipientVersion || repeat.SettingsVersion.HasValue
                || (repeat.Channel == InPerson && Read(repeat)?.Address != input.ReceivedBy?.Trim()))
                throw new ConcurrentEdit("O identificador já foi usado em outra entrega.");
            return repeat.Id;
        }
        var candidate = await PrepareAsync(source, input, ct);
        if (candidate.Stamp != input.Confirmation) throw new ConcurrentEdit("Confira novamente a prévia da entrega.");
        if (candidate.Channel == Email && await PendingAsync(source, candidate.Recipient, candidate.Version, ct))
            throw new ConcurrentEdit("Já há um envio pendente para este contato.");
        var item = Add(source, candidate, access.User.Id, input.Operation);
        await LogAsync(item.Id, candidate.Channel == InPerson ? "seguranca.relatorio_entrega_registrar" : "seguranca.relatorio_envio_solicitar", ct);
        return item.Id;
    }

    public async Task RevokeAsync(Guid order, Guid document, Guid delivery, CancellationToken ct)
    {
        RequireSender();
        await LockAsync(ct);
        await VisibleSourceAsync(order, document, ct);
        var row = await Deliveries.SingleOrDefaultAsync(item => item.Id == delivery && item.OrderId == order
            && item.DocumentId == document && item.Channel == Email, ct) ?? throw new MissingRecord();
        if (row.Revoked.HasValue) return;
        row.Revoked = DateTimeOffset.UtcNow;
        await LogAsync(row.Id, "seguranca.relatorio_envio_revogar", ct);
    }

    internal async Task<SecurityReportDeliverySettings?> PrepareAutomaticAsync(WorkOrder order, CancellationToken ct)
    {
        var policy = await SettingsRow().AsNoTracking().SingleOrDefaultAsync(item => item.Automatic, ct);
        if (policy is null) return null;
        var permissions = await (from member in db.Memberships.AsNoTracking()
                                 join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                                 where member.CompanyId == order.CompanyId && member.BranchId == order.BranchId
                                     && member.AccountId == policy.OwnerId && member.Active && member.Role == Roles.Administrator && account.Active
                                 select member.Permissions).SingleOrDefaultAsync(ct);
        if (permissions is not null && permissions.Contains(Permission.Operations) && permissions.Contains(Permission.Clients)
            && await RecipientAsync(order.CompanyId, order.BranchId, order.ClientUnitId, Guid.Empty, ct) is not null)
            return policy;
        audit.Log(order.Id, "seguranca.relatorio_envio_automatico_ignorar", result: "ignorado");
        return null;
    }

    internal async Task QueueAutomaticAsync(Guid order, Guid document, SecurityReportDeliverySettings policy, CancellationToken ct)
    {
        var source = await VisibleSourceAsync(order, document, ct);
        var contact = await RecipientAsync(source.Company, source.Branch, source.ClientUnit, Guid.Empty, ct);
        if (!source.Available || contact is null || await Deliveries.AnyAsync(item => item.DocumentId == document
            && item.SettingsVersion != null, ct) || await PendingAsync(source, Guid.Empty, contact.Version, ct)) return;
        var operation = Guid.NewGuid();
        var candidate = CandidateFor(source, operation, Email, contact.Id, contact.Version, contact.Address);
        var item = Add(source, candidate, policy.OwnerId, operation, policy.Version);
        await LogAsync(item.Id, "seguranca.relatorio_envio_solicitar", ct);
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, string? origin, bool development,
        Func<SecurityReportEmail, CancellationToken, Task> transport, CancellationToken ct)
    {
        EnsureProduct();
        if (job.Kind != JobKind) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var item = await db.SecurityReportDeliveries.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.JobId == job.Id
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.Channel == Email, ct) ?? throw new MissingRecord();
        if (item.Sent.HasValue) return item.Id;
        await audit.ResolveBranchAutomationAsync(item.ActorId, job.CompanyId, job.BranchId, ct);
        RequireSender();
        var source = await VisibleSourceAsync(item.OrderId, item.DocumentId, ct);
        var recipient = Read(item) ?? throw new MissingRecord();
        if (!source.Available || source.ClientUnit != item.ClientUnitId || item.Revoked.HasValue || item.Expires <= DateTimeOffset.UtcNow
            || !await RecipientStillMatchesAsync(item, recipient, ct)
            || item.SettingsVersion is int version && !await SettingsRow().AnyAsync(row => row.Automatic && row.Version == version && row.OwnerId == item.ActorId, ct))
        {
            await LogAsync(item.Id, "seguranca.relatorio_envio_desatualizar", ct);
            return null;
        }
        var address = DocumentShareTokens.Origin(origin, development, product.Name) + product.Prefix + PublicPath + "#acesso=" + recipient.Token;
        var until = TimeZoneInfo.ConvertTime(item.Expires!.Value, SaoPaulo).ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.GetCultureInfo("pt-BR"));
        await transport(new(item.Id, recipient.Address, "Relatório técnico de visita disponível",
            $"O relatório da ordem {source.Code} está disponível até {until}, no horário de Brasília.\n{address}"), ct);
        item.Sent = DateTimeOffset.UtcNow;
        await LogAsync(item.Id, "seguranca.relatorio_envio_enviar", ct);
        return item.Id;
    }

    public async Task<SecurityReportPublic> OpenAsync(string? code, CancellationToken ct)
    {
        var (row, source) = await PublicAsync(code, ct);
        await LogPublicAsync(row, "seguranca.relatorio_link_consultar", ct);
        return new(source.Name, source.Code, row.Expires!.Value);
    }

    public async Task<(byte[] Content, string Name)> DownloadAsync(string? code, CancellationToken ct)
    {
        var (row, source) = await PublicAsync(code, ct);
        var pdf = await db.IssuedStageDocuments.IgnoreQueryFilters().Where(item => item.Id == source.Id && item.Kind == Kind
            && item.OrderId == row.OrderId && item.CompanyId == row.CompanyId && item.BranchId == row.BranchId)
            .Select(item => item.Content).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await LogPublicAsync(row, "seguranca.relatorio_link_baixar", ct);
        return (pdf, $"{source.Code}-{Kind}-{source.SourceVersion}.pdf");
    }

    private async Task<(SecurityReportDelivery Row, Source Source)> PublicAsync(string? code, CancellationToken ct)
    {
        EnsureProduct();
        code = code?.Trim();
        if (code is not { Length: 64 } || !code.All(char.IsAsciiHexDigit)) throw new MissingRecord();
        var hash = DocumentShareTokens.Hash(code.ToLowerInvariant());
        var now = DateTimeOffset.UtcNow;
        var item = await db.SecurityReportDeliveries.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row =>
            row.TokenHash == hash && row.Channel == Email && row.Sent != null && row.Revoked == null && row.Expires > now
            && db.Branches.IgnoreQueryFilters().Any(branch => branch.Id == row.BranchId && branch.CompanyId == row.CompanyId && branch.Active), ct)
            ?? throw new MissingRecord();
        var source = await FindSourceAsync(item.CompanyId, item.BranchId, item.OrderId, item.DocumentId, null, item.ClientUnitId, ct)
            ?? throw new MissingRecord();
        if (Read(item) is not { } recipient || !await RecipientStillMatchesAsync(item, recipient, ct)) throw new MissingRecord();
        return (item, source);
    }

    private sealed record Source(Guid Id, Guid Company, Guid Branch, Guid Order, Guid ClientUnit, ushort Number, string Name,
        DateTimeOffset Issued, int SourceVersion, bool Available)
    {
        public string Code => RecordCode.Format(Number, RecordCode.OrderPrefix);
    }

    private Task<Source?> FindSourceAsync(Guid company, Guid branch, Guid orderId, Guid documentId, Guid? assigned, Guid? activeClient,
        CancellationToken ct) =>
        (from document in db.IssuedStageDocuments.IgnoreQueryFilters().AsNoTracking()
        join order in db.Orders.IgnoreQueryFilters().AsNoTracking() on new { document.CompanyId, document.BranchId, Id = document.OrderId }
            equals new { order.CompanyId, order.BranchId, order.Id }
        join unit in db.ClientUnits.IgnoreQueryFilters().AsNoTracking() on new { order.CompanyId, order.BranchId, Id = order.ClientUnitId }
            equals new { unit.CompanyId, unit.BranchId, unit.Id }
        join entry in db.WorkEvents.IgnoreQueryFilters().AsNoTracking() on new { document.CompanyId, document.BranchId, document.OrderId, Id = document.EventId }
            equals new { entry.CompanyId, entry.BranchId, entry.OrderId, entry.Id }
        where document.CompanyId == company && document.BranchId == branch && document.Id == documentId && document.OrderId == orderId
            && document.Kind == Kind && entry.Stage == Kind && !entry.Held && (!assigned.HasValue || order.AssignedId == assigned)
            && (!activeClient.HasValue || unit.Id == activeClient && unit.Active && !order.Archived)
        select new Source(document.Id, company, branch, order.Id, unit.Id, order.SequenceNumber,
            document.Name, document.Issued, entry.ResultVersion, unit.Active && !order.Archived)).SingleOrDefaultAsync(ct);

    private async Task<Source> VisibleSourceAsync(Guid order, Guid document, CancellationToken ct)
    {
        RequireOperations();
        var assigned = access.Unit.Administrator ? (Guid?)null : access.User.Id;
        return await FindSourceAsync(access.CompanyId, access.BranchId, order, document, assigned, null, ct) ?? throw new MissingRecord();
    }

    private sealed record Envelope(string Address, string? Token);
    private sealed record Candidate(string Channel, Guid Recipient, int Version, string Address, string Stamp);

    private async Task<Candidate> PrepareAsync(Source source, SecurityReportDeliveryInput input, CancellationToken ct)
    {
        if (!source.Available) throw new InvalidData("A entrega exige uma ordem sem arquivamento e um cliente ativo na filial.");
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a entrega.");
        if (input.Channel == InPerson)
        {
            if (input.Recipient.HasValue || input.RecipientVersion != 0) throw new InvalidData("Informe apenas quem recebeu o documento em mãos.");
            var receiver = CompanyService.Text(input.ReceivedBy, "Nome de quem recebeu", 150);
            return CandidateFor(source, input.Operation, InPerson, Guid.Empty, 0, receiver);
        }
        if (input.Channel != Email) throw new InvalidData("Selecione o canal de entrega.");
        RequireSender();
        if (input.Recipient is not Guid id || !string.IsNullOrWhiteSpace(input.ReceivedBy)) throw new InvalidData("Selecione um contato cadastrado.");
        var contact = await RecipientAsync(source.Company, source.Branch, source.ClientUnit, id, ct)
            ?? throw new InvalidData("Selecione um contato ativo deste cliente com e-mail cadastrado.");
        if (contact.Version != input.RecipientVersion) throw new ConcurrentEdit("O contato mudou. Abra uma nova prévia.");
        return CandidateFor(source, input.Operation, Email, contact.Id, contact.Version, contact.Address);
    }

    private static Candidate CandidateFor(Source source, Guid operation, string channel, Guid recipient, int version, string address) =>
        new(channel, recipient, version, address, AccessService.Hash(JsonSerializer.Serialize(new { source.Id, source.Order, operation, channel,
            recipient, version, address })));

    private SecurityReportDelivery Add(Source source, Candidate candidate, Guid actor, Guid operation, int? settingsVersion = null)
    {
        var id = Guid.NewGuid();
        var send = candidate.Channel == Email;
        var token = send ? DocumentShareTokens.Create() : null;
        var now = DateTimeOffset.UtcNow;
        var row = new SecurityReportDelivery { Id = id, CompanyId = source.Company, BranchId = source.Branch, OrderId = source.Order,
            DocumentId = source.Id, ClientUnitId = source.ClientUnit, ActorId = actor, OperationId = operation, JobId = send ? id : null,
            SettingsVersion = settingsVersion, RecipientId = candidate.Recipient, RecipientVersion = candidate.Version, Channel = candidate.Channel,
            Stamp = candidate.Stamp, TokenHash = token is null ? null : DocumentShareTokens.Hash(token),
            ProtectedRecipient = Protector(source.Company, source.Branch, id).Protect(JsonSerializer.Serialize(new Envelope(candidate.Address, token))),
            Requested = now, Expires = send ? now.AddDays(ValidDays) : null };
        if (send) db.Jobs.Add(new() { Id = id, CompanyId = source.Company, BranchId = source.Branch, Kind = JobKind, Available = now });
        db.SecurityReportDeliveries.Add(row);
        return row;
    }

    private Task<bool> PendingAsync(Source source, Guid contact, int version, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return (from row in Deliveries.AsNoTracking()
                join job in db.Jobs.AsNoTracking() on row.JobId equals (Guid?)job.Id
                where row.DocumentId == source.Id && row.RecipientId == contact && row.RecipientVersion == version && row.Revoked == null
                    && row.Expires > now && job.CompanyId == source.Company && job.BranchId == source.Branch && job.Done == null && job.Failed == null
                select row.Id).AnyAsync(ct);
    }

    private async Task<SecurityReportContact[]> ContactsAsync(Source source, CancellationToken ct)
    {
        var primary = await RecipientAsync(source.Company, source.Branch, source.ClientUnit, Guid.Empty, ct);
        var contacts = await Contacts(source.Company, source.Branch, source.ClientUnit).OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new SecurityReportContact(item.Id, item.Name, item.Email, item.Version)).ToArrayAsync(ct);
        return (primary is null ? contacts : contacts.Prepend(primary)).Where(row => DocumentShareTokens.IsEmail(row.Address))
            .DistinctBy(row => row.Address, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<SecurityReportContact?> RecipientAsync(Guid company, Guid branch, Guid unit, Guid recipient, CancellationToken ct)
    {
        var linked = db.ClientUnits.IgnoreQueryFilters().AsNoTracking().Where(item => item.CompanyId == company && item.BranchId == branch
            && item.Id == unit && item.Active);
        var candidate = recipient == Guid.Empty
            ? await linked.Select(item => new SecurityReportContact(Guid.Empty, "E-mail principal", item.Email, item.Version)).SingleOrDefaultAsync(ct)
            : await Contacts(company, branch, unit).Where(item => item.Id == recipient && linked.Any())
                .Select(item => new SecurityReportContact(item.Id, item.Name, item.Email, item.Version)).SingleOrDefaultAsync(ct);
        return candidate is not null && DocumentShareTokens.IsEmail(candidate.Address) ? candidate : null;
    }

    private IQueryable<ClientContact> Contacts(Guid company, Guid branch, Guid unit) => db.ClientContacts.IgnoreQueryFilters().AsNoTracking()
        .Where(item => item.CompanyId == company && item.BranchId == branch && item.ClientUnitId == unit && item.Active);

    private async Task<bool> RecipientStillMatchesAsync(SecurityReportDelivery item, Envelope envelope, CancellationToken ct) =>
        await RecipientAsync(item.CompanyId, item.BranchId, item.ClientUnitId, item.RecipientId, ct) is { } current
        && current.Version == item.RecipientVersion && current.Address == envelope.Address;

    private IQueryable<SecurityReportDeliverySettings> SettingsRow() => db.SecurityReportDeliveryPolicies
        .Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);

    private IDataProtector Protector(Guid company, Guid branch, Guid id) => protection.CreateProtector("Tonni.Seguranca.Relatorio.Entrega.v1")
        .CreateProtector($"{company:D}/{branch:D}/{id:D}");

    private Envelope? Read(SecurityReportDelivery item)
    {
        try { return JsonSerializer.Deserialize<Envelope>(Protector(item.CompanyId, item.BranchId, item.Id).Unprotect(item.ProtectedRecipient)); }
        catch (Exception error) when (error is CryptographicException or JsonException) { return null; }
    }

    private string RecipientLabel(SecurityReportDelivery item)
    {
        var address = Read(item)?.Address;
        return item.Channel == Email ? DocumentShareTokens.MaskEmail(address) : address ?? "Nome protegido";
    }

    private static string Status(SecurityReportDelivery item, DateTimeOffset now, DateTimeOffset? done, DateTimeOffset? failed, int? attempts) =>
        item.Channel == InPerson ? "Registrada" : item.Revoked.HasValue ? "Revogado" : item.Expires <= now ? "Expirado"
        : item.Sent.HasValue ? "Enviado" : failed.HasValue ? "Falha de envio" : done.HasValue ? "Desatualizado"
        : attempts > 0 ? "Aguardando nova tentativa" : "Na fila";

    private void EnsureProduct() { if (product.Slug != "seguranca") throw new MissingRecord(); }
    private void RequireOperations() { EnsureProduct(); access.Require(Permission.Operations); }
    private void RequireSender() { EnsureProduct(); if (!CanSend(access.Unit)) throw new AccessDenied(); }
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid itemId, string action, CancellationToken ct)
    {
        audit.Log(itemId, action);
        await db.SaveChangesAsync(ct);
    }

    private async Task LogPublicAsync(SecurityReportDelivery row, string action, CancellationToken ct)
    {
        db.Audit.Add(new() { CompanyId = row.CompanyId, BranchId = row.BranchId, EntityId = row.Id,
            Action = action, Result = "permitido", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }
}
