using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopInboundInvoiceRow(Guid Id, ushort Number, string AccessKey, string Protocol, string Environment,
    string SenderName, string SenderCnpj, string RecipientCnpj, DateOnly IssuedOn, decimal Total, DateTimeOffset ImportedAt,
    Guid ImportedBy, DateTimeOffset? ReviewedAt, Guid? ReviewedBy, bool Archived, Guid? PurchaseId, string? Note, int Version)
{
    public string Origin => "Manual";
    public string Code => RecordCode.Format(Number, "NI");
    public string Status => Archived ? "Arquivada" : ReviewedAt.HasValue ? "Conferida" : "Em revisão";
    public string EnvironmentName => Environment == "1" ? "Produção" : "Homologação";
}

public sealed record WorkshopInboundInvoicePage(IReadOnlyList<WorkshopInboundInvoiceRow> Rows, bool More);
public sealed record WorkshopInboundInvoiceDetail(WorkshopInboundInvoiceRow Note, IReadOnlyList<WorkshopInboundInvoiceLine> Items,
    string ImportedByName, string? ReviewedByName);
public sealed record WorkshopInboundReview(int Version, Guid? PurchaseId, string? Note);
public sealed record WorkshopInboundPurchase(Guid Id, ushort Number, DateOnly Day, string Supplier, string Status)
{
    public string Code => RecordCode.Format(Number, WorkshopPurchasing.Prefix);
}

public sealed class WorkshopInboundInvoices(TonniDb db, Access access, AccessService audit, Product product, FiscalDocuments fiscal)
{
    public const string Title = "Importações de NF-e";
    public const string Path = "/fiscal/importacoes";
    public const int PageSize = 25;
    public bool CanManage => product.Slug == "extintores" && FiscalDocuments.CanManage(access.Unit);
    public static IReadOnlyList<string> Statuses { get; } = ["Em revisão", "Conferida", "Arquivada"];
    private IQueryable<WorkshopInboundInvoice> Scoped => db.WorkshopInboundInvoices.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WorkshopPurchase> Purchases => db.WorkshopPurchases.AsNoTracking().Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require()
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        fiscal.Require();
    }

    public async Task<WorkshopInboundInvoicePage> BrowseAsync(string? search, string? status, string? environment, string? origin,
        DateOnly? from, DateOnly? to, int page, CancellationToken ct)
    {
        Require();
        if (from > to) throw new InvalidData("A data inicial deve ser anterior ou igual à data final.");
        var rows = Scoped.AsNoTracking();
        rows = status switch
        {
            null or "" => rows,
            "Em revisão" => rows.Where(row => !row.Archived && row.ReviewedAt == null),
            "Conferida" => rows.Where(row => !row.Archived && row.ReviewedAt != null),
            "Arquivada" => rows.Where(row => row.Archived),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        if (environment is { Length: > 0 })
        {
            if (environment is not ("1" or "2")) throw new InvalidData("Selecione um ambiente válido.");
            rows = rows.Where(row => row.Environment == environment);
        }
        if (origin is not (null or "" or "Manual")) throw new InvalidData("Selecione uma origem válida.");
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var document = term.Replace(".", "").Replace("/", "").Replace("-", "");
            var code = RecordCode.Parse(term, "NI");
            rows = rows.Where(row => row.SequenceNumber == code || row.SenderName.Contains(term) || row.AccessKey.Contains(term) || row.Protocol.Contains(term)
                || document.Length > 0 && row.SenderCnpj.Contains(document));
        }
        if (from.HasValue) rows = rows.Where(row => row.IssuedOn >= from);
        if (to.HasValue) rows = rows.Where(row => row.IssuedOn <= to);
        var result = await Rows(rows.OrderByDescending(row => row.IssuedOn).ThenByDescending(row => row.ImportedAt)
            .ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)).ToArrayAsync(ct);
        await LogAsync(access.BranchId, "listar", ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize);
    }

    public async Task<WorkshopInboundInvoiceDetail> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var source = Scoped.AsNoTracking().Where(row => row.Id == id);
        var note = await Rows(source).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var result = await source.Select(row => new
        {
            row.ItemsJson,
            ImportedBy = db.Accounts.Where(person => person.Id == row.ImportedBy).Select(person => person.Name).FirstOrDefault(),
            ReviewedBy = db.Accounts.Where(person => person.Id == row.ReviewedBy).Select(person => person.Name).FirstOrDefault()
        }).SingleAsync(ct);
        await LogAsync(id, "consultar", ct);
        return new(note, JsonSerializer.Deserialize<WorkshopInboundInvoiceLine[]>(result.ItemsJson) ?? [],
            result.ImportedBy ?? "Usuário da filial", result.ReviewedBy);
    }

    public async Task<byte[]> DownloadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var result = await Scoped.AsNoTracking().Where(row => row.Id == id).Select(row => row.Xml).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        await LogAsync(id, "baixar_xml", ct);
        return result;
    }

    public async Task<Guid> ImportAsync(byte[] bytes, CancellationToken ct)
    {
        Require();
        var doc = WorkshopInboundInvoiceXml.Read(bytes);
        var fingerprint = Convert.ToHexString(SHA256.HashData(bytes));
        await LockAsync(ct);
        var issuer = await fiscal.IssuerAsync(ct);
        if (issuer.Version == 0) throw new InvalidData("Configure o CNPJ fiscal da filial antes de importar uma NF-e.");
        if (doc.RecipientCnpj != issuer.Cnpj) throw new InvalidData("O CNPJ destinatário precisa corresponder à filial em uso.");
        var previous = await Scoped.AsNoTracking().Where(row => row.AccessKey == doc.Key && row.Environment == doc.Environment)
            .Select(row => new { row.Id, row.Fingerprint }).SingleOrDefaultAsync(ct);
        if (previous is not null)
        {
            if (previous.Fingerprint != fingerprint) throw new ConcurrentEdit("Já existe outro arquivo com esta chave e ambiente na filial.");
            return previous.Id;
        }

        var last = await Scoped.MaxAsync(row => (ushort?)row.SequenceNumber, ct);
        if (last == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de registros de importação.");
        var note = new WorkshopInboundInvoice
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, ImportedBy = access.User.Id,
            SequenceNumber = (ushort)((last ?? 0) + 1),
            ImportedAt = DateTimeOffset.UtcNow, AccessKey = doc.Key, Protocol = doc.Protocol, Environment = doc.Environment,
            SenderName = doc.SenderName, SenderCnpj = doc.SenderCnpj, RecipientCnpj = doc.RecipientCnpj,
            IssuedOn = doc.IssuedOn, Total = doc.Total, ItemsJson = JsonSerializer.Serialize(doc.Items),
            Fingerprint = fingerprint, Xml = bytes
        };
        db.WorkshopInboundInvoices.Add(note);
        await LogAsync(note.Id, "importar", ct);
        return note.Id;
    }

    public async Task<IReadOnlyList<WorkshopInboundPurchase>> PurchaseChoicesAsync(WorkshopInboundInvoiceRow note,
        string? search, CancellationToken ct)
    {
        Require();
        if (note.Environment != "1") return [];
        var matches = MatchingPurchases(note.SenderCnpj, note.PurchaseId);
        var term = CompanyService.Text(search, "Busca de compra", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, WorkshopPurchasing.Prefix);
            matches = matches.Where(row => row.Id == note.PurchaseId || row.SequenceNumber == code || row.SupplierName.Contains(term));
        }
        return await matches.OrderByDescending(row => row.Id == note.PurchaseId).ThenByDescending(row => row.OrderedOn)
            .ThenByDescending(row => row.SequenceNumber).Take(40)
            .Select(row => new WorkshopInboundPurchase(row.Id, row.SequenceNumber, row.OrderedOn, row.SupplierName, row.Status)).ToArrayAsync(ct);
    }

    public async Task ReviewAsync(Guid id, WorkshopInboundReview input, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Scoped.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Archived) throw new InvalidData("Restaure a importação antes de editar a conferência.");
        if (input.PurchaseId is Guid purchase)
        {
            if (row.Environment != "1") throw new InvalidData("Uma NF-e de homologação fica disponível apenas para conferência.");
            if (row.PurchaseId != purchase && !await MatchingPurchases(row.SenderCnpj, null).AnyAsync(item => item.Id == purchase, ct))
                throw new InvalidData("Selecione uma compra ativa deste fornecedor na filial em uso.");
        }
        var note = CompanyService.Text(input.Note, "Observação", 350, false);
        row.Note = note.Length > 0 ? note : null;
        row.PurchaseId = input.PurchaseId;
        row.ReviewedBy = access.User.Id;
        row.ReviewedAt = DateTimeOffset.UtcNow;
        row.Version++;
        await LogAsync(id, "conferir", ct);
    }

    public async Task SetArchivedAsync(Guid id, int version, bool archived, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Scoped.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Archived == archived) return;
        row.Archived = archived;
        row.Version++;
        await LogAsync(id, archived ? "arquivar" : "restaurar", ct);
    }

    public async Task<IReadOnlyList<WorkshopInboundInvoiceRow>> ForPurchaseAsync(Guid id, CancellationToken ct)
    {
        Require();
        var notes = await Rows(Scoped.AsNoTracking().Where(row => row.PurchaseId == id)
            .OrderByDescending(row => row.IssuedOn).ThenByDescending(row => row.SequenceNumber).Take(PageSize)).ToArrayAsync(ct);
        if (notes.Length > 0) await LogAsync(id, "compra_consultar", ct);
        return notes;
    }

    private IQueryable<WorkshopPurchase> MatchingPurchases(string sender, Guid? current)
    {
        var suppliers = db.WorkshopSuppliers.AsNoTracking()
            .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.TaxId == sender);
        return Purchases.Where(row => row.Id == current || row.Status != WorkshopPurchasing.Cancelled
            && suppliers.Any(supplier => supplier.Id == row.SupplierId));
    }

    private static IQueryable<WorkshopInboundInvoiceRow> Rows(IQueryable<WorkshopInboundInvoice> query) =>
        query.Select(row => new WorkshopInboundInvoiceRow(row.Id, row.SequenceNumber, row.AccessKey, row.Protocol, row.Environment, row.SenderName,
            row.SenderCnpj, row.RecipientCnpj, row.IssuedOn, row.Total, row.ImportedAt, row.ImportedBy, row.ReviewedAt, row.ReviewedBy,
            row.Archived, row.PurchaseId, row.Note, row.Version));

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, "oficina.nfe_importacao_" + action);
        await db.SaveChangesAsync(ct);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
