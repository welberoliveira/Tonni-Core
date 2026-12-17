using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestCashPositionInput(Guid Operation, DateOnly? Day, decimal Amount, string? Note, int Version = 0);
public sealed record PestCashPositionList(IReadOnlyList<PestCashPosition> Rows, bool More);

public sealed class PestCashPositions(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/financeiro/posicoes-de-caixa";
    public const string Title = "Posições de caixa";
    public const int PageSize = 25;

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Finance);

    public void Require()
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private IQueryable<PestCashPosition> Rows => db.PestCashPositions.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<PestCashPositionList> ListAsync(bool archived, int page, CancellationToken ct)
    {
        Require();
        var rows = await Rows.AsNoTracking().Where(row => row.Active != archived).OrderByDescending(row => row.Day)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        await LogAsync(Guid.Empty, "dedet.posicao_caixa_listar", ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<PestCashPosition> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Rows.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        await LogAsync(id, "dedet.posicao_caixa_consultar", ct);
        return row;
    }

    public async Task<Guid> SaveAsync(Guid? id, PestCashPositionInput input, CancellationToken ct)
    {
        Require();
        if (input.Day is not { Year: >= 2000 } day || day > WorkshopPayables.Today)
            throw new InvalidData("Informe a data de conferência do caixa, até hoje.");
        if (input.Amount is < -999_999_999_999.99m or > 999_999_999_999.99m || decimal.Round(input.Amount, 2) != input.Amount)
            throw new InvalidData("Informe um saldo em reais com até duas casas decimais.");
        var note = CompanyService.Text(input.Note, "Origem da conferência", 350);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o envio da posição de caixa.");
        await LockAsync(ct);
        var row = await Rows.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null)
        {
            if (row.Day == day && row.Amount == input.Amount && row.Note == note && row.Active) return key;
            throw new ConcurrentEdit();
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && (row.Version != input.Version || !row.Active)) throw new ConcurrentEdit();
        if (await Rows.AnyAsync(item => item.Id != key && item.Day == day, ct))
            throw new InvalidData("Já existe uma posição para esta data. Abra a ficha existente para atualizar ou restaurar.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.PestCashPositions.Add(row);
        }
        else row.Version++;
        row.Day = day;
        row.Amount = input.Amount;
        row.Note = note;
        await LogAsync(key, id.HasValue ? "dedet.posicao_caixa_editar" : "dedet.posicao_caixa_criar", ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await Rows.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await LogAsync(id, active ? "dedet.posicao_caixa_restaurar" : "dedet.posicao_caixa_arquivar", ct);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var permissions = await db.Memberships.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.AccountId == access.User.Id && row.Active && row.Role == Roles.Administrator)
            .Select(row => row.Permissions).SingleOrDefaultAsync(ct);
        if (permissions?.Contains(Permission.Finance, StringComparer.Ordinal) != true) throw new AccessDenied();
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
