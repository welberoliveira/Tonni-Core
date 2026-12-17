using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalDreAdjustmentInput(Guid Operation, DateOnly Day, string? Kind, bool Direct, string? Description, decimal Amount, int Version = 0);
public sealed record RentalDreAdjustmentRow(Guid Id, string Code, DateOnly Day, string Kind, bool Direct, string Description, decimal Amount, bool Active, int Version);
public sealed record RentalDreAdjustmentPage(IReadOnlyList<RentalDreAdjustmentRow> Rows, bool More);

public sealed partial class RentalManagementReports
{
    public const string DreAdjustmentsPath = Path + "/ajustes-dre";
    public static IReadOnlyList<string> DreAdjustmentKinds { get; } = ["Depreciação", "Amortização"];
    public bool MayManageDre => access.Unit.Administrator && CanReadView(access.Unit, Dre);

    public void RequireDreAdjustments(bool manage = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        if (!CanReadView(access.Unit, Dre) || manage && !access.Unit.Administrator) throw new AccessDenied();
    }

    public async Task<RentalDreAdjustmentPage> DreAdjustmentsAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        RequireDreAdjustments();
        var term = CompanyService.Text(search, "Busca", 100, false);
        var query = Local(db.RentalDreAdjustments).Where(row => row.Active != archived);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "AJ").GetValueOrDefault();
            query = query.Where(row => row.SequenceNumber == number || row.Description.Contains(term));
        }
        const int size = 25;
        var rows = await query.OrderByDescending(row => row.Day).ThenByDescending(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size + 1).ToArrayAsync(ct);
        audit.Log(Guid.Empty, "locacao.dre_ajustes_consultar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(size).Select(DreAdjustmentView).ToArray(), rows.Length > size);
    }

    public async Task<RentalDreAdjustmentRow> ReadDreAdjustmentAsync(Guid id, CancellationToken ct)
    {
        RequireDreAdjustments();
        var row = await Local(db.RentalDreAdjustments).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "locacao.dre_ajuste_consultar");
        await db.SaveChangesAsync(ct);
        return DreAdjustmentView(row);
    }

    public async Task<Guid> SaveDreAdjustmentAsync(Guid? id, RentalDreAdjustmentInput input, CancellationToken ct)
    {
        RequireDreAdjustments(manage: true);
        var description = CompanyService.Text(input.Description, "Descrição", 200);
        if (input.Operation == Guid.Empty && !id.HasValue || input.Day.Year < 1000 || input.Day > RentalAvailability.Today
            || input.Amount is <= 0 or > 999_999_999m || input.Amount != decimal.Round(input.Amount, 2)
            || !DreAdjustmentKinds.Contains(input.Kind ?? ""))
            throw new InvalidData("Informe uma data de competência até hoje, um tipo e um valor positivo com até duas casas decimais.");
        await LockDreBranchAsync(ct);
        var key = id ?? input.Operation;
        var rows = db.RentalDreAdjustments.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var row = await rows.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (!id.HasValue && row is not null)
        {
            if (row.Day == input.Day && row.Kind == input.Kind && row.Direct == input.Direct
                && row.Description == description && row.Amount == input.Amount) return row.Id;
            throw new ConcurrentEdit("Este identificador já foi usado em outro ajuste.");
        }
        if (id.HasValue)
        {
            if (row is null) throw new MissingRecord();
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active) throw new InvalidData("Restaure o ajuste antes de editar.");
            row.Version++;
        }
        else
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.RentalDreAdjustments.Add(row);
        }
        row.Day = input.Day;
        row.Kind = input.Kind!;
        row.Direct = input.Direct;
        row.Description = description;
        row.Amount = input.Amount;
        audit.Log(key, id.HasValue ? "locacao.dre_ajuste_editar" : "locacao.dre_ajuste_criar", detail: $"Competência {row.Day:dd/MM/yyyy}");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetDreAdjustmentActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        RequireDreAdjustments(manage: true);
        await LockDreBranchAsync(ct);
        var row = await db.RentalDreAdjustments.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "locacao.dre_ajuste_restaurar" : "locacao.dre_ajuste_arquivar");
        await db.SaveChangesAsync(ct);
    }

    private async Task LockDreBranchAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private static RentalDreAdjustmentRow DreAdjustmentView(RentalDreAdjustment row) =>
        new(row.Id, RecordCode.Format(row.SequenceNumber, "AJ"), row.Day, row.Kind, row.Direct, row.Description, row.Amount, row.Active, row.Version);
}
