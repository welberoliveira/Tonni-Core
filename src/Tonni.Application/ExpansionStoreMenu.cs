using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record StoreMenu(string Target, int Version, ExpansionOption[] Operators, ExpansionGroup[] Groups,
    IReadOnlyDictionary<string,string> Labels, HashSet<string> Hidden, HashSet<string> Locked)
{
    public const string Key = "menu-loja";
    public const string Store = "geral";
}

public sealed partial class ExpansionDirectory
{
    private const string MenuSettings = "otica.menu";

    private async Task<ExpansionOption[]> MenuAccountsAsync(CancellationToken ct)
    {
        var people = await (from link in db.Memberships.AsNoTracking()
            join user in db.Accounts.AsNoTracking() on link.AccountId equals user.Id
            where link.CompanyId == access.CompanyId && link.BranchId == access.BranchId && link.Active
                && user.Active
            orderby user.Name, user.Id
            select new { user.Id, user.Name, link.Role }).ToArrayAsync(ct);
        return [new(StoreMenu.Store, "Toda a loja"), ..people.Select(person => new ExpansionOption(person.Id.ToString(),
            person.Name + " · " + person.Role + (person.Id == access.User.Id ? " (você)" : "")))];
    }

    // Preferências apenas restringem a navegação. Continuam valendo as permissões da conta.
    public async Task<HashSet<string>> HiddenStoreLinksAsync(CancellationToken ct)
    {
        if (product.Slug != "oticas") return [];
        var person = access.User.Id.ToString();
        var rules = await Scope(MenuSettings).AsNoTracking().Where(r => !r.Archived &&
            (r.Name == StoreMenu.Store || r.Name == person)).ToArrayAsync(ct);
        return rules.SelectMany(r => Read(r).Keys).Where(key => key != StoreMenu.Key)
            .Select(key => "/gestao/" + key).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<StoreMenu> MenuAsync(string? target, CancellationToken ct)
    {
        Resolve(StoreMenu.Key);
        var operators = await MenuAccountsAsync(ct);
        if (string.IsNullOrWhiteSpace(target)) target = StoreMenu.Store;
        if (!operators.Any(o => o.Value == target)) throw new AccessDenied();
        var groups = Module.Groups.Select(g => new ExpansionGroup(g.Label,
            g.Keys.Where(key => key != StoreMenu.Key).ToArray())).Where(g => g.Keys.Length > 0).ToArray();
        var labels = Module.Resources.Where(r => r.Key != StoreMenu.Key).ToDictionary(r => r.Key, r => r.Label);
        var prefs = await Scope(MenuSettings).AsNoTracking().Where(r => r.Name == target ||
            r.Name == StoreMenu.Store).ToArrayAsync(ct);
        var current = prefs.SingleOrDefault(p => p.Name == target);
        var general = prefs.SingleOrDefault(p => p.Name == StoreMenu.Store);
        return new(target, current?.Version ?? 0, operators, groups, labels,
            current == null ? [] : Read(current).Keys.ToHashSet(),
            target == StoreMenu.Store || general == null ? [] : Read(general).Keys.ToHashSet());
    }

    public async Task SaveMenuAsync(string target, bool reset, ExpansionInput input, CancellationToken ct)
    {
        var resource = Resolve(StoreMenu.Key);
        await PrepareWriteAsync(resource, input, ct);
        var fingerprint = Fingerprint((reset ? "restaurar/" : "menu/") + target, resource.Key, null, input, []);
        if (await ReplayAsync(input.Operation, fingerprint, ct) != null) return;
        if (string.IsNullOrEmpty(target)) throw new InvalidData("Selecione a loja ou o operador.");
        var menu = await MenuAsync(target, ct);
        if (input.Version != menu.Version) throw new ConcurrentEdit("O menu foi alterado. Atualize a página.");
        var hidden = new Dictionary<string,string>();
        if (!reset)
        {
            foreach (var (key,value) in input.Fields ?? [])
            {
                if (!menu.Labels.ContainsKey(key) || value != "ocultar" || menu.Locked.Contains(key))
                    throw new InvalidData("Confira os itens que serão ocultados.");
                hidden[key] = "1";
            }
            foreach (var key in menu.Locked.Where(menu.Hidden.Contains)) hidden[key] = "1";
        }
        var row = await Scope(MenuSettings).SingleOrDefaultAsync(r => r.Name == menu.Target, ct)
            ?? NewRecord(MenuSettings, menu.Target, "Ativo");
        Write(row,hidden,menu.Version > 0);
        RecordEvent(row, reset ? "Restaurar menu" : "Configurar menu", input.Operation, fingerprint);
        await db.SaveChangesAsync(ct);
    }
}
