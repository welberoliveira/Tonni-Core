using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class PestExpenses
{
    public const string Execution = "Execução";
    public const string Daily = "Diária";
    public const string Sale = "Venda";
    public const string Unclassified = "Sem classificação";
    public static IReadOnlyList<string> CommissionCategories { get; } = [Execution, Daily, Sale];

    internal static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    internal static PestExpenseCommission CommissionInfo(PestExpense row) => new(row.CommissionMonth ?? MonthOf(row.IssuedOn),
        row.CommissionCategory ?? (row.ReceivableId.HasValue ? Sale : row.OrderId.HasValue ? Execution : Unclassified),
        row.CommissionPersonId, row.CommissionClosingId);

    public async Task<PestChoice[]> CommissionTeamAsync(Guid? recorded, string? name, CancellationToken ct)
    {
        Require(true);
        var choices = await ActiveTeam().OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new PestChoice(row.Id, row.Name, null, null)).ToArrayAsync(ct);
        return recorded is Guid id && name is not null && choices.All(row => row.Id != id)
            ? [.. choices, new PestChoice(id, name + " (vínculo inativo)")] : choices;
    }

    private IQueryable<Account> ActiveTeam() =>
        from member in Local(db.Memberships).AsNoTracking()
        join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
        where member.Active && account.Active
        select account;

    private async Task<(string? Payee, string? Category, DateOnly? Month, Guid? PersonId)> ResolveCommissionAsync(
        PestExpense row, PestExpenseInput input, CancellationToken ct)
    {
        if (input.Kind != Commission) return (input.Payee, null, null, null);
        var category = input.CommissionCategory switch { "automatico" => null, null or "" => row.CommissionCategory, _ => input.CommissionCategory };
        var month = input.CommissionMonth ?? row.CommissionMonth;
        if (category is not null && !CommissionCategories.Contains(category)) throw new InvalidData("Selecione execução, diária ou venda.");
        if (category == Sale && !row.ReceivableId.HasValue) throw new InvalidData("Vincule a conta a receber à comissão de venda.");
        if (month is { } day && (day.Day != 1 || day.Year < 2000 || day > MonthOf(WorkshopPayables.Today)))
            throw new InvalidData("Informe uma competência até o mês atual.");
        var requested = input.CommissionPersonId ?? row.CommissionPersonId;
        if (requested is null || requested == Guid.Empty) return (input.Payee, category, month, null);
        if (requested == row.CommissionPersonId) return (row.Payee, category, month, requested);
        var name = await ActiveTeam().Where(account => account.Id == requested).Select(account => account.Name).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Selecione uma pessoa com vínculo ativo nesta filial.");
        return (name.Length <= 150 ? name : name[..150], category, month, requested);
    }
}
