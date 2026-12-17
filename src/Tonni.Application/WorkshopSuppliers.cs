using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopSupplierInput(string? Name, string? TaxId = null, string? Category = null, string? Phone = null, string? WhatsApp = null,
    string? Email = null, string? City = null, string? Address = null, string? Note = null, int Version = 0);
public sealed record WorkshopSupplierOption(Guid Id, string Name);
public sealed record RentalSupplierCounts(int Total, int Active, int Inactive, int? WithOpenPurchase);
public sealed record RentalSupplierDirectory(IReadOnlyList<WorkshopSupplier> Items, RentalSupplierCounts Counts, bool More);

public sealed class WorkshopSuppliers(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string All = "todos";
    public const string Active = "ativos";
    public const string Inactive = "inativos";
    public const string WithOpenPurchase = "compras-abertas";
    public bool IsRental => product.Slug == "locacao";
    public bool MayManage => access.Unit.Administrator;
    public bool MayReadOpenPurchases => IsRental && RentalPurchasing.CanRead(access.Unit);

    public void Require(bool manage = false)
    {
        if (product.Slug is not ("extintores" or "locacao")) throw new MissingRecord();
        if (!IsRental || !access.Unit.Can(Permission.Finance)) access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<WorkshopSupplier> InBranch => db.WorkshopSuppliers.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<Guid> SuppliersWithOpenPurchase => RentalPurchasing.Open(db.RentalPurchases.AsNoTracking())
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId).Select(row => row.SupplierId);

    public async Task<IReadOnlyList<WorkshopSupplier>> ListAsync(string? search, bool archived, int page, int size, CancellationToken ct)
    {
        Require();
        var rows = SearchInBranch(search).Where(row => row.Active != archived);
        var limit = Math.Clamp(size, 1, 100);
        return await OrderPage(rows, page, limit).Take(limit).ToListAsync(ct);
    }

    public async Task<RentalSupplierDirectory> RentalDirectoryAsync(string? search, string? status, int page, int size, CancellationToken ct)
    {
        Require();
        if (!IsRental) throw new MissingRecord();
        if (status == WithOpenPurchase && !MayReadOpenPurchases) throw new AccessDenied();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared: true)) throw new MissingRecord();
        var matching = SearchInBranch(search);
        var openSuppliers = SuppliersWithOpenPurchase;
        var filtered = status switch
        {
            All => matching,
            null or "" or Active => matching.Where(row => row.Active),
            Inactive => matching.Where(row => !row.Active),
            WithOpenPurchase => matching.Where(row => openSuppliers.Contains(row.Id)),
            _ => throw new InvalidData("Selecione uma situação válida para os fornecedores.")
        };
        var aggregate = await matching.GroupBy(_ => 1).Select(group => new { Total = group.Count(), Active = group.Count(row => row.Active) })
            .SingleOrDefaultAsync(ct);
        var total = aggregate?.Total ?? 0;
        var active = aggregate?.Active ?? 0;
        int? open = MayReadOpenPurchases ? await matching.CountAsync(row => openSuppliers.Contains(row.Id), ct) : null;
        var limit = Math.Clamp(size, 1, 100);
        var rows = await OrderPage(filtered, page, limit).Take(limit + 1).ToListAsync(ct);
        audit.Log(Guid.Empty, "locacao.fornecedores_consultar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(limit).ToArray(), new(total, active, total - active, open), rows.Count > limit);
    }

    public async Task<bool> HasOpenPurchaseAsync(Guid id, CancellationToken ct)
    {
        Require();
        if (!MayReadOpenPurchases) return false;
        var hasOpen = await SuppliersWithOpenPurchase.ContainsAsync(id, ct);
        audit.Log(id, "locacao.fornecedor_compras_consultar");
        await db.SaveChangesAsync(ct);
        return hasOpen;
    }

    private IQueryable<WorkshopSupplier> SearchInBranch(string? search)
    {
        var rows = InBranch;
        var text = CompanyService.Text(search, "Busca", 150, false);
        var digits = text.All(character => char.IsAsciiDigit(character) || char.IsWhiteSpace(character) || character is '.' or '/' or '-')
            ? string.Concat(text.Where(char.IsAsciiDigit)) : "";
        if (text.Length > 0)
            rows = rows.Where(row => row.Name.Contains(text) || row.Category.Contains(text) || row.City.Contains(text)
                || (digits.Length > 0 && row.TaxId != null && row.TaxId.Contains(digits)));
        return rows;
    }

    private static IQueryable<WorkshopSupplier> OrderPage(IQueryable<WorkshopSupplier> rows, int page, int size) =>
        rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * size);

    public async Task<WorkshopSupplier> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await InBranch.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<WorkshopSupplierOption>> OptionsAsync(CancellationToken ct)
    {
        Require();
        return await InBranch.Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new WorkshopSupplierOption(row.Id, row.Name)).ToListAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopSupplierInput input, CancellationToken ct)
    {
        Require(manage: true);
        var details = NormalizeDetails(input);
        await LockAsync(ct);
        var row = id.HasValue ? await LoadAsync(id.Value, ct) : new WorkshopSupplier { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active) throw new InvalidData("Restaure o fornecedor antes de editar.");
            if (!IsRental && row.TaxId != details.TaxId && await db.WorkshopInboundInvoices.AnyAsync(note => note.CompanyId == row.CompanyId
                && note.BranchId == row.BranchId && db.WorkshopPurchases.Any(purchase => purchase.CompanyId == row.CompanyId
                    && purchase.BranchId == row.BranchId && purchase.SupplierId == row.Id && purchase.Id == note.PurchaseId), ct))
                throw new InvalidData("Desvincule as NF-e recebidas das compras do fornecedor antes de alterar seu documento.");
            row.Version++;
        }
        else db.WorkshopSuppliers.Add(row);
        row.Name = details.Name!;
        row.TaxId = details.TaxId;
        row.Category = details.Category!;
        row.Phone = details.Phone!;
        row.WhatsApp = details.WhatsApp!;
        row.Email = details.Email!;
        row.City = details.City!;
        row.Address = details.Address!;
        row.Note = details.Note!;
        audit.Log(row.Id, id.HasValue ? "oficina.fornecedor_editar" : "oficina.fornecedor_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    internal static WorkshopSupplierInput NormalizeDetails(WorkshopSupplierInput input) => input with
    {
        Name = CompanyService.Text(input.Name, "Nome ou razão social", 150),
        TaxId = CompanyService.TaxId(input.TaxId),
        Category = CompanyService.Text(input.Category, "Categoria", 100, false),
        Phone = Phone(input.Phone, "Telefone"),
        WhatsApp = Phone(input.WhatsApp, "WhatsApp"),
        Email = CompanyService.Email(input.Email, false),
        City = CompanyService.Text(input.City, "Cidade", 150, false),
        Address = CompanyService.Text(input.Address, "Endereço", 250, false),
        Note = CompanyService.Text(input.Note, "Observações", 1200, false)
    };

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require(manage: true);
        await LockAsync(ct);
        var row = await LoadAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (!active && (IsRental ? await db.RentalPurchases.AsNoTracking().AnyAsync(item => item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId && item.SupplierId == id
            && (item.Status == RentalPurchasing.Draft || item.Status == RentalPurchasing.Pending || item.Status == RentalPurchasing.Partial), ct)
            : await DbScope.WorkshopHasPendingPurchaseAsync(db, access.CompanyId, access.BranchId, id, true, ct)))
            throw new InvalidData("Conclua ou cancele as compras pendentes antes de arquivar o fornecedor.");
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "oficina.fornecedor_restaurar" : "oficina.fornecedor_arquivar");
        await db.SaveChangesAsync(ct);
    }

    internal static string Phone(string? raw, string label)
    {
        var value = CompanyService.Text(raw, label, 30, false);
        if (value.Length > 0 && (value.Count(char.IsAsciiDigit) is < 8 or > 15
            || value.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('+' or ' ' or '(' or ')' or '-' or '.'))))
            throw new InvalidData($"Informe um {label.ToLowerInvariant()} válido.");
        return value;
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<WorkshopSupplier> LoadAsync(Guid id, CancellationToken ct) =>
        await DbScope.WorkshopSupplierForUpdateAsync(db, access.CompanyId, access.BranchId, id, ct) ?? throw new MissingRecord();
}
