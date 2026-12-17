using System.Data;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateQrInput(Guid Operation, string? Contact, string? Email, string? Phone, string? Description);
public sealed record ClimateQrLabel(Guid Equipment, string Code, bool Active, int Version, string? Key, bool CompanyAcceptsRequests);
public sealed record ClimateQrRow(Guid Id, string Code, string Equipment, DateTimeOffset Created, string Status);
public sealed record ClimateQrInbox(IReadOnlyList<ClimateQrRow> Rows, bool HasMore);
public sealed record ClimateQrDetail(ClimateQrRow Row, Guid EquipmentId, string Contact, string? Email, string? Phone,
    string Description, string? Reason, DateTimeOffset? Decided, Guid? Order, int Version);
public sealed record ClimateQrOrderSource(Guid Id, string Code, string Description);

public sealed class ClimateQrRequests(TonniDb db, Access access, AccessService security, Product product, WorkService work,
    IDataProtectionProvider protection)
{
    public const string Path = "/atendimento-qr";
    public const string PublicPath = "/solicitar-atendimento";
    public const string Title = "Solicitações de atendimento por QR";
    public const string Pending = "Pendente";
    public const string Converted = "Convertida em ordem";
    public const string Rejected = "Recusada";
    private const int PageSize = 25;
    private readonly IDataProtector keys = protection.CreateProtector("Tonni.Climatizacao.AtendimentoQr.v1");

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && ClimatePermissions.CanReadClients(unit);

    public async Task<ClimateQrLabel> LabelAsync(Guid equipment, CancellationToken ct)
    {
        Require();
        var asset = await ClimateAssets.FindSnapshotAsync(db, access.CompanyId, access.BranchId, equipment, ct);
        var row = await Links.AsNoTracking().SingleOrDefaultAsync(item => item.EquipmentId == equipment, ct);
        var acceptsRequests = await CompanyAcceptsRequestsAsync(access.CompanyId, ct);
        if (row?.ProtectedKey is not string key || !acceptsRequests)
            return new(equipment, asset.Code, row?.ProtectedKey is not null, row?.Version ?? 0, null, acceptsRequests);
        string? opened;
        try { opened = row.ClientUnitId == asset.ClientUnitId ? keys.Unprotect(key) : null; }
        catch (CryptographicException) { opened = null; }
        await LogAsync(equipment, "clima.atendimento_qr_consultar_etiqueta", ct);
        return new(equipment, asset.Code, true, row.Version, opened, acceptsRequests);
    }

    public async Task SetLabelAsync(Guid equipment, int version, bool enable, CancellationToken ct)
    {
        await LockAsync(ct, lockCompany: true);
        if (enable && !await CompanyAcceptsRequestsAsync(access.CompanyId, ct))
            throw new InvalidData("A empresa suspendeu os pedidos pelo QR. Reative o recebimento antes de emitir uma etiqueta.");
        var row = await Links.SingleOrDefaultAsync(item => item.EquipmentId == equipment, ct);
        var asset = enable ? await ClimateAssets.FindSnapshotAsync(db, access.CompanyId, access.BranchId, equipment, ct) : null;
        if ((row?.Version ?? 0) != version) throw new ConcurrentEdit();
        if (!enable && row?.ProtectedKey is null) return;
        if (row is null)
        {
            row = new() { CompanyId = access.CompanyId, BranchId = access.BranchId, EquipmentId = equipment };
            db.ClimateQrLinks.Add(row);
        }
        else row.Version++;
        if (asset is not null) row.ClientUnitId = asset.ClientUnitId;
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        row.KeyHash = Hash(key);
        row.ProtectedKey = enable ? keys.Protect(key) : null;
        await LogAsync(equipment, enable ? "clima.atendimento_qr_emitir" : "clima.atendimento_qr_suspender", ct);
    }

    public async Task<string> SubmitAsync(string? key, ClimateQrInput input, CancellationToken ct)
    {
        if (product.Slug != "climatizacao" || key is not { Length: 64 } || !key.All(char.IsAsciiHexDigit)) throw new MissingRecord();
        var hash = Hash(key.ToLowerInvariant());
        var link = await PublicLinkAsync(hash, ct);
        await using var tx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockCompanyAsync(db, link.CompanyId, ct, shared: true)
            || !await CompanyAcceptsRequestsAsync(link.CompanyId, ct)) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, link.CompanyId, link.BranchId, ct)) throw new MissingRecord();
        link = await PublicLinkAsync(hash, ct);
        var client = await EligibleClientAsync(link, ct);
        if (client != link.ClientUnitId || !await DbScope.ActiveClientAsync(db, link.CompanyId, link.BranchId, client, ct)) throw new MissingRecord();
        var form = Normalize(input);
        var previous = await db.ClimateQrRequests.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(
            row => row.CompanyId == link.CompanyId && row.BranchId == link.BranchId && row.LinkId == link.Id
                && row.OperationId == form.Operation, ct);
        if (previous is not null)
        {
            if (previous.ClientUnitId != client || previous.Contact != form.Contact || previous.Email != form.Email || previous.Phone != form.Phone
                || previous.Description != form.Description)
                throw new ConcurrentEdit("Esta solicitação já foi enviada. Abra o QR novamente para iniciar outra.");
            return previous.Code();
        }
        var request = new ClimateQrRequest
        {
            CompanyId = link.CompanyId, BranchId = link.BranchId, LinkId = link.Id, ClientUnitId = client,
            OperationId = form.Operation, Contact = form.Contact!, Email = form.Email, Phone = form.Phone,
            Description = form.Description!, Created = DateTimeOffset.UtcNow
        };
        db.ClimateQrRequests.Add(request);
        db.Audit.Add(new Audit { CompanyId = request.CompanyId, BranchId = request.BranchId, EntityId = request.Id,
            ActorId = Guid.Empty, Action = "clima.atendimento_qr_receber", Result = "permitido", Created = request.Created });
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return request.Code();
    }

    public async Task<ClimateQrInbox> ListAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var query = status switch
        {
            Converted => Requests.Where(row => row.OrderId != null),
            Rejected => Requests.Where(row => row.Decided != null && row.OrderId == null),
            "Todas" => Requests,
            _ => Requests.Where(row => row.Decided == null)
        };
        var rows = from request in query.AsNoTracking()
            join link in Links.AsNoTracking() on request.LinkId equals link.Id
            join item in db.Catalog.AsNoTracking() on link.EquipmentId equals item.Id
            select new { Request = request, item.Code };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = CompanyService.Text(search, "Busca", 150);
            var sequence = RecordCode.Parse(term, "SA");
            rows = rows.Where(row => row.Request.SequenceNumber == sequence || row.Code.Contains(term));
        }
        var result = await rows.OrderByDescending(row => row.Request.Created).ThenByDescending(row => row.Request.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(result.Take(PageSize).Select(row => Summary(row.Request, row.Code)).ToArray(), result.Length > PageSize);
    }

    public async Task<ClimateQrDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await (from request in Requests.AsNoTracking()
            join link in Links.AsNoTracking() on request.LinkId equals link.Id
            join equipment in db.Catalog.AsNoTracking() on link.EquipmentId equals equipment.Id
            where request.Id == id
            select new { Request = request, Equipment = equipment }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await LogAsync(id, "clima.atendimento_qr_consultar_solicitacao", ct);
        var found = row.Request;
        return new(Summary(found, row.Equipment.Code), row.Equipment.Id, found.Contact, found.Email, found.Phone,
            found.Description, found.Reason, found.Decided, found.OrderId, found.Version);
    }

    public async Task<Guid> AcceptAsync(Guid id, int version, DateOnly due, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Requests.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (due == default) throw new InvalidData("Informe o prazo de atendimento.");
        if (row.OrderId is Guid existing && await db.Orders.AsNoTracking()
            .AnyAsync(order => order.Id == existing && order.Due == WorkService.DueAt(due), ct)) return existing;
        RequirePending(row, version);
        var equipment = await Links.Where(item => item.Id == row.LinkId).Select(item => item.EquipmentId).SingleAsync(ct);
        var asset = await ClimateAssets.FindSnapshotAsync(db, access.CompanyId, access.BranchId, equipment, ct);
        if (asset.ClientUnitId != row.ClientUnitId) throw new InvalidData("O vínculo do equipamento mudou desde o pedido. Revise a solicitação.");
        var order = await work.CreateAsync(new($"Atendimento pelo QR {row.Code()}", row.ClientUnitId, null, due, equipment), ct);
        row.OrderId = order;
        await DecideAsync(row, "clima.atendimento_qr_converter", ct);
        return order;
    }

    public async Task RejectAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Requests.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var text = CompanyService.Text(reason, "Motivo da recusa", 300);
        if (row.Decided.HasValue && row.OrderId is null && row.Reason == text) return;
        RequirePending(row, version);
        row.Reason = text;
        await DecideAsync(row, "clima.atendimento_qr_recusar", ct);
    }

    internal static async Task<ClimateQrOrderSource?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct)
    {
        var row = await db.ClimateQrRequests.AsNoTracking().SingleOrDefaultAsync(item => item.CompanyId == order.CompanyId
            && item.BranchId == order.BranchId && item.OrderId == order.Id, ct);
        return row is null ? null : new(row.Id, row.Code(), row.Description);
    }

    private IQueryable<ClimateQrLink> Links => db.ClimateQrLinks.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<ClimateQrRequest> Requests => db.ClimateQrRequests.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private async Task<bool> CompanyAcceptsRequestsAsync(Guid company, CancellationToken ct) =>
        await db.ClimateCompanyProfiles.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company)
            .Select(row => (bool?)row.AcceptQrServiceRequests).SingleOrDefaultAsync(ct) ?? true;

    private async Task<ClimateQrLink> PublicLinkAsync(string hash, CancellationToken ct) =>
        await db.ClimateQrLinks.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(row => row.KeyHash == hash && row.ProtectedKey != null, ct) ?? throw new MissingRecord();

    private async Task<Guid> EligibleClientAsync(ClimateQrLink link, CancellationToken ct) =>
        await (from equipment in db.ClimateEquipment.IgnoreQueryFilters().AsNoTracking()
            join catalog in db.Catalog.IgnoreQueryFilters() on new { equipment.CompanyId, equipment.BranchId, equipment.Id }
                equals new { catalog.CompanyId, catalog.BranchId, catalog.Id }
            join room in db.ClimateRooms.IgnoreQueryFilters() on new { equipment.CompanyId, equipment.BranchId, Id = equipment.RoomId }
                equals new { room.CompanyId, room.BranchId, room.Id }
            join place in db.ClimatePlaces.IgnoreQueryFilters() on new { room.CompanyId, room.BranchId, Id = room.PlaceId }
                equals new { place.CompanyId, place.BranchId, Id = (Guid?)place.Id }
            join model in db.ClimateModels.IgnoreQueryFilters() on new { equipment.CompanyId, equipment.BranchId, Id = equipment.ModelId }
                equals new { model.CompanyId, model.BranchId, model.Id }
            where equipment.Id == link.EquipmentId && equipment.CompanyId == link.CompanyId && equipment.BranchId == link.BranchId
                && catalog.Active && room.Active && place.Active && model.Active
            select (Guid?)place.ClientUnitId).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private void Require()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private async Task LockAsync(CancellationToken ct, bool lockCompany = false)
    {
        Require();
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("A operação de QR exige uma transação.");
        if (lockCompany && !await DbScope.LockCompanyAsync(db, access.CompanyId, ct, shared: true)) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private static ClimateQrInput Normalize(ClimateQrInput form)
    {
        if (form.Operation == Guid.Empty) throw new InvalidData("Abra a etiqueta QR novamente para iniciar a solicitação.");
        var email = string.IsNullOrWhiteSpace(form.Email) ? null : CompanyService.Text(form.Email, "E-mail", 254);
        if (email is not null && (!MailAddress.TryCreate(email, out var parsed) || parsed.Address != email))
            throw new InvalidData("Informe um e-mail válido.");
        var phone = string.IsNullOrWhiteSpace(form.Phone) ? null : CompanyService.Text(form.Phone, "Telefone", 30);
        if (phone is not null && (phone.Count(char.IsAsciiDigit) is < 10 or > 15
            || phone.Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '+' or '-' or '(' or ')'))))
            throw new InvalidData("Informe um telefone válido, com DDD.");
        if (email is null && phone is null) throw new InvalidData("Informe um telefone ou e-mail para contato.");
        return form with { Contact = CompanyService.Text(form.Contact, "Nome", 150), Email = email, Phone = phone,
            Description = CompanyService.Text(form.Description, "Descrição", 2000) };
    }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static ClimateQrRow Summary(ClimateQrRequest row, string equipment) => new(row.Id, row.Code(), equipment, row.Created,
        row.Decided is null ? Pending : row.OrderId.HasValue ? Converted : Rejected);

    private static void RequirePending(ClimateQrRequest row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Decided.HasValue) throw new InvalidData("Esta solicitação já foi decidida.");
    }

    private Task DecideAsync(ClimateQrRequest row, string action, CancellationToken ct)
    {
        row.Decided = DateTimeOffset.UtcNow;
        row.DecidedBy = access.User.Id;
        row.Version++;
        return LogAsync(row.Id, action, ct);
    }

    private Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        security.Log(id, action);
        return db.SaveChangesAsync(ct);
    }
}
