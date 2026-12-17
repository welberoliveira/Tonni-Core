using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestIssuerDetails
{
    public string? LegalName { get; init; }
    public string? Cnpj { get; init; }
    public string? TradeName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? PostalCode { get; init; }
    public string? Street { get; init; }
    public string? Number { get; init; }
    public string? Complement { get; init; }
    public string? District { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? LegalRepresentative { get; init; }
    public string? TechnicalLead { get; init; }
    public string? Registration { get; init; }
    public string? SanitaryLicense { get; init; }
    public DateOnly? SanitaryExpiry { get; init; }
    public string? EnvironmentalLicense { get; init; }
    public string? ValidationUrl { get; init; }
    public string? AuthenticityCode { get; init; }
}

public sealed record PestIssuerChange(PestIssuerDetails? Details, string? RepresentativeCpf, bool ClearCpf, int Version);
public sealed record PestIssuerView(PestIssuerDetails Details, bool HasRepresentativeCpf, bool Configured, int Version);

public sealed class PestIssuer(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection)
{
    private sealed record SavedIssuer(PestIssuerDetails Details, string? ProtectedCpf);
    public const string Path = "/configuracao/emitente";
    public const string Title = "Emitente e licenças";
    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations);

    public async Task<PestIssuerView> GetAsync(CancellationToken ct)
    {
        Require();
        var branch = await CurrentBranch().AsNoTracking().SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var saved = Read(branch.PestIssuerJson);
        audit.Log(branch.Id, "dedet.emitente_consultar");
        await db.SaveChangesAsync(ct);
        return new(saved?.Details ?? new() { LegalName = access.Unit.Company, City = branch.City }, saved?.ProtectedCpf is not null,
            saved is not null, branch.Version);
    }

    public async Task SaveAsync(PestIssuerChange input, CancellationToken ct)
    {
        Require();
        var fields = Validate(input.Details ?? throw new InvalidData("Informe os dados do emitente."));
        var cpf = CompanyService.TaxId(input.RepresentativeCpf);
        if (cpf is not null && (cpf.Length != 11 || input.ClearCpf || string.IsNullOrEmpty(fields.LegalRepresentative)))
            throw new InvalidData("Informe um representante legal e um CPF de 11 dígitos para substituir o cadastro, ou marque a remoção do CPF.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var branch = await CurrentBranch().SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (branch.Version != input.Version) throw new ConcurrentEdit();
        var saved = Read(branch.PestIssuerJson);
        if (saved?.ProtectedCpf is not null && cpf is null && !input.ClearCpf &&
            !string.Equals(saved.Details.LegalRepresentative, fields.LegalRepresentative, StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Ao trocar o representante legal, informe o CPF do novo representante ou remova o CPF cadastrado.");
        var secure = cpf is not null ? protection.CreateProtector("Tonni.Dedetizacao.Emitente.Cpf.v1",
            branch.CompanyId.ToString("D"), branch.Id.ToString("D")).Protect(cpf) : input.ClearCpf ? null : saved?.ProtectedCpf;
        branch.PestIssuerJson = JsonSerializer.Serialize(new SavedIssuer(fields, secure));
        branch.Version++;
        audit.Log(branch.Id, "dedet.emitente_salvar");
        await db.SaveChangesAsync(ct);
    }

    internal static async Task<IReadOnlyList<string>> DocumentLinesAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct)
    {
        var json = await db.Branches.AsNoTracking().Where(row => row.CompanyId == company && row.Id == branch && row.Active)
            .Select(row => row.PestIssuerJson).SingleOrDefaultAsync(ct);
        if (Read(json)?.Details is not { } fields) return [];
        var address = string.Join(", ", new[] { fields.Street, fields.Number, fields.Complement, fields.District,
            $"{fields.City}/{fields.State}", $"CEP {fields.PostalCode}" }.Where(value => !string.IsNullOrEmpty(value)));
        var lines = new List<string>
        {
            "Emitente do serviço", $"{fields.LegalName} · CNPJ {fields.Cnpj}",
            address, $"Contato: {fields.Phone} · {fields.Email}"
        };
        if (fields.TradeName is { Length: > 0 }) lines.Add("Nome fantasia: " + fields.TradeName);
        if (fields.TechnicalLead is { Length: > 0 })
            lines.Add($"Responsável técnico: {fields.TechnicalLead} · Registro: {fields.Registration}");
        if (fields.SanitaryLicense is { Length: > 0 })
        {
            lines.Add("Licença sanitária: " + fields.SanitaryLicense);
            if (fields.SanitaryExpiry is DateOnly expiry)
                lines.Add("Validade da licença sanitária: " + expiry.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        }
        if (fields.EnvironmentalLicense is { Length: > 0 }) lines.Add("Licença ambiental: " + fields.EnvironmentalLicense);
        if (fields.ValidationUrl is { Length: > 0 }) lines.Add("Validação da licença: " + fields.ValidationUrl);
        if (fields.AuthenticityCode is { Length: > 0 }) lines.Add("Código de autenticidade: " + fields.AuthenticityCode);
        lines.Add("");
        return lines;
    }

    private IQueryable<Branch> CurrentBranch() => db.Branches.Where(row => row.CompanyId == access.CompanyId && row.Id == access.BranchId && row.Active);

    private void Require()
    {
        if (db.ProductSlug != "dedetizacao") throw new MissingRecord();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private static SavedIssuer? Read(string? json) => json is null ? null : JsonSerializer.Deserialize<SavedIssuer>(json);

    private static PestIssuerDetails Validate(PestIssuerDetails raw)
    {
        var cnpj = CompanyService.TaxId(raw.Cnpj);
        if (cnpj is not { Length: 14 }) throw new InvalidData("Informe o CNPJ de 14 dígitos do emitente.");
        var postal = ClientDirectory.NormalizePostalCode(raw.PostalCode);
        if (postal.Length == 0) throw new InvalidData("Informe o CEP do emitente.");
        var phone = CompanyService.Text(raw.Phone, "Telefone de contato", 25);
        if (phone.Count(char.IsAsciiDigit) is < 8 or > 15 ||
            phone.Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '+' or '-' or '(' or ')' or '.')))
            throw new InvalidData("Informe um telefone válido para o emitente.");
        var state = CompanyService.Text(raw.State, "UF", 2).ToUpperInvariant();
        if (!SecuritySiteLocations.States.Contains(state)) throw new InvalidData("Selecione uma UF válida.");
        var lead = CompanyService.Text(raw.TechnicalLead, "Responsável técnico", 150, false);
        var registration = CompanyService.Text(raw.Registration, "Registro do responsável técnico", 75, false);
        if ((lead.Length == 0) != (registration.Length == 0))
            throw new InvalidData("Informe o nome e o número de registro do responsável técnico.");
        var sanitary = CompanyService.Text(raw.SanitaryLicense, "Licença sanitária", 100, false);
        if (raw.SanitaryExpiry is { Year: < 1900 } || raw.SanitaryExpiry.HasValue && sanitary.Length == 0)
            throw new InvalidData("Informe a data de validade e o número da licença sanitária.");
        var url = CompanyService.Text(raw.ValidationUrl, "URL de validação", 350, false);
        if (url.Length > 0 && (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps
            || address.Host.Length == 0 || address.UserInfo.Length > 0))
            throw new InvalidData("Informe uma URL de validação da licença com HTTPS.");

        return raw with
        {
            LegalName = CompanyService.Text(raw.LegalName, "Razão social", 180), Cnpj = cnpj,
            TradeName = CompanyService.Text(raw.TradeName, "Nome fantasia", 150, false),
            Email = CompanyService.Email(raw.Email), Phone = phone, PostalCode = postal,
            Street = CompanyService.Text(raw.Street, "Logradouro", 150), Number = CompanyService.Text(raw.Number, "Número", 20),
            Complement = CompanyService.Text(raw.Complement, "Complemento", 100, false), District = CompanyService.Text(raw.District, "Bairro", 100),
            City = CompanyService.Text(raw.City, "Cidade", 100), State = state,
            LegalRepresentative = CompanyService.Text(raw.LegalRepresentative, "Representante legal", 150, false), TechnicalLead = lead,
            Registration = registration, SanitaryLicense = sanitary,
            EnvironmentalLicense = CompanyService.Text(raw.EnvironmentalLicense, "Licença ambiental", 100, false), ValidationUrl = url,
            AuthenticityCode = CompanyService.Text(raw.AuthenticityCode, "Código de autenticidade", 100, false)
        };
    }
}
