using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RechargeContactInput(Guid Operation, Guid Recipient, int RecipientVersion, int PlanVersion, int ClientVersion,
    int UnitVersion, int AssetVersion);

public sealed record RechargeDocumentReview(Guid Plan, string Serial, string Client, string Period, DateOnly NextDay, bool CanContact, bool CanIncludePrice,
    int PlanVersion, int ClientVersion, int UnitVersion, int AssetVersion, string Message, IReadOnlyList<ExtinguisherAgendaRecipient> Email,
    IReadOnlyList<ExtinguisherAgendaRecipient> WhatsApp, IReadOnlyList<ExtinguisherAgendaDeliveryRow> Deliveries, bool MaySeeHistory);

public sealed class ExtinguisherRechargeDocuments(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection)
{
    public const string JobKind = "oficina.plano_recarga_enviar";
    public const string Suffix = "/documento";
    private const string FileName = "plano-recarga.pdf";
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private readonly WorkshopClientChannels channels = new(db, access);
    private IQueryable<ExtinguisherRechargeDelivery> Deliveries => db.ExtinguisherRechargeDeliveries.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<RechargeDocumentReview> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var source = await SourceAsync(id, ct);
        var hasContacts = access.Unit.Can(Permission.Clients);
        var canContact = hasContacts && source.Contactable;
        var (email, phones) = canContact ? await channels.ListAsync(source.ClientUnit, includeEmail: true, ct)
            : (Array.Empty<ExtinguisherAgendaRecipient>(), Array.Empty<ExtinguisherAgendaRecipient>());
        var history = hasContacts ? await HistoryAsync(id, ct) : [];
        if (hasContacts) await LogAsync(id, "oficina.plano_recarga_consultar_envio", ct);
        return new(id, source.Serial, source.Client, ExtinguisherRechargePlans.Period(source.Months), source.NextDay, canContact,
            access.Unit.Can(Permission.Finance), source.PlanVersion, source.ClientVersion, source.UnitVersion, source.AssetVersion,
            Message(source), email, phones, history, hasContacts);
    }

    public async Task<ExtinguisherAgendaPdf> PdfAsync(Guid id, bool includePrice, CancellationToken ct)
    {
        Require();
        if (includePrice) access.Require(Permission.Finance);
        var source = await SourceAsync(id, ct);
        decimal? price = null;
        if (includePrice)
        {
            var amount = await db.ExtinguisherRechargePlans.AsNoTracking()
                .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Id == id && row.Version == source.PlanVersion)
                .Select(row => new { row.Price }).SingleOrDefaultAsync(ct) ?? throw new ConcurrentEdit();
            price = amount.Price;
        }
        await LogAsync(id, includePrice ? "oficina.plano_recarga_exportar_valor" : "oficina.plano_recarga_exportar", ct);
        return new(FileName, Render(source, price));
    }

    public async Task<Guid> QueueEmailAsync(Guid id, RechargeContactInput input, CancellationToken ct)
    {
        Require(contact: true);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio.");
        await LockAsync(shared: false, ct);
        await channels.RevalidatePermissionAsync(email: true, ct);
        var source = await SourceAsync(id, ct);
        var existing = await Deliveries.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (existing is not null)
        {
            if (existing.ActorId != access.User.Id || existing.PlanId != id || existing.RecipientId != input.Recipient
                || existing.RecipientVersion != input.RecipientVersion || existing.PlanVersion != input.PlanVersion
                || existing.ClientVersion != input.ClientVersion || existing.UnitVersion != input.UnitVersion || existing.AssetVersion != input.AssetVersion)
                throw new ConcurrentEdit("Este envio já foi usado com outros dados.");
            return existing.Id;
        }
        Verify(source, input);
        var recipient = await channels.ResolveAsync(source.ClientUnit, input.Recipient, input.RecipientVersion, email: true, ct);
        var pending = await (from row in Deliveries.AsNoTracking()
                             join job in db.Jobs.AsNoTracking() on row.JobId equals job.Id
                             where row.PlanId == id && row.RecipientId == input.Recipient && row.RecipientVersion == input.RecipientVersion
                                 && row.PlanVersion == input.PlanVersion && row.ClientVersion == input.ClientVersion
                                 && row.UnitVersion == input.UnitVersion && row.AssetVersion == input.AssetVersion
                                 && job.Done == null && job.Failed == null
                             select row.Id).AnyAsync(ct);
        if (pending) throw new ConcurrentEdit("Já existe um envio na fila para este destinatário.");
        var now = DateTimeOffset.UtcNow;
        var dispatch = new ExtinguisherRechargeDelivery
        {
            Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId, PlanId = id, JobId = Guid.NewGuid(),
            ActorId = access.User.Id, RecipientId = input.Recipient, RecipientVersion = input.RecipientVersion, PlanVersion = input.PlanVersion,
            ClientVersion = input.ClientVersion, UnitVersion = input.UnitVersion, AssetVersion = input.AssetVersion, Requested = now,
            Pdf = Render(source)
        };
        dispatch.ProtectedRecipient = Protector(dispatch).Protect(recipient);
        db.Jobs.Add(new QueuedJob { Id = dispatch.JobId, CompanyId = access.CompanyId, BranchId = access.BranchId, Kind = JobKind, Available = now });
        db.ExtinguisherRechargeDeliveries.Add(dispatch);
        try { await LogAsync(id, "oficina.plano_recarga_enfileirar", ct); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit(); }
        return dispatch.Id;
    }

    public async Task<ExtinguisherAgendaLink> WhatsAppAsync(Guid id, RechargeContactInput input, CancellationToken ct)
    {
        Require(contact: true);
        await LockAsync(shared: true, ct);
        await channels.RevalidatePermissionAsync(email: false, ct);
        var source = await SourceAsync(id, ct);
        Verify(source, input);
        var number = await channels.ResolveAsync(source.ClientUnit, input.Recipient, input.RecipientVersion, email: false, ct);
        await LogAsync(id, "oficina.plano_recarga_whatsapp", ct);
        return new($"https://wa.me/{number}?text={Uri.EscapeDataString(Message(source))}");
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<WorkshopDocumentEmail, CancellationToken, Task> send, CancellationToken ct)
    {
        if (product.Slug != "extintores" || job.Kind != JobKind) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var dispatch = await db.ExtinguisherRechargeDeliveries.IgnoreQueryFilters()
            .SingleOrDefaultAsync(row => row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.JobId == job.Id, ct) ?? throw new MissingRecord();
        if (dispatch.Sent.HasValue) return dispatch.Id;
        await audit.ResolveBranchAutomationAsync(dispatch.ActorId, job.CompanyId, job.BranchId, ct);
        Require(contact: true);
        var source = await Sources(dispatch.PlanId).SingleOrDefaultAsync(ct);
        if (source is null || !source.Contactable || source.PlanVersion != dispatch.PlanVersion || source.ClientVersion != dispatch.ClientVersion
            || source.UnitVersion != dispatch.UnitVersion || source.AssetVersion != dispatch.AssetVersion)
            return await OutdatedAsync(dispatch.PlanId, ct);
        var recipient = await channels.EmailAsync(source.ClientUnit, dispatch.RecipientId, ct);
        if (recipient is null || recipient.Version != dispatch.RecipientVersion
            || !string.Equals(recipient.Address, Protector(dispatch).Unprotect(dispatch.ProtectedRecipient), StringComparison.Ordinal))
            return await OutdatedAsync(dispatch.PlanId, ct);
        await send(new(dispatch.Id, recipient.Address, "Plano de recarga programada", Message(source), FileName, dispatch.Pdf), ct);
        dispatch.Sent = DateTimeOffset.UtcNow;
        await LogAsync(dispatch.PlanId, "oficina.plano_recarga_enviar", ct);
        return dispatch.Id;
    }

    private IQueryable<RechargeSource> Sources(Guid id)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        return from plan in db.ExtinguisherRechargePlans.AsNoTracking()
               join asset in db.Catalog.AsNoTracking() on new { plan.CompanyId, plan.BranchId, Id = plan.AssetId }
                   equals new { asset.CompanyId, asset.BranchId, asset.Id }
               join unit in db.ClientUnits.AsNoTracking() on new { plan.CompanyId, plan.BranchId, Id = plan.ClientUnitId }
                   equals new { unit.CompanyId, unit.BranchId, unit.Id }
               join client in db.Clients.AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId } equals new { client.CompanyId, client.Id }
               where plan.CompanyId == company && plan.BranchId == branch && plan.Id == id
               let transferred = db.ExtinguisherAssetProfiles.Any(item => item.CompanyId == company && item.BranchId == branch
                   && item.Id == asset.Id && item.ClientUnitId != unit.Id)
               select new RechargeSource(unit.Id, client.Name, asset.Code, plan.Months, plan.NextDay, plan.Version,
                   client.Version, unit.Version, asset.Version, plan.Active, plan.Active && unit.Active && asset.Active && !transferred);
    }

    private async Task<RechargeSource> SourceAsync(Guid id, CancellationToken ct) =>
        await Sources(id).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private async Task<ExtinguisherAgendaDeliveryRow[]> HistoryAsync(Guid id, CancellationToken ct)
    {
        var rows = await (from row in Deliveries.AsNoTracking()
                          join job in db.Jobs.AsNoTracking() on row.JobId equals job.Id
                          where row.PlanId == id
                          orderby row.Requested descending, row.Id descending
                          select new { row.Id, row.Requested, row.Sent, job.Done, job.Failed, job.Attempts }).Take(30).ToArrayAsync(ct);
        return rows.Select(row => new ExtinguisherAgendaDeliveryRow(row.Id, row.Requested, row.Sent,
            row.Sent.HasValue ? "Enviado" : row.Failed.HasValue ? "Falha de envio" : row.Done.HasValue ? "Desatualizado"
                : row.Attempts > 0 ? "Aguardando nova tentativa" : "Na fila")).ToArray();
    }

    private void Require(bool contact = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.RequireAdmin();
        if (contact) access.RequireClients(product.Slug);
    }

    private async Task LockAsync(bool shared, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared)) throw new MissingRecord();
    }

    private static void Verify(RechargeSource source, RechargeContactInput input)
    {
        if (!source.Contactable) throw new InvalidData("Confira a situação do plano, do cliente e do equipamento antes de comunicar a recarga.");
        if (source.PlanVersion != input.PlanVersion || source.ClientVersion != input.ClientVersion || source.UnitVersion != input.UnitVersion
            || source.AssetVersion != input.AssetVersion)
            throw new ConcurrentEdit("O plano, o cliente ou o extintor mudou. Confira a versão atual.");
    }

    private async Task<Guid?> OutdatedAsync(Guid id, CancellationToken ct)
    {
        await LogAsync(id, "oficina.plano_recarga_desatualizar", ct);
        return null;
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private IDataProtector Protector(ExtinguisherRechargeDelivery row) => protection.CreateProtector("Tonni.Extintores.Recarga.Email.v1",
        row.CompanyId.ToString("D"), row.BranchId.ToString("D"), row.Id.ToString("D"));

    private string Message(RechargeSource source) => $"Olá! A filial {access.Unit.Branch} de {access.Unit.Company} prevê a próxima recarga "
        + $"do extintor {source.Serial} em {source.NextDay.ToString("dd/MM/yyyy", Portuguese)}. Entre em contato para combinar o atendimento.";

    private byte[] Render(RechargeSource source, decimal? price = null)
    {
        var lines = new List<string>
        {
            $"{access.Unit.Company} · {access.Unit.Branch}", "Cliente: " + source.Client, "Número de série: " + source.Serial,
            "Periodicidade: " + ExtinguisherRechargePlans.Period(source.Months),
            "Próxima data prevista: " + source.NextDay.ToString("dd/MM/yyyy", Portuguese), "Situação do plano: " + (source.Active ? "Ativo" : "Cancelado")
        };
        if (price is decimal amount) lines.Add("Valor previsto: " + amount.ToString("C", Portuguese));
        return PdfReport.Create("Plano de recarga programada", lines);
    }

    private sealed record RechargeSource(Guid ClientUnit, string Client, string Serial, int Months, DateOnly NextDay, int PlanVersion,
        int ClientVersion, int UnitVersion, int AssetVersion, bool Active, bool Contactable);
}
