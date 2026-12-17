using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ReceivablePixSettingsInput(string? KeyType, string? Key, string? Receiver, string? City, bool Enabled, int Version);
public sealed record ReceivablePixSettingsView(string KeyType, string Receiver, string City, bool Enabled, int Version);
public sealed record ReceivablePixRequest(int PartNumber, int ReceivableVersion, int SettingsVersion);
public sealed record ReceivablePixChargeView(Guid Id, int PartNumber, decimal Amount, string Receiver, string TransactionId,
    DateTimeOffset Created, string Status, string? Payload);
public sealed record ReceivablePixTitleView(ReceivableRow Title, IReadOnlyList<ReceivablePartRow> Parts, int PartNumber,
    ReceivablePixSettingsView Settings, ReceivablePixChargeView? Selected, IReadOnlyList<ReceivablePixChargeView> History);

public sealed class ReceivablePix(TonniDb db, Access access, AccessService audit, Product product, WorkshopReceivables receivables,
    IDataProtectionProvider protection)
{
    public const string Current = "Disponível";
    public const string Method = "Pix";
    internal const decimal HighestAmount = 9_999_999_999.99m;
    public static IReadOnlyDictionary<string, string> KeyTypes { get; } = new Dictionary<string, string>
    {
        ["CPF"] = "CPF", ["CNPJ"] = "CNPJ", ["PHONE"] = "Celular", ["EMAIL"] = "E-mail", ["EVP"] = "Chave aleatória"
    };

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private string AuditPrefix => product.Slug == "agua-e-gas" ? "agua" : "oficina";
    private IQueryable<ReceivablePixSettings> Settings => db.ReceivablePixSettings.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<ReceivablePixCharge> Charges => db.ReceivablePixCharges.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public static bool Supports(string? slug) => slug is "agua-e-gas" or "extintores";

    public void Require()
    {
        if (!Supports(product.Slug)) throw new MissingRecord();
        receivables.Require(manage: true);
    }

    public async Task<ReceivablePixSettingsView> SettingsAsync(CancellationToken ct)
    {
        Require();
        return ToView(await Settings.AsNoTracking().SingleOrDefaultAsync(ct));
    }

    public async Task SaveSettingsAsync(ReceivablePixSettingsInput input, CancellationToken ct)
    {
        Require();
        if (input.KeyType is not { } kind || !KeyTypes.ContainsKey(kind))
            throw new InvalidData("Selecione o tipo da chave Pix.");
        var receiver = Text(input.Receiver, "Nome do recebedor", 25);
        var city = Text(input.City, "Cidade", 15);
        var key = string.IsNullOrWhiteSpace(input.Key) ? null : FormatKey(kind, input.Key);

        await LockAsync(ct);
        var settings = await Settings.SingleOrDefaultAsync(ct);
        if ((settings?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (key is null && (settings is null || settings.KeyType != kind))
            throw new InvalidData("Informe a chave Pix do tipo selecionado.");
        if (settings is null)
        {
            settings = new() { CompanyId = Company, BranchId = Branch };
            db.ReceivablePixSettings.Add(settings);
        }
        else settings.Version++;
        settings.KeyType = kind;
        settings.Receiver = receiver;
        settings.City = city;
        settings.Enabled = input.Enabled;
        if (key is not null) settings.ProtectedKey = Protector("configuracao").Protect(key);
        audit.Log(Branch, $"{AuditPrefix}.pix_configurar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<ReceivablePixTitleView> ViewAsync(Guid id, int? part, Guid? selected, CancellationToken ct)
    {
        Require();
        var detail = await receivables.GetAsync(id, ct);
        var settings = await Settings.AsNoTracking().SingleOrDefaultAsync(ct);
        var charges = Charges.AsNoTracking().Where(row => row.ReceivableId == id);
        var code = selected is Guid key ? await charges.SingleOrDefaultAsync(row => row.Id == key, ct) ?? throw new MissingRecord() : null;
        if (code is not null && part.HasValue && part != code.PartNumber) throw new MissingRecord();
        var number = part ?? code?.PartNumber ?? detail.Parts.FirstOrDefault(row => row.Balance > 0)?.Number
            ?? detail.Parts.FirstOrDefault()?.Number ?? throw new InvalidData("A cobrança ainda não possui parcelas.");
        if (code is null && detail.Parts.All(row => row.Number != number)) throw new MissingRecord();
        var recent = await charges.Where(row => row.PartNumber == number).OrderByDescending(row => row.Created).ThenByDescending(row => row.Id)
            .Take(25).ToArrayAsync(ct);
        if (code is not null)
        {
            audit.Log(code.Id, $"{AuditPrefix}.pix_consultar");
            await db.SaveChangesAsync(ct);
        }
        return new(detail.Header, detail.Parts, number, ToView(settings), code is null ? null : ChargeView(code, detail, settings, true),
            recent.Select(row => ChargeView(row, detail, settings, false)).ToArray());
    }

    public async Task<Guid> IssueAsync(Guid id, ReceivablePixRequest input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var detail = await receivables.GetAsync(id, ct);
        var settings = await Settings.AsNoTracking().SingleOrDefaultAsync(ct);
        if (detail.Header.Version != input.ReceivableVersion || (settings?.Version ?? 0) != input.SettingsVersion)
            throw new ConcurrentEdit("O saldo ou a configuração Pix mudou. Confira a parcela novamente.");
        if (settings is not { Enabled: true }) throw new InvalidData("Configure e ative o Pix para esta filial.");
        var part = detail.Parts.SingleOrDefault(row => row.Number == input.PartNumber) ?? throw new MissingRecord();
        if (detail.Header.Cancelled || part.Balance <= 0) throw new InvalidData("Selecione uma parcela em aberto.");
        if (part.Balance > HighestAmount) throw new InvalidData("O saldo excede o limite do formato do Pix.");

        var saved = await Charges.AsNoTracking().Where(row => row.ReceivableId == id && row.PartNumber == input.PartNumber
            && row.ReceivableVersion == input.ReceivableVersion && row.SettingsVersion == input.SettingsVersion)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        if (saved.HasValue) return saved.Value;

        var charge = new ReceivablePixCharge
        {
            CompanyId = Company, BranchId = Branch, ReceivableId = id, PartNumber = part.Number, ReceivableVersion = detail.Header.Version,
            SettingsVersion = settings.Version, Receiver = settings.Receiver, Amount = part.Balance, Created = DateTimeOffset.UtcNow,
            TransactionId = "PX" + Guid.NewGuid().ToString("N")[..23].ToUpperInvariant()
        };
        var key = Unprotect(Protector("configuracao"), settings.ProtectedKey);
        var payload = Payload(key, settings.Receiver, settings.City, charge.Amount, charge.TransactionId);
        charge.ProtectedPayload = Protector(charge.Id.ToString("D")).Protect(payload);
        db.ReceivablePixCharges.Add(charge);
        audit.Log(charge.Id, $"{AuditPrefix}.pix_gerar");
        await db.SaveChangesAsync(ct);
        return charge.Id;
    }

    public async Task<string> ReceiptReferenceAsync(Guid id, int part, Guid chargeId, CancellationToken ct)
    {
        Require();
        var view = await ViewAsync(id, part, chargeId, ct);
        if (view.Selected is not { Status: Current } selected)
            throw new InvalidData("Esta cobrança Pix precisa ser revisada antes de usá-la no recebimento.");
        return $"Pix · {selected.TransactionId}";
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static ReceivablePixSettingsView ToView(ReceivablePixSettings? row) => row is null ? new("", "", "", false, 0)
        : new(row.KeyType, row.Receiver, row.City, row.Enabled, row.Version);

    private ReceivablePixChargeView ChargeView(ReceivablePixCharge row, ReceivableDetail detail, ReceivablePixSettings? settings, bool includePayload)
    {
        var part = detail.Parts.SingleOrDefault(part => part.Number == row.PartNumber);
        var status = detail.Header.Cancelled ? "Cobrança cancelada" : part is { Balance: <= 0 } ? "Parcela quitada"
            : part is null || detail.Header.Version != row.ReceivableVersion ? "Parcela atualizada"
            : settings is not { Enabled: true } || settings.Version != row.SettingsVersion ? "Configuração alterada" : Current;
        return new(row.Id, row.PartNumber, row.Amount, row.Receiver, row.TransactionId, row.Created, status,
            includePayload && status == Current ? Unprotect(Protector(row.Id.ToString("D")), row.ProtectedPayload) : null);
    }

    private IDataProtector Protector(string purpose)
    {
        var scope = product.Slug == "agua-e-gas" ? "Tonni.AguaGas.Pix.v1" : "Tonni.Extintores.Pix.v1";
        return protection.CreateProtector(scope, Company.ToString("D"), Branch.ToString("D"), purpose);
    }

    private static string Unprotect(IDataProtector protector, string value)
    {
        try { return protector.Unprotect(value); }
        catch (CryptographicException) { throw new ExternalUnavailable("O chaveiro do segmento não abriu o registro Pix. Confira a restauração das chaves."); }
    }

    internal static string Text(string? raw, string label, int limit)
    {
        var source = CompanyService.Text(raw, label, 100);
        var result = new string(source.Normalize(NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
        if (result.Length > limit || !Regex.IsMatch(result, "^[A-Za-z0-9 .&'-]+$") || !result.Any(char.IsAsciiLetterOrDigit))
            throw new InvalidData($"{label}: use de 1 a {limit} caracteres compatíveis com o Pix.");
        return result;
    }

    internal static string FormatKey(string kind, string raw)
    {
        var key = CompanyService.Text(raw, "Chave Pix", 77);
        var normalized = kind switch
        {
            "CPF" or "CNPJ" => key.Replace(".", "").Replace("-", "").Replace("/", "").ToUpperInvariant(),
            "PHONE" => key.Replace("(", "").Replace(")", "").Replace("-", "").Replace(" ", ""),
            _ => key.ToLowerInvariant()
        };
        var pattern = kind switch
        {
            "CPF" => "^[0-9]{11}$",
            "CNPJ" => "^[A-Z0-9]{12}[0-9]{2}$",
            "PHONE" => @"^\+[1-9][0-9]{1,14}$",
            "EMAIL" => "^[a-z0-9.!#$'*+/=?^_`{|}~-]+@[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*$",
            _ => "^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$"
        };
        if (!Regex.IsMatch(normalized, pattern, RegexOptions.CultureInvariant) || normalized.Any(char.IsControl))
            throw new InvalidData("A chave informada não tem o formato do tipo selecionado.");
        return normalized;
    }

    internal static string Payload(string key, string receiver, string city, decimal amount, string transactionId)
    {
        var body = Field("00", "01") + Field("26", Field("00", "br.gov.bcb.pix") + Field("01", key))
            + Field("52", "0000") + Field("53", "986") + Field("54", amount.ToString("0.00", CultureInfo.InvariantCulture))
            + Field("58", "BR") + Field("59", receiver) + Field("60", city) + Field("62", Field("05", transactionId)) + "6304";
        ushort crc = 0xFFFF;
        foreach (var value in Encoding.UTF8.GetBytes(body))
        {
            crc ^= (ushort)(value << 8);
            for (var bit = 0; bit < 8; bit++)
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
        }
        return body + crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    private static string Field(string tag, string value) => tag + Encoding.UTF8.GetByteCount(value).ToString("D2", CultureInfo.InvariantCulture) + value;
}
