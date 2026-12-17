using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimatePaymentSettingsInput(int Version, string? KeyType, string? Key, string? Receiver, string? City,
    bool ShowCard, decimal[]? Rates);
public sealed record ClimatePixHistory(DateTimeOffset Created, string Actor, string Action, string? PreviousKey, string? CurrentKey);
public sealed record ClimatePaymentSettingsView(int Version, string? KeyType, string? MaskedKey, string? Receiver, string? City,
    IReadOnlyList<decimal> Rates, IReadOnlyList<ClimatePixHistory> History)
{
    public bool ShowCard => Rates.Count > 0;
}

public sealed record ClimateCardOption(int Count, decimal Rate, decimal Total, int HigherParts, decimal Part)
{
    public decimal HigherPart => Part + 0.01m;
    public string Display(CultureInfo culture) => HigherParts == 0 ? $"{Count} × {Part.ToString("C", culture)}"
        : $"{HigherParts} × {HigherPart.ToString("C", culture)} + {Count - HigherParts} × {Part.ToString("C", culture)}";
}
public sealed record ClimatePixOption(string Payload, string Receiver, decimal Amount, [property: JsonIgnore] Guid Revision);
public sealed record ClimateQuotePaymentView([property: JsonIgnore] Guid Presentation, ClimatePixOption? Pix, IReadOnlyList<ClimateCardOption> Card);

public sealed class ClimateQuotePayments(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection)
{
    private sealed record Snapshot(Guid Presentation, Guid? PixRevision, decimal[] Rates);
    public const string Path = "/configuracoes/pix-e-maquininha";
    public const string Title = "Pix e maquininha";
    public const int MaxParts = 12;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public static bool CanManage(AllowedUnit unit) => ClimatePermissions.CanManageQuotes(unit);

    private void Require()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private IQueryable<ClimatePortalLink> Links() => db.ClimatePortalLinks
        .Where(row => row.CompanyId == Company && row.BranchId == Branch && row.RevokedAt == null);
    private IQueryable<ClimateQuotePaymentSettings> Settings() => db.ClimateQuotePayments
        .Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public async Task<ClimatePaymentSettingsView> SettingsAsync(CancellationToken ct)
    {
        Require();
        var row = await Settings().AsNoTracking().SingleOrDefaultAsync(ct);
        var history = await db.ClimateQuotePaymentAudits.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch)
            .OrderByDescending(row => row.Created).ThenBy(row => row.Id).Take(50)
            .Select(row => new ClimatePixHistory(row.Created, row.Actor, row.Action, row.PreviousKey, row.CurrentKey)).ToArrayAsync(ct);
        audit.Log(Branch, "clima.pagamento_orcamento_consultar");
        await db.SaveChangesAsync(ct);
        return new(row?.Version ?? 0, row?.KeyType, row?.MaskedKey, row?.Receiver, row?.City, ReadRates(row), history);
    }

    public async Task SaveAsync(ClimatePaymentSettingsInput input, CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var row = await Settings().SingleOrDefaultAsync(ct);
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit("A configuração de pagamento mudou. Atualize a página.");
        var rates = input.ShowCard ? input.Rates ?? [] : [];
        if (input.ShowCard && (rates.Length is < 1 or > MaxParts ||
            rates.Any(rate => rate is < 0 or > 100 || rate != decimal.Round(rate, 2))))
            throw new InvalidData("Informe de 1 a 12 opções e taxas de 0% a 100%, com até duas casas decimais.");
        var type = string.IsNullOrWhiteSpace(input.KeyType) ? null : input.KeyType.Trim();
        if (type is not null && !ReceivablePix.KeyTypes.ContainsKey(type))
            throw new InvalidData("Selecione um tipo de chave Pix.");
        var receiver = type is null ? null : ReceivablePix.Text(input.Receiver, "Nome do recebedor", 25);
        var city = type is null ? null : ReceivablePix.Text(input.City, "Cidade do recebedor", 15);
        var oldType = row?.KeyType;
        var keepsKey = type is not null && type == oldType && row!.ProtectedKey is not null && string.IsNullOrWhiteSpace(input.Key);
        var key = type is not null && !string.IsNullOrWhiteSpace(input.Key) ? ReceivablePix.FormatKey(type, input.Key) : null;
        if (type is not null && key is null && !keepsKey) throw new InvalidData("Informe a chave Pix do tipo selecionado.");
        var keyChanged = type != oldType || key is not null && !SameKey(row?.ProtectedKey, key);
        var pixChanged = keyChanged || receiver != row?.Receiver || city != row?.City;
        if (!pixChanged && ReadRates(row).SequenceEqual(rates)) return;

        if (row is null)
        {
            row = new ClimateQuotePaymentSettings { CompanyId = Company, BranchId = Branch };
            db.ClimateQuotePayments.Add(row);
        }
        else row.Version++;
        if (pixChanged)
        {
            var previous = row.MaskedKey;
            var action = type is null ? "Chave retirada" : oldType is null ? "Chave cadastrada"
                : keyChanged ? "Chave substituída" : "Recebedor atualizado";
            if (row.PixRevision is Guid revision)
                await RevokeLinksAsync(Links().Where(link => link.PixRevision == revision), "clima.portal_revogar_pix", ct);
            row.PixRevision = type is null ? null : Guid.NewGuid();
            row.KeyType = type;
            if (!keepsKey)
            {
                row.ProtectedKey = key is null ? null : Protector(Company, Branch).Protect(key);
                row.MaskedKey = key is null ? null : $"{ReceivablePix.KeyTypes[type!]} · ••••{(key.Length > 4 ? key[^4..] : "")}";
            }
            row.Receiver = receiver;
            row.City = city;
            db.ClimateQuotePaymentAudits.Add(new()
            {
                CompanyId = Company, BranchId = Branch, Created = DateTimeOffset.UtcNow, Actor = access.User.Name,
                Action = action, PreviousKey = previous, CurrentKey = row.MaskedKey
            });
        }
        row.CardRates = JsonSerializer.Serialize(rates, Json);
        audit.Log(Branch, "clima.pagamento_orcamento_configurar");
        await db.SaveChangesAsync(ct);
    }

    internal async Task<string?> FreezeAsync(ClimateQuote quote, CancellationToken ct)
    {
        var settings = await DbScope.ClimateQuotePaymentForShareAsync(db, quote.CompanyId, quote.BranchId, ct);
        if (settings is null) return null;
        var pix = quote.Payment == ReceivablePix.Method ? settings.PixRevision : null;
        var rates = quote.Payment == "Cartão" ? ReadRates(settings) : [];
        if (pix is not null && quote.Total > ReceivablePix.HighestAmount)
            throw new InvalidData("O total ultrapassa o limite do valor disponível para o QR Pix.");
        if (rates.Length > 0)
            rates = rates.TakeWhile((rate, index) => WithRate(quote.Total, rate) >= (index + 1) * 0.01m).ToArray();
        return pix is null && rates.Length == 0 ? null : JsonSerializer.Serialize(new Snapshot(Guid.NewGuid(), pix, rates), Json);
    }

    internal async Task<ClimateQuotePaymentView?> ForQuoteAsync(ClimateQuote quote, CancellationToken ct)
    {
        if (!Active(quote.Status) || quote.ValidUntil < ClimateAgenda.LocalDay(DateTimeOffset.UtcNow) ||
            quote.PaymentSnapshot is null || JsonSerializer.Deserialize<Snapshot>(quote.PaymentSnapshot, Json) is not { } snapshot)
            return null;
        ClimatePixOption? pix = null;
        if (snapshot.PixRevision is Guid revision)
        {
            var settings = await DbScope.ClimateQuotePaymentForShareAsync(db, quote.CompanyId, quote.BranchId, ct);
            if (settings is { ProtectedKey: string key, Receiver: string name, City: string city } active && active.PixRevision == revision)
            {
                var trace = "CL" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(quote.Id.ToString("N") + snapshot.Presentation.ToString("N"))))[..23];
                var payload = ReceivablePix.Payload(Decrypt(key, quote.CompanyId, quote.BranchId), name, city, quote.Total, trace);
                pix = new(payload, name, quote.Total, revision);
            }
        }
        var cards = snapshot.Rates.Select((rate, index) => Card(quote.Total, rate, index + 1)).ToArray();
        return new(snapshot.Presentation, pix, cards);
    }

    private async Task RevokeLinksAsync(IQueryable<ClimatePortalLink> links, string reason, CancellationToken ct)
    {
        var ids = await links.Select(row => row.Id).ToArrayAsync(ct);
        if (ids.Length == 0) return;
        var now = DateTimeOffset.UtcNow;
        await links.ExecuteUpdateAsync(set => set.SetProperty(row => row.RevokedAt, now).SetProperty(row => row.Version, row => row.Version + 1), ct);
        foreach (var id in ids) audit.Log(id, reason);
    }

    internal static bool Active(string status) =>
        status is ClimateCommercial.Presented or ClimateCommercial.Approved or ClimateCommercial.Converted;

    private static decimal[] ReadRates(ClimateQuotePaymentSettings? row) => row is null ? [] :
        JsonSerializer.Deserialize<decimal[]>(row.CardRates, Json) ?? [];
    private static decimal WithRate(decimal amount, decimal rate) => decimal.Round(amount * (1 + rate / 100), 2, MidpointRounding.AwayFromZero);
    private static ClimateCardOption Card(decimal amount, decimal rate, int count)
    {
        var total = WithRate(amount, rate);
        var cents = total * 100;
        return new(count, rate, total, (int)(cents % count), decimal.Truncate(cents / count) / 100);
    }

    private IDataProtector Protector(Guid company, Guid branch) =>
        protection.CreateProtector("Tonni.Climatizacao.Orcamentos.Pix.v1", company.ToString("D"), branch.ToString("D"));
    private bool SameKey(string? stored, string key)
    {
        if (stored is null) return false;
        try { return Protector(Company, Branch).Unprotect(stored) == key; }
        catch (CryptographicException) { return false; }
    }

    private string Decrypt(string key, Guid company, Guid branch)
    {
        try { return Protector(company, branch).Unprotect(key); }
        catch (CryptographicException) { throw new ExternalUnavailable("Confira as chaves de proteção da filial antes de usar o Pix."); }
    }
}
