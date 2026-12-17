using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopAttachmentInput(Guid Operation, Guid Order, Guid? Appointment, string? Description, Guid? DeliveryStop = null);
public sealed record WorkshopAttachmentChange(string? Description, int Version, bool Archived);
public sealed record WorkshopAttachmentChoice(Guid Id, string Label);
public sealed record WorkshopAttachmentSources(Guid Order, string Label, IReadOnlyList<WorkshopAttachmentChoice> Appointments,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WorkshopAttachmentChoice>? Deliveries = null);
public sealed record WorkshopAttachmentRow(Guid Id, ushort Number, Guid Order, ushort OrderNumber, string OrderTitle, Guid? Appointment,
    string FileName, string MediaType, int Length, string Description, bool Archived, DateTimeOffset Created, string Author, bool MayEdit, int Version)
{
    public string Code => RecordCode.Format(Number, "AX");
    public string OrderCode => RecordCode.Format(OrderNumber, RecordCode.OrderPrefix);
    public string Origin { get; init; } = Appointment.HasValue ? "Agenda da ordem" : "Ordem de serviço";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? DeliveryStop { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? DeliveryRoute { get; init; }
    public bool Image => MediaType.StartsWith("image/", StringComparison.Ordinal);
}
public sealed record WorkshopAttachmentPage(IReadOnlyList<WorkshopAttachmentRow> Rows, bool More);
public sealed record WorkshopAttachmentContent(string FileName, string MediaType, bool Image, byte[] Data);

public sealed class OrderAttachments(TonniDb db, Access access, AccessService audit, WorkService work, Product product,
    IObjectStore storage, FileVerification verifier)
{
    public const string Path = "/anexos";
    public const int Limit = 3 * 1024 * 1024;
    private const int PageSize = 25;
    public bool IsWater => product.Slug == "agua-e-gas";
    private string ActionPrefix => IsWater ? "agua.anexo_" : "oficina.anexo_";

    public void Require()
    {
        if (!IsWater && product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    private IQueryable<WorkshopAttachment> Scoped => db.OrderAttachments.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WorkOrder> Orders => work.Visible();
    private IQueryable<ExtinguisherAppointment> Appointments => db.ExtinguisherAppointments.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<WaterDeliveryStop> Deliveries => from stop in db.WaterDeliveryStops.AsNoTracking()
        join route in db.WaterDeliveryRoutes.AsNoTracking() on new { stop.CompanyId, stop.BranchId, Id = stop.RouteId }
            equals new { route.CompanyId, route.BranchId, route.Id }
        where stop.CompanyId == access.CompanyId && stop.BranchId == access.BranchId && route.Dispatched != null
        select stop;

    public async Task<WorkshopAttachmentPage> BrowseAsync(string? search, string? origin, Guid? order, bool archived, int page, CancellationToken ct)
    {
        Require();
        var orders = Orders.AsNoTracking();
        if (order is Guid id)
        {
            orders = orders.Where(row => row.Id == id);
            if (!await orders.AnyAsync(ct)) throw new MissingRecord();
        }
        var rows = from attachment in Scoped.AsNoTracking()
                   join item in orders on attachment.OrderId equals item.Id
                   where attachment.Archived == archived
                   select new { Attachment = attachment, Order = item };
        rows = origin switch
        {
            null or "" => rows,
            "pedido" when IsWater => rows.Where(row => row.Attachment.DeliveryStopId == null),
            "entrega" when IsWater => rows.Where(row => row.Attachment.DeliveryStopId != null),
            "ordem" when !IsWater => rows.Where(row => row.Attachment.AppointmentId == null),
            "agenda" when !IsWater => rows.Where(row => row.Attachment.AppointmentId != null),
            _ => throw new InvalidData("Selecione uma origem válida.")
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "AX");
            var orderNumber = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(item => item.Attachment.Number == number || item.Order.SequenceNumber == orderNumber
                || item.Attachment.FileName.Contains(term) || item.Attachment.Description.Contains(term) || item.Order.Title.Contains(term));
        }
        var result = await rows.OrderByDescending(item => item.Attachment.Created).ThenBy(item => item.Attachment.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(item => new { item.Attachment, item.Order.SequenceNumber, item.Order.Title,
                Author = db.Accounts.Where(actor => actor.Id == item.Attachment.ActorId).Select(actor => actor.Name).FirstOrDefault() })
            .ToArrayAsync(ct);
        audit.Log(order ?? Guid.Empty, ActionPrefix + "listar");
        await db.SaveChangesAsync(ct);
        return new(result.Take(PageSize).Select(item => Describe(item.Attachment, item.SequenceNumber, item.Title, item.Author)).ToArray(),
            result.Length > PageSize);
    }

    public async Task<WorkshopAttachmentRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var found = await (from row in Scoped.AsNoTracking()
                           join order in Orders.AsNoTracking() on row.OrderId equals order.Id
                           where row.Id == id
                           select new { Row = row, order.SequenceNumber, order.Title,
                               Author = db.Accounts.Where(account => account.Id == row.ActorId).Select(account => account.Name).FirstOrDefault() })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, ActionPrefix + "consultar");
        await db.SaveChangesAsync(ct);
        var attachment = Describe(found.Row, found.SequenceNumber, found.Title, found.Author);
        if (IsWater && found.Row.DeliveryStopId is Guid stop)
        {
            var route = await Deliveries.Where(row => row.Id == stop && row.OrderId == found.Row.OrderId)
                .Select(row => (Guid?)row.RouteId).SingleOrDefaultAsync(ct);
            attachment = attachment with { DeliveryRoute = route };
        }
        return attachment;
    }

    public async Task<IReadOnlyList<WorkshopAttachmentChoice>> FindOrdersAsync(string? search, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Ordem", 150, false);
        var number = RecordCode.Parse(term, RecordCode.OrderPrefix);
        var rows = await Orders.AsNoTracking().Where(row => !row.Archived
            && (term == "" || row.SequenceNumber == number || row.Title.Contains(term)))
            .OrderByDescending(row => row.Created).ThenBy(row => row.Id).Take(50)
            .Select(row => new { row.Id, row.SequenceNumber, row.Title }).ToArrayAsync(ct);
        return rows.Select(row => new WorkshopAttachmentChoice(row.Id, Label(row.SequenceNumber, row.Title))).ToArray();
    }

    public async Task<WorkshopAttachmentSources> SourcesAsync(Guid order, CancellationToken ct)
    {
        Require();
        var info = await Orders.AsNoTracking().Where(row => row.Id == order && !row.Archived)
            .Select(row => new { row.Title, row.SequenceNumber }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (IsWater)
        {
            var deliveries = await (from stop in Deliveries
                join route in db.WaterDeliveryRoutes.AsNoTracking() on new { stop.CompanyId, stop.BranchId, Id = stop.RouteId }
                    equals new { route.CompanyId, route.BranchId, route.Id }
                where stop.OrderId == order
                orderby route.Day descending, route.SequenceNumber, stop.Position
                select new { stop.Id, route.Day, route.SequenceNumber, stop.Position }).Take(100).ToArrayAsync(ct);
            return new(order, Label(info.SequenceNumber, info.Title), [], deliveries.Select(row => new WorkshopAttachmentChoice(row.Id,
                $"{RecordCode.Format(row.SequenceNumber, WaterDeliveryRouting.Prefix)} · {row.Day:dd/MM/yyyy} · Parada {row.Position}")).ToArray());
        }
        var dates = await Appointments.Where(row => row.OrderId == order)
            .OrderByDescending(row => row.Day).ThenBy(row => row.StartMinute).ThenBy(row => row.Id).Take(100)
            .Select(row => new { row.Id, row.Kind, row.Day, Cancelled = row.Cancelled != null }).ToArrayAsync(ct);
        return new(order, Label(info.SequenceNumber, info.Title), dates.Select(row => new WorkshopAttachmentChoice(row.Id,
            $"{row.Kind} · {row.Day:dd/MM/yyyy}" + (row.Cancelled ? " · Cancelado" : ""))).ToArray());
    }

    public async Task<Guid> CreateAsync(WorkshopAttachmentInput input, Upload upload, CancellationToken ct)
    {
        Require();
        if (input.Operation == Guid.Empty || input.Order == Guid.Empty)
            throw new InvalidData(IsWater ? "Identifique o anexo e o pedido." : "Identifique o anexo e a ordem.");
        if (IsWater ? input.Appointment.HasValue : input.DeliveryStop.HasValue)
            throw new InvalidData("Selecione uma origem disponível para o anexo.");
        var (name, bytes, media) = await ValidateAsync(upload, ct);
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        var description = CompanyService.Text(input.Description, "Descrição", 500, false);
        await LockAsync(ct);
        var order = await Orders.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Order && !row.Archived, ct) ?? throw new MissingRecord();
        var prior = await Scoped.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (prior is not null)
        {
            if (prior.OrderId != order.Id || prior.AppointmentId != input.Appointment || prior.DeliveryStopId != input.DeliveryStop
                || prior.ActorId != access.User.Id
                || prior.FileName != name || prior.Digest != digest || prior.Description != description || prior.Archived)
                throw new ConcurrentEdit();
            return prior.Id;
        }
        if (input.Appointment is Guid appointment && !await Appointments.AnyAsync(row => row.Id == appointment && row.OrderId == order.Id, ct))
            throw new InvalidData("Selecione um compromisso desta ordem.");
        if (input.DeliveryStop is Guid stop && !await Deliveries.AnyAsync(row => row.Id == stop && row.OrderId == order.Id, ct))
            throw new InvalidData("Selecione uma parada despachada deste pedido.");
        var last = await Scoped.MaxAsync(row => (ushort?)row.Number, ct) ?? 0;
        if (last == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de anexos.");
        var folder = IsWater ? "anexos-pedido" : "anexos-oficina";
        var data = new WorkshopAttachment { Id = input.Operation, CompanyId = order.CompanyId, BranchId = order.BranchId,
            OrderId = order.Id, AppointmentId = input.Appointment, DeliveryStopId = input.DeliveryStop,
            ActorId = access.User.Id, Created = DateTimeOffset.UtcNow,
            Number = (ushort)(last + 1), FileName = name, MediaType = media, Length = bytes.Length, Description = description, Digest = digest,
            ObjectKey = $"{order.CompanyId:N}/{order.BranchId:N}/{folder}/{input.Operation:N}/{digest}" };
        await storage.PutAsync(data.ObjectKey, bytes, media, ct);
        try
        {
            db.OrderAttachments.Add(data);
            audit.Log(data.Id, ActionPrefix + "criar");
            await SaveAsync(ct);
        }
        catch
        {
            try { await storage.DeleteAsync(data.ObjectKey, CancellationToken.None); }
            catch (Amazon.Runtime.AmazonServiceException) { /* An unreferenced object remains private. */ }
            throw;
        }
        return data.Id;
    }

    public async Task EditAsync(Guid id, WorkshopAttachmentChange input, CancellationToken ct)
    {
        Require();
        var description = CompanyService.Text(input.Description, "Descrição", 500, false);
        await LockAsync(ct);
        var orders = Orders;
        var row = await Scoped.SingleOrDefaultAsync(item => item.Id == id && orders.Any(order => order.Id == item.OrderId), ct) ?? throw new MissingRecord();
        if (!MayEdit(row)) throw new AccessDenied();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Description != description) audit.Log(id, ActionPrefix + "editar");
        if (row.Archived != input.Archived) audit.Log(id, input.Archived ? ActionPrefix + "arquivar" : ActionPrefix + "restaurar");
        if (row.Description == description && row.Archived == input.Archived) return;
        row.Description = description;
        row.Archived = input.Archived;
        row.Version++;
        await SaveAsync(ct);
    }

    public async Task<WorkshopAttachmentContent> DownloadAsync(Guid id, bool preview, CancellationToken ct)
    {
        Require();
        var orders = Orders.AsNoTracking();
        var row = await Scoped.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id && !item.Archived
            && orders.Any(order => order.Id == item.OrderId), ct) ?? throw new MissingRecord();
        var image = row.MediaType.StartsWith("image/", StringComparison.Ordinal);
        if (preview && !image) throw new MissingRecord();
        var bytes = await storage.GetAsync(row.ObjectKey, ct) ?? throw new MissingRecord();
        if (bytes.Length != row.Length || Convert.ToHexString(SHA256.HashData(bytes)) != row.Digest) throw new MissingRecord();
        audit.Log(id, preview ? ActionPrefix + "prever" : ActionPrefix + "baixar");
        await db.SaveChangesAsync(ct);
        return new(row.FileName, row.MediaType, image, bytes);
    }

    private async Task<(string Name, byte[] Bytes, string Media)> ValidateAsync(Upload upload, CancellationToken ct)
    {
        if (upload.Length is < 1 or > Limit) throw new InvalidData("Selecione um arquivo de até 3 MB.");
        var name = CompanyService.Text(System.IO.Path.GetFileName(upload.Name.Replace('\\', '/')), "Nome do arquivo", 120);
        if (name.Any(char.IsControl)) throw new InvalidData("Informe um nome de arquivo válido.");
        var bytes = new byte[(int)upload.Length];
        try { await upload.Content.ReadExactlyAsync(bytes, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O arquivo foi recebido incompleto."); }
        var excess = new byte[1];
        if (await upload.Content.ReadAsync(excess, ct) != 0) throw new InvalidData("O tamanho do arquivo não confere.");
        var media = FileVerification.MediaType(name, bytes) ?? throw new InvalidData("Envie um PNG, JPEG, WebP, PDF, TXT ou CSV válido.");
        if (!await verifier.CleanAsync(bytes, ct)) throw new InvalidData("A verificação do anexo impediu o envio.");
        return (name, bytes, media);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var membership = await db.Memberships.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.AccountId == access.User.Id && row.Active).Select(row => new { row.Role, row.Permissions }).SingleOrDefaultAsync(ct);
        if (membership is null || membership.Role != access.Unit.Role || !membership.Permissions.Contains(Permission.Operations))
            throw new AccessDenied();
    }

    private WorkshopAttachmentRow Describe(WorkshopAttachment row, ushort number, string title, string? author) =>
        new(row.Id, row.Number, row.OrderId, number, title, row.AppointmentId, row.FileName, row.MediaType, row.Length, row.Description,
            row.Archived, row.Created, author ?? "Usuário da filial", MayEdit(row), row.Version)
        {
            DeliveryStop = row.DeliveryStopId,
            Origin = IsWater ? (row.DeliveryStopId.HasValue ? "Parada da rota" : "Pedido")
                : row.AppointmentId.HasValue ? "Agenda da ordem" : "Ordem de serviço"
        };

    private bool MayEdit(WorkshopAttachment row) => access.Unit.Administrator || row.ActorId == access.User.Id;
    private static string Label(ushort number, string title) => $"{RecordCode.Format(number, RecordCode.OrderPrefix)} · {title}";

    private async Task SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit(); }
    }
}
