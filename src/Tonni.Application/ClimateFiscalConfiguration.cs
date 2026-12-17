using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateFiscalInput(string? ServiceCode = null, string? Nbs = null, int? SimpleOption = null,
    int? SimpleAssessment = null, int? SpecialRegime = null, int? TestingSeries = null, long? ExternalLast = null,
    int Version = 0, int IssuerVersion = 0);
public sealed record ClimateFiscalView(FiscalIssuerView Issuer, ClimateFiscalInput Input, ClimateDpsNumber? Numbering, bool IssuerChanged);
public sealed record ClimateDpsNumber(int Series, long ExternalLast, long LocalLast)
{
    public const long MaxNumber = 999_999_999_999_999;
    public long? Next => Math.Max(ExternalLast, LocalLast) is < MaxNumber and var last ? last + 1 : null;
}
public sealed record NfseTaxSettings(string? Nbs, int? SimpleOption, int? SimpleAssessment, int? SpecialRegime)
{
    public static IReadOnlyDictionary<int, string> SimpleOptions { get; } = new Dictionary<int, string>
    {
        [1] = "Não optante", [2] = "MEI", [3] = "ME ou EPP optante"
    };
    public static IReadOnlyDictionary<int, string> Assessments { get; } = new Dictionary<int, string>
    {
        [1] = "Tributos federais e ISSQN no Simples Nacional",
        [2] = "Tributos federais no Simples Nacional e ISSQN fora do regime",
        [3] = "Tributos federais e ISSQN fora do Simples Nacional"
    };
    public static IReadOnlyDictionary<int, string> SpecialRegimes { get; } = new Dictionary<int, string>
    {
        [0] = "Nenhum", [1] = "Ato cooperado", [2] = "Estimativa", [3] = "Microempresa municipal",
        [4] = "Notário ou registrador", [5] = "Profissional autônomo", [6] = "Sociedade de profissionais", [9] = "Outros"
    };

    public IEnumerable<(string Label, string Value)> Fields()
    {
        if (Nbs is string nbs) yield return ("Código NBS", nbs);
        if (SimpleOption is int option) yield return ("Simples Nacional", SimpleOptions[option]);
        if (SimpleAssessment is int assessment) yield return ("Regime de apuração", Assessments[assessment]);
        if (SpecialRegime is int special) yield return ("Regime especial", SpecialRegimes[special]);
    }
}

public sealed partial class FiscalDocuments
{
    public const string ClimateFiscalPath = "/fiscal/configuracao";
    private IQueryable<ClimateFiscalRules> ClimateRules => Local(db.ClimateFiscalRules);

    public async Task<ClimateFiscalView> ClimateConfigurationAsync(CancellationToken ct)
    {
        RequireClimateConfiguration();
        var issuer = await IssuerAsync(ct);
        var row = await ClimateRules.AsNoTracking().SingleOrDefaultAsync(ct);
        var matches = row is not null && SameIssuer(row, issuer);
        if (!matches || row is null)
            return new(issuer, new(Version: row?.Version ?? 0, IssuerVersion: issuer.Version), null, row is not null);
        var series = row.TestingSeries is int number ? await ReadClimateSeriesAsync(issuer, number, ct) : null;
        return new(issuer, new(row.ServiceCode, row.Nbs, row.SimpleOption, row.SimpleAssessment, row.SpecialRegime,
            row.TestingSeries, Version: row.Version, IssuerVersion: issuer.Version), series, false);
    }

    public async Task SaveClimateConfigurationAsync(ClimateFiscalInput input, CancellationToken ct)
    {
        if (!IsClimate) throw new MissingRecord();
        RequireConfiguration();
        await LockAsync(ct);
        var issuer = await IssuerAsync(ct);
        if (issuer.Version == 0) throw new InvalidData("Cadastre os dados do emitente antes de configurar a NFS-e da filial.");
        if (issuer.Version != input.IssuerVersion) throw new ConcurrentEdit("O cadastro fiscal do emitente mudou. Reabra a configuração.");
        var code = string.IsNullOrWhiteSpace(input.ServiceCode) ? null : Digits(input.ServiceCode, 6, "Código de tributação nacional do serviço");
        var nbs = string.IsNullOrWhiteSpace(input.Nbs) ? null : Digits(input.Nbs, 9, "Código NBS");
        if (nbs is not null && code is null) throw new InvalidData("Informe o código nacional do serviço associado ao NBS.");
        if (input.SimpleOption is int option && !NfseTaxSettings.SimpleOptions.ContainsKey(option)
            || input.SimpleAssessment is int assessment && (input.SimpleOption != 3 || !NfseTaxSettings.Assessments.ContainsKey(assessment))
            || input.SpecialRegime is int special && !NfseTaxSettings.SpecialRegimes.ContainsKey(special))
            throw new InvalidData("Confira a opção do Simples Nacional, o regime de apuração e o regime especial.");
        if (input.TestingSeries is < 0 or > 89_999 || input.ExternalLast is < 0 or > ClimateDpsNumber.MaxNumber
            || input.ExternalLast.HasValue && !input.TestingSeries.HasValue)
            throw new InvalidData("Informe uma série válida de homologação e um último número externo de até 15 dígitos.");

        var row = await ClimateRules.SingleOrDefaultAsync(ct);
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (input.TestingSeries is int series && input.ExternalLast is long previous)
        {
            var floor = await ClimateSeries(issuer, series).SingleOrDefaultAsync(ct);
            if (floor is not null && previous < floor.ExternalLast)
                throw new InvalidData("O último número externo da mesma série precisa manter ou avançar o valor já registrado.");
            if (floor is null)
            {
                floor = new ClimateDpsSeries { CompanyId = access.CompanyId, BranchId = access.BranchId, Cnpj = issuer.Cnpj,
                    Municipality = issuer.Municipality, Series = series };
                db.ClimateDpsSeries.Add(floor);
            }
            floor.ExternalLast = previous;
        }
        if (row is null)
        {
            row = new ClimateFiscalRules { CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.ClimateFiscalRules.Add(row);
        }
        else row.Version++;
        row.Cnpj = issuer.Cnpj;
        row.Municipality = issuer.Municipality;
        row.ServiceCode = code;
        row.Nbs = nbs;
        row.SimpleOption = input.SimpleOption;
        row.SimpleAssessment = input.SimpleAssessment;
        row.SpecialRegime = input.SpecialRegime;
        row.TestingSeries = input.TestingSeries;
        audit.Log(access.BranchId, Action("configuracao_nfse"), detail: input.TestingSeries is int configured
            ? $"Série de homologação {configured}. Último número externo informado: {input.ExternalLast?.ToString(CultureInfo.InvariantCulture) ?? "mantido"}."
            : null);
        await db.SaveChangesAsync(ct);
    }

    internal async Task<ClimateDpsNumber?> ClimateDpsNumberAsync(FiscalIssuerView issuer, CancellationToken ct)
    {
        if (!IsClimate) return null;
        var settings = await FindClimateRulesAsync(issuer, ct);
        return settings?.TestingSeries is int series ? await ReadClimateSeriesAsync(issuer, series, ct) : null;
    }

    private Task<ClimateFiscalRules?> FindClimateRulesAsync(FiscalIssuerView issuer, CancellationToken ct) =>
        ClimateRules.AsNoTracking().SingleOrDefaultAsync(row => row.Cnpj == issuer.Cnpj && row.Municipality == issuer.Municipality, ct);

    private IQueryable<ClimateDpsSeries> ClimateSeries(FiscalIssuerView issuer, int series) =>
        Local(db.ClimateDpsSeries).Where(row => row.Cnpj == issuer.Cnpj && row.Municipality == issuer.Municipality && row.Series == series);

    private async Task<ClimateDpsNumber> ReadClimateSeriesAsync(FiscalIssuerView issuer, int series, CancellationToken ct)
    {
        var floor = await ClimateSeries(issuer, series).AsNoTracking().Select(row => (long?)row.ExternalLast).SingleOrDefaultAsync(ct) ?? 0;
        var prefix = string.Create(CultureInfo.InvariantCulture, $"DPS{issuer.Municipality}2{issuer.Cnpj}{series:D5}");
        var lastId = await Local(db.NfseSubmissions).AsNoTracking().Where(row => row.DpsId.StartsWith(prefix) && row.DpsId.Length == 45)
            .OrderByDescending(row => row.DpsId).Select(row => row.DpsId).FirstOrDefaultAsync(ct);
        var last = lastId is not null && long.TryParse(lastId.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value : 0;
        return new(series, floor, last);
    }

    private static bool SameIssuer(ClimateFiscalRules row, FiscalIssuerView issuer) =>
        row.Cnpj == issuer.Cnpj && row.Municipality == issuer.Municipality;

    private void RequireClimateConfiguration()
    {
        if (!IsClimate) throw new MissingRecord();
        Require();
    }
}
