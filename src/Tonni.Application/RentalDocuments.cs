using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalDocumentInput(Guid Operation, int Version, Guid? ClientId, Guid? OrderId, string? Title, string? Kind);
public sealed record RentalDocumentRow(Guid Id, Guid ClientId, string Client, Guid? OrderId, string? Order, string Number,
    string Title, string Kind, bool Issued, bool Archived, DateTimeOffset Created);
public sealed record RentalDocumentDetail(RentalDocumentRow Row, string Name, int Version, bool Financial);
public sealed record RentalDocumentContent(byte[] Bytes, string Name, string Media);
public sealed record RentalDocumentPage(IReadOnlyList<RentalDocumentRow> Rows, bool More);
public sealed record RentalOrderChoice(Guid Id, Guid ClientId, string Code, string Title);
public sealed record RentalDocumentChoice(Guid Id, bool Issued, string Title);
public sealed record RentalContactChoice(Guid Id, string Name);

public sealed partial class RentalReminders(TonniDb db, Access access, AccessService audit, Product product,
    RentalReminderChannels channels, FileVerification? verifier = null, TimeProvider? clock = null)
{
    public const string Title = "Lembretes e documentos";
    public static IReadOnlyList<string> DocumentKinds { get; } = ["Identificação", "Contrato assinado", "Comprovante financeiro", "Outro documento"];
    public bool MayRead => product.Slug == "locacao" && access.Unit.Can(Permission.Operations);
    public bool MayManage => MayRead && access.Unit.Administrator;
    private bool Finance => access.Unit.Can(Permission.Finance);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WorkOrder> Orders => Local(db.Orders)
        .Where(row => access.Unit.Administrator || row.AssignedId == access.User.Id);
    private IQueryable<RentalClientDocument> Attachments => Local(db.RentalClientDocuments).Where(row =>
        (Finance || !row.Financial) && (row.OrderId != null ? Orders.Any(order => order.Id == row.OrderId && order.ClientUnitId == row.ClientUnitId)
            : access.Unit.Can(Permission.Clients)));
    private IQueryable<ClientUnit> Units => Local(db.ClientUnits).AsNoTracking();

    public void Require(bool manage = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    public Task<ClientOption[]> ClientsAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!access.Unit.Can(Permission.Clients)) return Task.FromResult(Array.Empty<ClientOption>());
        return (from unit in Units join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                where unit.Active orderby client.Name, unit.Id select new ClientOption(unit.Id, client.Name)).ToArrayAsync(ct);
    }

    public async Task<RentalOrderChoice[]> OrdersAsync(Guid? clientId, Guid? selected, CancellationToken ct)
    {
        Require(manage: true);
        var rows = await Orders.Where(row => row.Id == selected || !row.Archived && (!clientId.HasValue || row.ClientUnitId == clientId))
            .OrderByDescending(row => row.Id == selected).ThenByDescending(row => row.Created).Take(200)
            .Select(row => new { row.Id, row.ClientUnitId, row.SequenceNumber, row.Title }).ToArrayAsync(ct);
        return rows.Select(row => new RentalOrderChoice(row.Id, row.ClientUnitId, RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix), row.Title)).ToArray();
    }

    public async Task<RentalDocumentPage> LibraryAsync(string? search, Guid? client, Guid? order, bool archived, int page, CancellationToken ct)
    {
        Require();
        if (order.HasValue && !await Orders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var allowed = StageDocumentCatalog.For(product).Where(item => StageDocuments.CanView(access.Unit, product, item))
            .ToDictionary(item => item.Key, item => item.Kind);
        var keys = allowed.Keys.ToArray();
        var lookup = from unit in Units join person in db.Clients.AsNoTracking() on unit.ClientId equals person.Id
                     select new { unit.Id, person.Name };
        var captured = from row in Attachments.AsNoTracking() join person in lookup on row.ClientUnitId equals person.Id
                       join work in Orders on row.OrderId equals (Guid?)work.Id into related
                       from orderRow in related.DefaultIfEmpty()
                       where row.Archived == archived
                       select new { row.Id, ClientId = row.ClientUnitId, Client = person.Name, row.OrderId,
                           OrderNumber = orderRow == null ? (ushort?)null : orderRow.SequenceNumber, Number = (ushort?)row.SequenceNumber,
                           row.Title, row.Kind, Issued = false, row.Archived, row.Created };
        var issued = from row in Local(db.IssuedStageDocuments).AsNoTracking() join work in Orders on row.OrderId equals work.Id
                     join person in lookup on work.ClientUnitId equals person.Id
                     where keys.Contains(row.Kind)
                     select new { row.Id, ClientId = work.ClientUnitId, Client = person.Name, OrderId = (Guid?)row.OrderId,
                         OrderNumber = (ushort?)work.SequenceNumber, Number = (ushort?)null, Title = row.Name, row.Kind,
                         Issued = true, Archived = false, Created = row.Issued };
        var rows = archived ? captured : captured.Concat(issued);
        if (client.HasValue) rows = rows.Where(row => row.ClientId == client);
        if (order.HasValue) rows = rows.Where(row => row.OrderId == order);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var documentNumber = RecordCode.Parse(term, "DC");
            var orderNumber = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Title.Contains(term) || row.Client.Contains(term) || documentNumber.HasValue && row.Number == documentNumber
                || orderNumber.HasValue && row.OrderNumber == orderNumber);
        }
        var result = await rows.OrderByDescending(row => row.Created).ThenBy(row => row.Id).Skip(Offset(page)).Take(26).ToArrayAsync(ct);
        await RecordAsync(Guid.Empty, "locacao.documentos_consultar", ct);
        return new(result.Take(25).Select(row => new RentalDocumentRow(row.Id, row.ClientId, row.Client, row.OrderId,
            row.OrderNumber is ushort number ? RecordCode.Format(number, RecordCode.OrderPrefix) : null,
            row.Number is ushort sequence ? RecordCode.Format(sequence, "DC") : "", row.Title, row.Issued ? allowed[row.Kind] : row.Kind,
            row.Issued, row.Archived, row.Created)).ToArray(), result.Length > 25);
    }

    public async Task<RentalDocumentDetail> AttachmentAsync(Guid id, CancellationToken ct)
    {
        Require();
        var result = await Attachments.AsNoTracking().Where(row => row.Id == id).Select(row => new { row.Id, row.ClientUnitId, row.OrderId,
            row.Title, row.Kind, row.Name, row.SequenceNumber, row.Created, row.Archived, row.Version, row.Financial }).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        var client = await ClientNameAsync(result.ClientUnitId, ct);
        await RecordAsync(id, "locacao.documento_consultar", ct);
        return new(new(result.Id, result.ClientUnitId, client, result.OrderId, null, RecordCode.Format(result.SequenceNumber, "DC"),
            result.Title, result.Kind, false, result.Archived, result.Created), result.Name, result.Version, result.Financial);
    }

    public async Task<RentalDocumentContent> DownloadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var file = await Attachments.AsNoTracking().Where(row => row.Id == id)
            .Select(row => new { row.Content, row.Name, row.Media }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await RecordAsync(id, "locacao.documento_exportar", ct);
        return new(file.Content, file.Name, file.Media);
    }

    public async Task<Guid> SaveAttachmentAsync(Guid? id, RentalDocumentInput input, Upload? upload, CancellationToken ct)
    {
        Require(manage: true);
        var title = CompanyService.Text(input.Title, "Título", 150);
        var data = id is null ? await ReadFileAsync(upload, ct) : null;
        await LockAsync(ct);
        if (id is Guid key)
        {
            var current = await Attachments.SingleOrDefaultAsync(row => row.Id == key, ct) ?? throw new MissingRecord();
            if (current.Version != input.Version) throw new ConcurrentEdit();
            if (current.Archived || upload is not null) throw new InvalidData("Restaure o documento para editar o título. Um novo arquivo recebe outro registro.");
            current.Title = title;
            current.Version++;
            await RecordAsync(key, "locacao.documento_editar", ct);
            return key;
        }
        var kind = DocumentKind(input.Kind);
        var context = await ResolveSourceAsync(input.ClientId, input.OrderId, null, ct);
        return await AddAttachmentAsync(input.Operation, context.Client, context.Order?.Id, title, kind, data!, ct);
    }

    public async Task ArchiveAttachmentAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Attachments.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (!active && await Local(db.RentalReminders).AnyAsync(item => item.AttachmentId == id
            && item.Completed == null && item.Cancelled == null && item.Delivered == null, ct))
            throw new InvalidData("Desvincule o arquivo dos lembretes abertos antes de arquivar.");
        if (row.Archived != active) return;
        row.Archived = !active;
        row.Version++;
        await RecordAsync(id, active ? "locacao.documento_restaurar" : "locacao.documento_arquivar", ct);
    }

    private string DocumentKind(string? kind)
    {
        if (kind is null || !DocumentKinds.Contains(kind)) throw new InvalidData("Selecione o tipo do documento.");
        if (IsFinancial(kind)) access.Require(Permission.Finance);
        return kind;
    }

    private static bool IsFinancial(string kind) => kind is "Contrato assinado" or "Comprovante financeiro";

    private async Task<Guid> AddAttachmentAsync(Guid operation, Guid client, Guid? order, string title, string kind,
        RentalDocumentContent file, CancellationToken ct, bool persist = true)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique o registro do documento.");
        var stamp = Hash(new { client, order, title, kind, file.Name, Digest = Convert.ToHexString(SHA256.HashData(file.Bytes)) });
        if (await Attachments.AsNoTracking().Where(row => row.Id == operation).Select(row => new { row.AuthorId, row.Submission })
            .SingleOrDefaultAsync(ct) is { } previous)
        {
            if (previous.AuthorId != access.User.Id || previous.Submission != stamp) throw new ConcurrentEdit("Identificador já usado em outro documento.");
            return operation;
        }
        db.RentalClientDocuments.Add(new() { Id = operation, CompanyId = Company, BranchId = Branch, ClientUnitId = client, OrderId = order,
            Title = title, Kind = kind, Financial = IsFinancial(kind), Name = file.Name, Media = file.Media, Content = file.Bytes,
            Submission = stamp, AuthorId = access.User.Id, Created = DateTimeOffset.UtcNow });
        audit.Log(operation, "locacao.documento_anexar");
        if (persist) await db.SaveChangesAsync(ct);
        return operation;
    }

    private async Task<RentalDocumentContent> ReadFileAsync(Upload? upload, CancellationToken ct)
    {
        if (upload is null || upload.Length is < 1 or > WorkService.StageUploadLimit) throw new InvalidData("Anexe um PDF ou uma imagem de até 3 MB.");
        var name = CompanyService.Text(Path.GetFileName(upload.Name.Replace('\\', '/')), "Nome do arquivo", 120);
        var bytes = new byte[(int)upload.Length];
        try { await upload.Content.ReadExactlyAsync(bytes, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O arquivo recebido está incompleto."); }
        var media = FileVerification.MediaType(name, bytes);
        if (media is null || media != "application/pdf" && !media.StartsWith("image/", StringComparison.Ordinal)
            || verifier is null || !await verifier.CleanAsync(bytes, ct)) throw new InvalidData("Anexe um PDF ou uma imagem válida em PNG, JPEG ou WebP.");
        return new(bytes, name, media);
    }

    private Task<string> ClientNameAsync(Guid id, CancellationToken ct) =>
        WorkshopReceivables.ClientNameAsync(db, Company, Branch, id, allowInactive: true, ct);

    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * 25;

    private async Task RecordAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
