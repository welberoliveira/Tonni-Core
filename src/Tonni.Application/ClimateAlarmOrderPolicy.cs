using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateClientAlarmOrderInput(string? Mode, Guid? Assignee = null);

public static class ClimateAlarmOrderPolicy
{
    public const string Inherit = "herdar";
    public const string Yes = "sim";
    public const string No = "nao";

    public static string Mode(bool? automatic) => automatic is true ? Yes : automatic is false ? No : Inherit;

    public static string Label(string? mode) => mode switch
    {
        Yes => "Sim",
        No => "Não",
        _ => "Herdar do geral"
    };

    internal static ClimateClientAlarmOrderInput? Normalize(ClimateClientAlarmOrderInput? input)
    {
        if (input is null) return null;
        var mode = input.Mode?.Trim().ToLowerInvariant();
        if (mode is not (Inherit or Yes or No)) throw new InvalidData("Selecione como a OS automática deve ser aberta para este cliente.");
        if (mode == Yes && (input.Assignee is null || input.Assignee == Guid.Empty))
            throw new InvalidData("Escolha o responsável pelas ordens automáticas deste cliente.");
        return new(mode, mode == Yes ? input.Assignee : null);
    }

    internal static async Task<IReadOnlyList<ClimateChoice>> AssigneesAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct, Guid? target = null)
    {
        var members = db.Memberships.AsNoTracking().Where(member => member.CompanyId == company && member.BranchId == branch && member.Active);
        if (target.HasValue) members = members.Where(member => member.AccountId == target.Value);
        var people = await (from member in members
                            join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                            where account.Active orderby account.Name, account.Id
                            select new { account.Id, account.Name, member.Permissions }).ToArrayAsync(ct);
        return people.Where(row => row.Permissions.Contains(Permission.Operations)).Select(row => new ClimateChoice(row.Id, row.Name)).ToArray();
    }
}

public sealed partial class CompanyService
{
    public bool MayConfigureClimateClientAlarmOrder => db.ProductSlug == "climatizacao" && access.Current is { } unit
        && ClimatePermissions.CanManageClients(unit) && ClimatePermissions.CanConfigureAlarmOrders(unit);

    public Task<IReadOnlyList<ClimateChoice>> ClimateAlarmOrderAssigneesAsync(CancellationToken ct)
    {
        if (!MayConfigureClimateClientAlarmOrder) throw new AccessDenied();
        return ClimateAlarmOrderPolicy.AssigneesAsync(db, access.CompanyId, access.BranchId, ct);
    }

    private async Task SetClimateClientAlarmOrderAsync(ClientUnit client, ClimateClientAlarmOrderInput? input, CancellationToken ct)
    {
        if (input is null) return;
        bool? automatic = input.Mode == ClimateAlarmOrderPolicy.Inherit ? null : input.Mode == ClimateAlarmOrderPolicy.Yes;
        if (client.ClimateAlarmAutomaticOrder == automatic && client.ClimateAlarmOrderAssigneeId == input.Assignee) return;
        if (!MayConfigureClimateClientAlarmOrder) throw new AccessDenied();
        if (input.Assignee is Guid responsible &&
            (await ClimateAlarmOrderPolicy.AssigneesAsync(db, client.CompanyId, client.BranchId, ct, responsible)).Count == 0)
            throw new InvalidData("Escolha um responsável ativo com permissão de Operações nesta filial.");
        client.ClimateAlarmAutomaticOrder = automatic;
        client.ClimateAlarmOrderAssigneeId = input.Assignee;
        security.Log(client.Id, "clima.cliente_os_automatica_editar", detail: ClimateAlarmOrderPolicy.Label(input.Mode));
    }
}
