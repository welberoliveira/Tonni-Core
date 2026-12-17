using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record FiscalIssuerInput(string? Name, string? Cnpj, string? MunicipalRegistration, string? Municipality, string? Address,
    string? PostalCode, int Version = 0);
public sealed record FiscalIssuerView(string Name, string Cnpj, string MunicipalRegistration, string Municipality, string Address, string PostalCode, int Version);
public sealed record NfseService(string Code, string Description, FiscalIssuerView Issuer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NfseTaxSettings? Tax = null);

public sealed partial class FiscalDocuments
{
    public async Task<FiscalIssuerView> IssuerAsync(CancellationToken ct)
    {
        Require();
        var row = await Local(db.FiscalIssuers).AsNoTracking().SingleOrDefaultAsync(ct);
        if (row is not null) return new(row.Name, row.Cnpj, row.MunicipalRegistration, row.Municipality, row.Address, row.PostalCode, row.Version);
        var company = await db.Companies.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == access.CompanyId, ct);
        return new(company.Name, company.TaxId is { Length: 14 } cnpj ? cnpj : "", "", "", "", "", 0);
    }

    public async Task SaveIssuerAsync(FiscalIssuerInput input, CancellationToken ct)
    {
        RequireConfiguration();
        await LockAsync(ct);
        var name = CompanyService.Text(input.Name, "Razão social do emitente", 150);
        var cnpj = Esocial.NormalizeDocument(input.Cnpj);
        if (cnpj is not { Length: 14 }) throw new InvalidData("Informe o CNPJ completo da filial emissora.");
        var registration = CompanyService.Text(input.MunicipalRegistration, "Inscrição municipal", 15, false);
        var municipality = Digits(input.Municipality, 7, "Código do município no IBGE");
        var address = CompanyService.Text(input.Address, "Endereço fiscal do emitente", 250);
        var postalCode = Digits(input.PostalCode?.Trim().Replace("-", ""), 8, "CEP");
        var row = await Local(db.FiscalIssuers).SingleOrDefaultAsync(ct);
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (row is null)
        {
            row = new() { CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.FiscalIssuers.Add(row);
        }
        else row.Version++;
        row.Name = name;
        row.Cnpj = cnpj;
        row.MunicipalRegistration = registration;
        row.Municipality = municipality;
        row.Address = address;
        row.PostalCode = postalCode;
        audit.Log(row.BranchId, Action("emitente"));
        await db.SaveChangesAsync(ct);
    }

    private async Task<NfseService> RequireServiceAsync(FiscalInput input, CancellationToken ct)
    {
        var issuer = await IssuerAsync(ct);
        if (issuer.Version == 0) throw new InvalidData("Configure os dados fiscais da filial emissora antes de gerar a prévia.");
        var rules = IsClimate ? await FindClimateRulesAsync(issuer, ct) : null;
        var code = Digits(string.IsNullOrWhiteSpace(input.ServiceCode) ? rules?.ServiceCode : input.ServiceCode,
            6, "Código de tributação nacional do serviço");
        var description = CompanyService.Text(input.ServiceDescription, "Discriminação do serviço", 1000);
        var taxes = rules is null ? null : new NfseTaxSettings(code == rules.ServiceCode ? rules.Nbs : null,
            rules.SimpleOption, rules.SimpleAssessment, rules.SpecialRegime);
        return new(code, description, issuer, taxes is { Nbs: null, SimpleOption: null, SimpleAssessment: null, SpecialRegime: null } ? null : taxes);
    }

    private static string Digits(string? raw, int length, string label)
    {
        var value = raw?.Trim();
        if (value is null || value.Length != length || !value.All(char.IsAsciiDigit))
            throw new InvalidData($"{label} requer {length.ToString(CultureInfo.InvariantCulture)} dígitos.");
        return value;
    }
}
