using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarMetaVerificationInput(string? Credential, int Version, string? ManualAccounts = null, string? ManualPage = null);
public sealed record SolarMetaConnectInput(string? Ticket, int Version, string[]? Accounts, string? Page, string? ManualAccounts, string? ManualPage);
public sealed record SolarMetaSelection(SolarMetaAsset[] Accounts, SolarMetaAsset? Page);
public sealed record SolarMetaVerification(SolarMetaCatalog Catalog, string Ticket);
public sealed record SolarMetaReport(DateOnly From, DateOnly To, SolarMetaAdResult[] Accounts);
public sealed record SolarMetaConnectionView(int Version, DateTimeOffset? ConnectedAt, DateTimeOffset? VerifiedAt, SolarMetaSelection Selection)
{
    public bool Connected => ConnectedAt.HasValue;
}

public sealed partial class SolarMetaConnections(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection, SolarMetaClient client)
{
    public const string Path = "/configuracao/meta";
    public const string Title = "Conexão Meta";
    public const string ReportPath = "/marketing/anuncios";
    public const string ReportTitle = "Resultados de anúncios";
    public const int MaximumAccounts = 10;
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(10);

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations);
    public static bool CanReport(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Reports);

    public async Task<SolarMetaConnectionView> ReadAsync(CancellationToken ct)
    {
        Require();
        return View(await Current(write: false).SingleOrDefaultAsync(ct));
    }

    public static (DateOnly Start, DateOnly End) ReportPeriod(DateOnly? from, DateOnly? to)
    {
        var today = SolarEngineering.Today;
        var end = to ?? today;
        if (end.DayNumber < 29 || end > today) throw new InvalidData("Informe uma data final válida até hoje.");
        var start = from ?? end.AddDays(-29);
        if (start > end || end.DayNumber - start.DayNumber >= 93)
            throw new InvalidData("Informe um período válido de até 93 dias.");
        return (start, end);
    }

    public async Task<SolarMetaReport> ReportAsync(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        EnsureProduct();
        if (!CanReport(access.Unit)) throw new AccessDenied();
        var (start, end) = ReportPeriod(from, to);

        var current = await Current(write: false).SingleOrDefaultAsync(ct);
        var accounts = View(current).Selection.Accounts;
        if (accounts.Length == 0) throw new InvalidData("Vincule uma conta de anúncios da Meta na filial para consultar o relatório.");
        var token = OpenCredential(current);
        var finance = access.Unit.Can(Permission.Finance);
        var report = await Task.WhenAll(accounts.Select(account => client.AdResultAsync(token, account, start, end, finance, ct)));
        audit.Log(access.BranchId, "solar.meta_anuncios_consultar");
        await db.SaveChangesAsync(ct);
        return new(start, end, report);
    }

    public async Task<SolarMetaVerification> VerifyAsync(SolarMetaVerificationInput input, CancellationToken ct)
    {
        Require();
        var current = await Current(write: false).SingleOrDefaultAsync(ct);
        CheckVersion(current, input.Version);
        var token = string.IsNullOrWhiteSpace(input.Credential) ? OpenCredential(current) : ValidateCredential(input.Credential);
        var accounts = ManualAccounts(input.ManualAccounts);
        var page = PageId(input.ManualPage);
        var catalog = await client.CatalogAsync(token, accounts, page, ct);
        audit.Log(access.BranchId, "solar.meta_verificar");
        await db.SaveChangesAsync(ct);
        return new(catalog, Ticket(input.Version).Protect(token, TicketLifetime));
    }

    public async Task<SolarMetaConnectionView> ConnectAsync(SolarMetaConnectInput input, CancellationToken ct)
    {
        Require();
        var previous = await Current(write: false).SingleOrDefaultAsync(ct);
        CheckVersion(previous, input.Version);
        var accounts = Accounts(input.Accounts ?? [], ManualAccounts(input.ManualAccounts));
        var page = PageId(input.ManualPage) ?? PageId(input.Page);
        if (accounts.Length == 0 && page is null)
            throw new InvalidData("Selecione uma conta de anúncios ou uma página do Facebook.");

        var token = input.Ticket is not null ? OpenTicket(input.Ticket, input.Version) : OpenCredential(previous);
        var catalog = await client.CatalogAsync(token, accounts, page, ct);
        var selectedAccounts = accounts.Select(id =>
            catalog.Accounts.FirstOrDefault(item => item.Id == id) ?? throw new InvalidData("A credencial não confirmou uma das contas selecionadas.")).ToArray();
        var selectedPage = page is null ? null : (catalog.Pages.FirstOrDefault(item => item.Id == page)
            ?? throw new InvalidData("A credencial não confirmou acesso administrativo à página selecionada."));

        await LockAsync(ct);
        var current = await Current(write: true).SingleOrDefaultAsync(ct);
        CheckVersion(current, input.Version);
        if (current is null)
        {
            current = new SolarMetaConnection { CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.SolarMetaConnections.Add(current);
        }
        var now = DateTimeOffset.UtcNow;
        current.Credential = ConnectionProtector().Protect(token);
        current.AssetsJson = JsonSerializer.Serialize(new SolarMetaSelection(selectedAccounts, selectedPage));
        current.ConnectedAt ??= now;
        current.VerifiedAt = now;
        current.Version++;
        audit.Log(access.BranchId, "solar.meta_conectar");
        await db.SaveChangesAsync(ct);
        return View(current);
    }

    public async Task<SolarMetaConnectionView> DisconnectAsync(int version, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var current = await Current(write: true).SingleOrDefaultAsync(ct);
        CheckVersion(current, version);
        if (current?.ConnectedAt is null) return View(current);
        current.Credential = null;
        current.AssetsJson = null;
        current.ConnectedAt = null;
        current.VerifiedAt = null;
        current.Version++;
        audit.Log(access.BranchId, "solar.meta_desconectar");
        await db.SaveChangesAsync(ct);
        return View(current);
    }

    private static SolarMetaConnectionView View(SolarMetaConnection? row) =>
        new(row?.Version ?? 0, row?.ConnectedAt, row?.VerifiedAt,
            row?.AssetsJson is { } json ? JsonSerializer.Deserialize<SolarMetaSelection>(json)! : new([], null));

    private IQueryable<SolarMetaConnection> Current(bool write)
    {
        var rows = db.SolarMetaConnections.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        return write ? rows : rows.AsNoTracking();
    }

    private static string ValidateCredential(string value)
    {
        var credential = value.Trim();
        if (credential.Length is < 8 or > 2048 || credential.Any(ch => ch is <= ' ' or > '~'))
            throw new InvalidData("Informe um código de acesso válido da Meta.");
        return credential;
    }

    private string OpenCredential(SolarMetaConnection? row)
    {
        if (row?.Credential is null) throw new InvalidData("Informe e verifique o código de acesso da Meta.");
        try { return ConnectionProtector().Unprotect(row.Credential); }
        catch (CryptographicException) { throw new InvalidData("Informe novamente o código de acesso da Meta."); }
    }

    private string OpenTicket(string value, int version)
    {
        if (value.Length > 4000) throw new InvalidData("Verifique novamente o código de acesso antes de conectar.");
        try { return Ticket(version).Unprotect(value); }
        catch (CryptographicException) { throw new InvalidData("Verifique novamente o código de acesso antes de conectar."); }
    }

    private static string[] ManualAccounts(string? raw)
    {
        if (raw is null) return [];
        if (raw.Length > 500) throw new InvalidData("Informe até dez identificadores de contas de anúncios.");
        return Accounts([], raw.Split([',', '\n', '\r'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    private static string[] Accounts(string[] selected, string[] manual)
    {
        var ids = selected.Concat(manual).Select(row => row?.StartsWith("act_", StringComparison.Ordinal) == true ? row[4..] : row)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length > MaximumAccounts || ids.Any(value => !SolarMetaClient.IsId(value)))
            throw new InvalidData("Informe até dez identificadores válidos de contas de anúncios.");
        return ids!;
    }

    private static string? PageId(string? value)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (!SolarMetaClient.IsId(value)) throw new InvalidData("Informe um identificador de página do Facebook válido.");
        return value;
    }

    private IDataProtector ConnectionProtector() => protection.CreateProtector("Tonni.EnergiaSolar.Meta.v1",
        access.CompanyId.ToString("D"), access.BranchId.ToString("D"));

    private ITimeLimitedDataProtector Ticket(int version) => ConnectionProtector().CreateProtector("Verificação",
        access.User.Id.ToString("D"), version.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToTimeLimitedDataProtector();

    private void Require()
    {
        EnsureProduct();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private void EnsureProduct() { if (db.ProductSlug != "energia-solar") throw new MissingRecord(); }

    private async Task LockAsync(CancellationToken ct) => _ = await LockGrantsAsync(ct);

    private async Task<string[]> LockGrantsAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        if (!await DbScope.BranchAdministratorAsync(db, access.CompanyId, access.BranchId, access.User.Id, ct)) throw new AccessDenied();
        var grants = await db.Memberships.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.AccountId == access.User.Id && row.Active).Select(row => row.Permissions).SingleOrDefaultAsync(ct);
        if (grants?.Contains(Permission.Operations, StringComparer.Ordinal) != true) throw new AccessDenied();
        return grants;
    }

    private static void CheckVersion(SolarMetaConnection? row, int version)
    {
        if ((row?.Version ?? 0) != version) throw new ConcurrentEdit();
    }
}
