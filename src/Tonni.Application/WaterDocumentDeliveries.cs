using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterDocumentDeliveryInput(Guid Operation, int Version, Guid? Recipient, int RecipientVersion, string? Channel);
public sealed record WaterDocumentRecipient(Guid Id, string Name, string Address, int Version);
public sealed record WaterDocumentDeliveryRow(Guid Id, string Channel, string Recipient, DateTimeOffset Requested,
    DateTimeOffset Expires, DateTimeOffset? Sent, string Status, bool CanRevoke);
public sealed record WaterDocumentDeliveryPanel(string Title, string Code, int Version, bool Issued, bool WhatsAppEnabled,
    IReadOnlyList<WaterDocumentRecipient> Emails, IReadOnlyList<WaterDocumentRecipient> Phones, IReadOnlyList<WaterDocumentDeliveryRow> History, bool More);
public sealed record WaterDocumentOutgoing(Guid Id, Guid Branch, string Channel, string Address, string Subject, string Body);
public sealed record WaterDocumentPublic(string Title, string Name, DateTimeOffset Expires);

public sealed class WaterDocumentChannels(IConfiguration configuration)
{
    private IConfigurationSection Branch(Guid branch) => configuration.GetSection($"Tonni:WaterDocuments:Branches:{branch:N}");
    public bool WhatsAppEnabled(Guid branch) => Branch(branch).GetValue<bool>("WhatsAppEnabled");
    public WhatsAppWebhook? Webhook(Guid branch, bool development)
    {
        var settings = Branch(branch);
        return WhatsAppEnabled(branch) ? WhatsAppWebhook.FromSettings(settings["WhatsAppEndpoint"], settings["WhatsAppToken"], development) : null;
    }
}

public sealed class WaterDocumentDeliveries(TonniDb db, Access access, AccessService audit, Product product,
    IDataProtectionProvider protection, WaterDocumentChannels channels)
{
    public const string JobKind = "agua.documento_enviar";
    public const string Path = "/documentos/envios";
    public const string PublicPath = "/receber-documento";
    public const string Loan = "comodato";
    public const string Contract = "contrato";
    public const string Order = "ordem";
    public const string Email = "E-mail";
    public const string WhatsApp = "WhatsApp";
    private const int LinkDays = 7;
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<WaterDocumentDelivery> Deliveries => db.WaterDocumentDeliveries.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<QueuedJob> Jobs => db.Jobs.Where(row => row.CompanyId == Company && row.BranchId == Branch && row.Kind == JobKind);

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations)
        && unit.Can(Permission.Finance) && unit.Can(Permission.Clients);

    public async Task<WaterDocumentDeliveryPanel> PanelAsync(string kind, Guid id, CancellationToken ct, int page = 1)
    {
        Require();
        var source = await SourceAsync(kind, id, ct);
        var history = await (from record in ForSource(kind, id).AsNoTracking()
                             join job in Jobs.AsNoTracking() on record.Id equals job.Id
                             orderby record.Requested descending, record.Id descending
                             select new { record.Id, record.Channel, record.ProtectedEnvelope, record.Requested, record.Expires,
                                 record.Sent, record.Revoked, job.Done, job.Failed, job.Attempts })
            .Skip(WaterVessels.Offset(page)).Take(WaterInventory.PageSize + 1).ToArrayAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var enabled = channels.WhatsAppEnabled(Branch);
        var (email, phones) = source.Issued ? await OptionsAsync(source.Client, enabled, ct)
            : (Array.Empty<WaterDocumentRecipient>(), Array.Empty<WaterDocumentRecipient>());
        var rows = history.Take(WaterInventory.PageSize).Select(row => new WaterDocumentDeliveryRow(row.Id, row.Channel,
            Mask(Company, Branch, row.Id, row.Channel, row.ProtectedEnvelope), row.Requested, row.Expires, row.Sent,
            Status(now, row.Expires, row.Revoked, row.Sent, row.Done, row.Failed, row.Attempts),
            !row.Revoked.HasValue && row.Expires > now && !row.Failed.HasValue && (!row.Done.HasValue || row.Sent.HasValue))).ToArray();
        await LogAsync(id, "agua.documento_envio_consultar", ct);
        return new(source.Title, source.Code, source.Version, source.Issued, enabled, email, phones, rows, history.Length > WaterInventory.PageSize);
    }

    public async Task<Guid> QueueAsync(string kind, Guid document, WaterDocumentDeliveryInput input, CancellationToken ct)
    {
        Require();
        var channel = ValidChannel(input.Channel);
        if (input.Operation == Guid.Empty || input.Recipient is not Guid recipient || input.RecipientVersion < 1)
            throw new InvalidData("Selecione um contato cadastrado para o envio.");
        await LockAsync(ct);
        var repeat = await Deliveries.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct);
        if (repeat is not null)
        {
            if (repeat.ActorId != access.User.Id || Origin(repeat) != (kind, document) || repeat.SourceVersion != input.Version
                || repeat.RecipientId != recipient || repeat.RecipientVersion != input.RecipientVersion || repeat.Channel != channel)
                throw new ConcurrentEdit("A solicitação já foi usada com outros dados.");
            return repeat.Id;
        }
        var source = await SourceAsync(kind, document, ct);
        if (!source.Issued) throw new InvalidData("Emita o documento antes de solicitar o envio.");
        if (source.Version != input.Version) throw new ConcurrentEdit("O documento foi atualizado. Abra novamente a tela de envio.");
        if (channel == WhatsApp && !channels.WhatsAppEnabled(Branch)) throw new InvalidData("O WhatsApp está desabilitado para esta filial.");
        var destination = await RecipientAsync(Company, Branch, source.Client, recipient, channel, ct)
            ?? throw new InvalidData("Selecione um contato ativo do cliente com os dados do canal escolhido.");
        if (destination.Version != input.RecipientVersion) throw new ConcurrentEdit("O contato mudou. Confira o destinatário antes de enviar.");
        var now = DateTimeOffset.UtcNow;
        var pending = await (from row in ForSource(kind, document).AsNoTracking()
                             join job in Jobs.AsNoTracking() on row.Id equals job.Id
                             where row.Channel == channel && row.RecipientId == recipient && row.RecipientVersion == input.RecipientVersion
                                 && row.SourceVersion == source.Version && row.Revoked == null && row.Expires > now
                                 && job.Done == null && job.Failed == null
                             select row.Id).AnyAsync(ct);
        if (pending) throw new ConcurrentEdit("Já há um envio na fila para este destinatário.");
        var id = Guid.NewGuid();
        var token = DocumentShareTokens.Create();
        var protector = Protector(Company, Branch, id);
        var pdf = await source.Render(ct);
        db.Jobs.Add(new() { Id = id, CompanyId = Company, BranchId = Branch, Available = now, Kind = JobKind });
        db.WaterDocumentDeliveries.Add(new()
        {
            Id = id, CompanyId = Company, BranchId = Branch, ActorId = access.User.Id, OperationId = input.Operation, ClientUnitId = source.Client,
            LoanId = kind == Loan ? document : null, ContractId = kind == Contract ? document : null,
            OrderId = kind == Order ? document : null, SourceVersion = source.Version,
            RecipientId = recipient, RecipientVersion = input.RecipientVersion, Channel = channel, TokenHash = DocumentShareTokens.Hash(token),
            ProtectedEnvelope = protector.CreateProtector("envio").Protect(JsonSerializer.Serialize(new Envelope(destination.Address, token))),
            FileName = pdf.Name, ProtectedPdf = protector.CreateProtector("pdf").Protect(pdf.Content), Requested = now, Expires = now.AddDays(LinkDays)
        });
        await LogAsync(document, "agua.documento_envio_enfileirar", ct);
        return id;
    }

    public async Task RevokeAsync(string kind, Guid document, Guid id, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await ForSource(kind, document).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Revoked.HasValue) return;
        row.Revoked = DateTimeOffset.UtcNow;
        await LogAsync(id, "agua.documento_envio_revogar", ct);
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, string? configuredOrigin, bool development,
        Func<WaterDocumentOutgoing, CancellationToken, Task> transport, CancellationToken ct)
    {
        EnsureProduct();
        if (job.Kind != JobKind) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var row = await db.WaterDocumentDeliveries.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == job.Id
            && item.CompanyId == job.CompanyId && item.BranchId == job.BranchId, ct) ?? throw new MissingRecord();
        if (row.Sent.HasValue) return row.Id;
        await audit.ResolveBranchAutomationAsync(row.ActorId, job.CompanyId, job.BranchId, ct, requireFinance: true);
        Require();
        var now = DateTimeOffset.UtcNow;
        var (kind, document) = Origin(row);
        if (row.Revoked.HasValue || row.Expires <= now) return await OutdatedAsync(row.Id, ct);
        if (row.Channel == WhatsApp && !channels.WhatsAppEnabled(Branch)) throw new AccessDenied();
        var source = await SourceAsync(kind, document, ct);
        var envelope = ReadEnvelope(row);
        if (!source.Issued || source.Version != row.SourceVersion || source.Client != row.ClientUnitId
            || !await RecipientStillMatchesAsync(row, envelope, ct)) return await OutdatedAsync(row.Id, ct);
        var address = DocumentShareTokens.Origin(configuredOrigin, development, product.Name) + product.Prefix + PublicPath + "#acesso=" + envelope.Token;
        var expiry = TimeZoneInfo.ConvertTime(row.Expires, SaoPaulo).ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.GetCultureInfo("pt-BR"));
        await transport(new(row.Id, row.BranchId, row.Channel, envelope.Address, "Documento de Água e Gás disponível",
            $"{source.Title} · {source.Code}\n\nO PDF está disponível até {expiry}, no horário de Brasília.\n{address}"), ct);
        row.Sent = DateTimeOffset.UtcNow;
        await LogAsync(row.Id, "agua.documento_envio_enviar", ct);
        return row.Id;
    }

    public async Task<WaterDocumentPublic> OpenAsync(string? token, CancellationToken ct)
    {
        var row = await PublicAsync(token, ct);
        await LogPublicAsync(row, "agua.documento_link_consultar", ct);
        return new(row.OrderId.HasValue ? WaterOrderAgenda.DocumentTitle
            : row.LoanId.HasValue ? "Termo de comodato" : "Contrato de fornecimento", row.FileName, row.Expires);
    }

    public async Task<(byte[] Content, string Name)> DownloadAsync(string? token, CancellationToken ct)
    {
        var row = await PublicAsync(token, ct);
        byte[] content;
        try { content = Protector(row.CompanyId, row.BranchId, row.Id).CreateProtector("pdf").Unprotect(row.ProtectedPdf); }
        catch (CryptographicException) { throw new MissingRecord(); }
        await LogPublicAsync(row, "agua.documento_link_baixar", ct);
        return (content, row.FileName);
    }

    private async Task<WaterDocumentDelivery> PublicAsync(string? token, CancellationToken ct)
    {
        EnsureProduct();
        token = token?.Trim();
        if (token is not { Length: 64 } || !token.All(char.IsAsciiHexDigit)) throw new MissingRecord();
        var hash = DocumentShareTokens.Hash(token.ToLowerInvariant());
        var now = DateTimeOffset.UtcNow;
        var row = await db.WaterDocumentDeliveries.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(item =>
            item.TokenHash == hash && item.Sent != null && item.Revoked == null && item.Expires > now
            && db.Branches.IgnoreQueryFilters().Any(branch => branch.Id == item.BranchId && branch.CompanyId == item.CompanyId && branch.Active)
            && (item.OrderId == null || db.Orders.IgnoreQueryFilters().Any(order => order.Id == item.OrderId
                && order.CompanyId == item.CompanyId && order.BranchId == item.BranchId && order.ClientUnitId == item.ClientUnitId && !order.Archived)), ct)
            ?? throw new MissingRecord();
        try
        {
            if (!await RecipientStillMatchesAsync(row, ReadEnvelope(row), ct)) throw new MissingRecord();
        }
        catch (Exception error) when (error is CryptographicException or JsonException) { throw new MissingRecord(); }
        return row;
    }

    private async Task<bool> RecipientStillMatchesAsync(WaterDocumentDelivery row, Envelope envelope, CancellationToken ct)
    {
        var recipient = await RecipientAsync(row.CompanyId, row.BranchId, row.ClientUnitId, row.RecipientId, row.Channel, ct);
        return recipient is not null && recipient.Version == row.RecipientVersion && recipient.Address == envelope.Address;
    }

    private async Task<(WaterDocumentRecipient[] Emails, WaterDocumentRecipient[] Phones)> OptionsAsync(Guid unit, bool enabled, CancellationToken ct)
    {
        var primary = await Unit(Company, Branch, unit).Select(row => new WaterDocumentRecipient(Guid.Empty, "E-mail principal", row.Email, row.Version))
            .SingleOrDefaultAsync(ct);
        if (primary is null) return ([], []);
        var contacts = await Contacts(Company, Branch, unit).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Name, row.Email, row.Phone, row.Version }).ToArrayAsync(ct);
        var emails = contacts.Select(row => new WaterDocumentRecipient(row.Id, row.Name, row.Email, row.Version));
        var phones = enabled ? contacts.Select(row => new WaterDocumentRecipient(row.Id, row.Name,
                WhatsAppWebhook.BrazilianPhone(row.Phone) ?? "", row.Version))
            .Where(row => row.Address.Length > 0).DistinctBy(row => row.Address).ToArray() : [];
        return (emails.Prepend(primary).Where(row => DocumentShareTokens.IsEmail(row.Address)).DistinctBy(row => row.Address, StringComparer.OrdinalIgnoreCase).ToArray(), phones);
    }

    private async Task<WaterDocumentRecipient?> RecipientAsync(Guid company, Guid branch, Guid unit, Guid recipient, string channel, CancellationToken ct)
    {
        if (recipient == Guid.Empty)
        {
            if (channel != Email) return null;
            var main = await Unit(company, branch, unit).Select(row => new WaterDocumentRecipient(Guid.Empty, "E-mail principal", row.Email, row.Version))
                .SingleOrDefaultAsync(ct);
            return main is not null && DocumentShareTokens.IsEmail(main.Address) ? main : null;
        }
        if (!await Unit(company, branch, unit).AnyAsync(ct)) return null;
        var entry = await Contacts(company, branch, unit).Where(row => row.Id == recipient)
            .Select(row => new WaterDocumentRecipient(row.Id, row.Name, channel == Email ? row.Email : row.Phone, row.Version)).SingleOrDefaultAsync(ct);
        if (entry is null) return null;
        if (channel == Email) return DocumentShareTokens.IsEmail(entry.Address) ? entry : null;
        var phone = WhatsAppWebhook.BrazilianPhone(entry.Address);
        return phone is null ? null : entry with { Address = phone };
    }

    private IQueryable<ClientUnit> Unit(Guid company, Guid branch, Guid id) =>
        db.ClientUnits.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.Id == id && row.Active);
    private IQueryable<ClientContact> Contacts(Guid company, Guid branch, Guid id) =>
        db.ClientContacts.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.ClientUnitId == id && row.Active);

    private sealed record Source(Guid Client, int Version, bool Issued, string Code, string Title,
        Func<CancellationToken, Task<(byte[] Content, string Name)>> Render);
    private sealed record Envelope(string Address, string Token);

    private async Task<Source> SourceAsync(string kind, Guid id, CancellationToken ct)
    {
        if (kind == Loan)
        {
            var loan = await db.WaterVesselLoans.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == Company && row.BranchId == Branch && row.Id == id, ct)
                ?? throw new MissingRecord();
            return new(loan.ClientUnitId, loan.Version, loan.Issued.HasValue, RecordCode.Format(loan.SequenceNumber, WaterLoans.Prefix),
                "Termo de comodato", async token => WaterLoans.RenderDocument(loan,
                    await WaterDocumentBrand.ForVersionAsync(db, Company, loan.WaterBrandVersion, access.Unit.Company, token)));
        }
        if (kind == Order)
        {
            var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == Company && row.BranchId == Branch && row.Id == id, ct)
                ?? throw new MissingRecord();
            return new(order.ClientUnitId, order.Version, !order.Archived, order.Number, WaterOrderAgenda.DocumentTitle,
                token => WaterOrderAgenda.RenderAsync(db, access.Unit, order, token));
        }
        if (kind != Contract) throw new MissingRecord();
        var contract = await db.WaterSupplyContracts.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == Company && row.BranchId == Branch && row.Id == id, ct)
            ?? throw new MissingRecord();
        return new(contract.ClientUnitId, contract.Version, contract.Published.HasValue, WaterSupplyContracts.Code(contract),
            "Contrato de fornecimento", async token => WaterSupplyContracts.RenderDocument(contract,
                await WaterDocumentBrand.ForVersionAsync(db, Company, contract.WaterBrandVersion, access.Unit.Company, token)));
    }

    private IQueryable<WaterDocumentDelivery> ForSource(string kind, Guid id) => kind switch
    {
        Loan => Deliveries.Where(row => row.LoanId == id),
        Contract => Deliveries.Where(row => row.ContractId == id),
        Order => Deliveries.Where(row => row.OrderId == id),
        _ => throw new MissingRecord()
    };
    private static (string Kind, Guid Id) Origin(WaterDocumentDelivery row) =>
        row.OrderId is Guid order ? (Order, order) : row.LoanId is Guid loan ? (Loan, loan) : (Contract, row.ContractId!.Value);
    private static string ValidChannel(string? channel) => channel is Email or WhatsApp ? channel : throw new InvalidData("Selecione um canal de envio.");
    private IDataProtector Protector(Guid company, Guid branch, Guid id) => protection.CreateProtector("Tonni.AguaGas.Documento.Envio.v1")
        .CreateProtector($"{company:D}/{branch:D}/{id:D}");

    private Envelope ReadEnvelope(WaterDocumentDelivery row) => ReadEnvelope(row.CompanyId, row.BranchId, row.Id, row.ProtectedEnvelope);
    private Envelope ReadEnvelope(Guid company, Guid branch, Guid id, string ciphertext) =>
        JsonSerializer.Deserialize<Envelope>(Protector(company, branch, id).CreateProtector("envio").Unprotect(ciphertext)) ?? throw new MissingRecord();
    private string Mask(Guid company, Guid branch, Guid id, string channel, string ciphertext)
    {
        try
        {
            var address = ReadEnvelope(company, branch, id, ciphertext).Address;
            if (channel == WhatsApp && address.Length >= 4) return "••• " + address[^4..];
            if (channel == Email) return DocumentShareTokens.MaskEmail(address);
            return "Endereço protegido";
        }
        catch (Exception error) when (error is CryptographicException or JsonException or MissingRecord) { return "Endereço protegido"; }
    }

    private static string Status(DateTimeOffset now, DateTimeOffset expires, DateTimeOffset? revoked, DateTimeOffset? sent,
        DateTimeOffset? done, DateTimeOffset? failed, int attempts) =>
        revoked.HasValue ? "Revogado" : expires <= now ? "Expirado" : sent.HasValue ? "Enviado" : failed.HasValue ? "Falha de envio"
        : done.HasValue ? "Desatualizado" : attempts > 0 ? "Aguardando nova tentativa" : "Na fila";

    private void EnsureProduct() { if (product.Slug != "agua-e-gas") throw new MissingRecord(); }
    private void Require()
    {
        EnsureProduct();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
    private async Task<Guid?> OutdatedAsync(Guid id, CancellationToken ct)
    {
        await LogAsync(id, "agua.documento_envio_desatualizar", ct);
        return null;
    }
    private async Task LogPublicAsync(WaterDocumentDelivery row, string action, CancellationToken ct)
    {
        db.Audit.Add(new() { CompanyId = row.CompanyId, BranchId = row.BranchId, EntityId = row.Id,
            Action = action, Result = "permitido", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }
}
