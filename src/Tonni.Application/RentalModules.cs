using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalModuleBlocker(string Message, string Path, string Label);
public sealed record RentalModuleStatus(string Key, string Name, string Description, bool Enabled, int Version, IReadOnlyList<RentalModuleBlocker> Blockers);
public sealed record RentalModuleChange(bool Enabled, int Version);
public sealed class RentalModuleDisabled(string message) : Exception(message);

public sealed class RentalModules(TonniDb db, Access access, AccessService audit)
{
    public const string Path = "/ajustes/modulos";
    public const string Title = "Módulos";
    public const string Catalog = "catalogo-publico";
    public const string Purchasing = "compras";
    public const string Reminders = "lembretes";
    public const string Imports = "importacoes";
    public const string ReportSchedules = "relatorios-agendados";

    private sealed record Module(string Key, string Name, string Description, string[] Routes);
    private static readonly Module[] Definitions =
    [
        new(Catalog, "Catálogo público e Meu site", "Publicação do acervo e recebimento de solicitações pelo site da filial.",
            [RentalPublicCatalog.Path, RentalPublicCatalog.SitePath, RentalPublicCatalog.StorefrontPath]),
        new(Purchasing, "Compras do acervo", "Pedidos de compra e recebimento de equipamentos vinculados ao acervo.", ["/compras"]),
        new(Reminders, "Lembretes e documentos", "Avisos no painel ou por mensagem e biblioteca de arquivos dos clientes.", ["/lembretes"]),
        new(Imports, DirectoryCsvImports.Title, "Cadastro em lote de equipamentos, clientes e fornecedores.", [DirectoryCsvImports.RentalPath]),
        new(ReportSchedules, RentalReportSchedules.Title, "Envio por e-mail das visões gerenciais de Locação.", [RentalReportSchedules.Path])
    ];

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public static string? ForPath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (path.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase)) path = path[7..];
        return Definitions.FirstOrDefault(module => module.Routes.Any(route => path.Equals(route, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(route + "/", StringComparison.OrdinalIgnoreCase)))?.Key;
    }

    public static bool CanNavigate(Access access, string path) => ForPath(path) is not { } key || access.RentalModuleEnabled(key);

    internal static void RequireEnabled(string key, bool enabled)
    {
        if (!enabled) throw new RentalModuleDisabled($"O módulo {Definition(key).Name} está desativado nesta filial.");
    }

    public async Task LoadForRequestAsync(string? path, bool writing, CancellationToken ct)
    {
        if (db.ProductSlug != "locacao" || access.Current is null) return;
        var module = ForPath(path);
        if (module is not null && writing && !await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        await RefreshAsync(ct);
        if (module is not null) RequireEnabled(module, access.RentalModuleEnabled(module));
    }

    internal static async Task<bool> EnabledAsync(TonniDb db, Guid company, Guid branch, string key, CancellationToken ct) =>
        !await Records(db, company, branch).AnyAsync(row => row.Key == key && !row.Enabled, ct);

    public async Task<IReadOnlyList<RentalModuleStatus>> ListAsync(CancellationToken ct)
    {
        Require();
        var settings = await Records(db, Company, Branch).AsNoTracking().ToDictionaryAsync(row => row.Key, ct);
        var result = new List<RentalModuleStatus>(Definitions.Length);
        foreach (var module in Definitions)
        {
            var record = settings.GetValueOrDefault(module.Key);
            IReadOnlyList<RentalModuleBlocker> blockers = record?.Enabled == false ? [] : await BlockersAsync(module.Key, ct);
            result.Add(Status(module, record, blockers));
        }
        return result;
    }

    public async Task<RentalModuleStatus> SetAsync(string key, RentalModuleChange change, CancellationToken ct)
    {
        Require();
        var definition = Definition(key);
        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var record = await Records(db, Company, Branch).SingleOrDefaultAsync(row => row.Key == key, ct);
        if ((record?.Version ?? 0) != change.Version) throw new ConcurrentEdit();
        if ((record?.Enabled ?? true) == change.Enabled)
            return Status(definition, record, change.Enabled ? await BlockersAsync(key, ct) : []);
        if (!change.Enabled && await BlockersAsync(key, ct) is { Count: > 0 } blockers)
            throw new InvalidData(string.Join(" ", blockers.Select(blocker => blocker.Message)));
        if (record is null)
        {
            record = new() { CompanyId = Company, BranchId = Branch, Key = key };
            db.RentalModuleSettings.Add(record);
        }
        else record.Version++;
        record.Enabled = change.Enabled;
        audit.Log(Branch, change.Enabled ? "locacao.modulo_ativar" : "locacao.modulo_desativar", detail: definition.Name);
        await db.SaveChangesAsync(ct);
        await RefreshAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return Status(definition, record, []);
    }

    private async Task<IReadOnlyList<RentalModuleBlocker>> BlockersAsync(string key, CancellationToken ct)
    {
        var result = new List<RentalModuleBlocker>();
        switch (key)
        {
            case Catalog:
                if (await Local(db.RentalPublications).AnyAsync(row => row.Active, ct))
                    result.Add(new("Retire o catálogo do ar para desativar este módulo.", RentalPublicCatalog.SitePath, "Meu site"));
                if (await Local(db.RentalPublicRequests).AnyAsync(row => row.Decided == null, ct))
                    result.Add(new("Resolva as solicitações do catálogo que aguardam resposta.", RentalPublicCatalog.Path + "/solicitacoes", "Solicitações do catálogo"));
                break;
            case Purchasing:
                if (await Local(db.RentalPurchases).AnyAsync(row => row.Status == RentalPurchasing.Draft || row.Status == RentalPurchasing.Pending
                    || row.Status == RentalPurchasing.Partial, ct)) result.Add(new("Conclua ou cancele as compras com itens pendentes e os rascunhos.", "/compras", "Compras do acervo"));
                break;
            case Reminders:
                if (await Local(db.RentalDailyReminderSettings).AnyAsync(row => row.Enabled, ct))
                    result.Add(new("Pause a programação diária antes de desativar este módulo.", RentalReminders.DailyPath, RentalReminders.DailyTitle));
                if (await Local(db.RentalReminders).AnyAsync(row => row.Cancelled == null && row.Completed == null && row.Delivered == null, ct))
                    result.Add(new("Conclua ou cancele os lembretes que ainda aguardam ação ou envio.", "/lembretes", "Lembretes e documentos"));
                break;
            case ReportSchedules:
                if (await Local(db.RentalReportSchedules).AnyAsync(row => row.Active, ct))
                    result.Add(new("Pause os agendamentos ativos antes de desativar este módulo.", RentalReportSchedules.Path, RentalReportSchedules.Title));
                break;
        }
        return result;
    }

    private void Require()
    {
        if (db.ProductSlug != "locacao") throw new MissingRecord();
        if (!access.CanManageCompany) throw new AccessDenied();
    }

    private async Task RefreshAsync(CancellationToken ct) => access.DisabledRentalModules = (await Records(db, Company, Branch).AsNoTracking()
        .Where(row => !row.Enabled).Select(row => row.Key).ToArrayAsync(ct)).ToHashSet(StringComparer.Ordinal);

    private static IQueryable<RentalModuleSetting> Records(TonniDb db, Guid company, Guid branch) =>
        db.RentalModuleSettings.IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private static Module Definition(string key) => Definitions.SingleOrDefault(module => module.Key == key) ?? throw new MissingRecord();

    private static RentalModuleStatus Status(Module definition, RentalModuleSetting? record, IReadOnlyList<RentalModuleBlocker> blockers) =>
        new(definition.Key, definition.Name, definition.Description, record?.Enabled ?? true, record?.Version ?? 0, blockers);
}
