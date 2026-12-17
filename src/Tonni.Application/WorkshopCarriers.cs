using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCarrierInput(Guid Operation, int Version, string? Name, string? City, string? Address,
    string? Phone, string? AlternatePhone);
public sealed record WorkshopCarrierRow(Guid Id, ushort Number, string Name, string City, string Address, string Phone,
    string AlternatePhone, bool Active, int Version)
{
    public string Code => RecordCode.Format(Number, WorkshopCarriers.Prefix);
}
public sealed record WorkshopCarrierPage(IReadOnlyList<WorkshopCarrierRow> Rows, bool More);
public sealed record WorkshopCarrierOption(Guid Id, string Name, string City);
public sealed record WorkshopRouteCarrier(Guid Id, string Name, string? Phone);

public sealed class WorkshopCarriers(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/transportadoras";
    public const string Title = "Transportadoras";
    public const string Prefix = "TR";
    public const int PageSize = 25;
    public static IReadOnlyList<string> States { get; } = ["Ativas", "Inativas"];
    public bool Manage => access.Unit.Administrator;

    private IQueryable<WorkshopCarrier> BranchRows => db.WorkshopCarriers.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require(bool manage = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    public async Task<WorkshopCarrierPage> BrowseAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = status switch
        {
            null or "" => BranchRows.AsNoTracking(),
            "Ativas" => BranchRows.AsNoTracking().Where(row => row.Active),
            "Inativas" => BranchRows.AsNoTracking().Where(row => !row.Active),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.Number == number || row.Name.Contains(term) || row.City.Contains(term)
                || row.Phone.Contains(term) || row.AlternatePhone.Contains(term));
        }
        var result = await Project(rows.OrderBy(row => row.Name).ThenBy(row => row.City).ThenBy(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)).ToArrayAsync(ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize);
    }

    public async Task<WorkshopCarrierRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Project(BranchRows.AsNoTracking().Where(row => row.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopCarrierInput input, CancellationToken ct)
    {
        Require(true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro da transportadora.");
        var name = CompanyService.Text(input.Name, "Nome ou razão social", 150);
        var city = CompanyService.Text(input.City, "Cidade", 100, false);
        var address = CompanyService.Text(input.Address, "Endereço", 250, false);
        var phone = WorkshopSuppliers.Phone(input.Phone, "Telefone");
        var alternate = WorkshopSuppliers.Phone(input.AlternatePhone, "Outro telefone");
        var submission = AccessService.Hash(JsonSerializer.Serialize(input with
        { Name = name, City = city, Address = address, Phone = phone, AlternatePhone = alternate }));
        await LockAsync(ct);
        var row = await BranchRows.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (!id.HasValue && row is not null)
        {
            if (row.Submission != submission) throw new ConcurrentEdit("Este envio já cadastrou uma transportadora com dados diferentes.");
            return key;
        }
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (await BranchRows.AnyAsync(item => item.Id != key && item.Name == name && item.City == city, ct))
            throw new InvalidData("Já existe uma transportadora com esse nome e cidade na filial.");
        if (row is null)
        {
            var last = await BranchRows.MaxAsync(item => (ushort?)item.Number, ct);
            if (last == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de cadastros de transportadoras.");
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, Number = (ushort)((last ?? 0) + 1), Submission = submission };
            db.WorkshopCarriers.Add(row);
        }
        else row.Version++;
        row.Name = name;
        row.City = city;
        row.Address = address;
        row.Phone = phone;
        row.AlternatePhone = alternate;
        await SaveAuditAsync(key, id.HasValue ? "editar" : "criar", ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await BranchRows.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await SaveAuditAsync(id, active ? "reativar" : "inativar", ct);
    }

    public async Task<IReadOnlyList<WorkshopCarrierOption>> OptionsAsync(CancellationToken ct)
    {
        Require(true);
        return await BranchRows.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.City)
            .Select(row => new WorkshopCarrierOption(row.Id, row.Name, row.City)).ToArrayAsync(ct);
    }

    internal static async Task<WorkshopRouteCarrier> ForRouteAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var selected = await db.WorkshopCarriers.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.Id == id && row.Active)
            .Select(row => new WorkshopRouteCarrier(row.Id, row.Name, row.Phone != "" ? row.Phone : row.AlternatePhone))
            .SingleOrDefaultAsync(ct) ?? throw new InvalidData("Selecione uma transportadora ativa da filial ou retire o vínculo.");
        return selected with { Phone = selected.Phone == "" ? null : selected.Phone };
    }

    private static IQueryable<WorkshopCarrierRow> Project(IQueryable<WorkshopCarrier> rows) =>
        rows.Select(row => new WorkshopCarrierRow(row.Id, row.Number, row.Name, row.City, row.Address,
            row.Phone, row.AlternatePhone, row.Active, row.Version));

    private async Task SaveAuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, "oficina.transportadora_" + action);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
